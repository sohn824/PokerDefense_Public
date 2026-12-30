#include "net/IocpServer.h"

#include <ws2tcpip.h>

#include <algorithm>

#include "FrameReader.h"

namespace net
{
    namespace
    {
        using Clock = std::chrono::steady_clock;

        // AcceptEx가 두 주소를 적는 자리 - 주소 크기보다 16바이트씩 커야 함
        constexpr DWORD AddressSize = sizeof(sockaddr_in) + 16;

        // 새 접속의 대기열 크기 - 클라이언트는 접속했지만 서버가 아직 AcceptEx로 받지 않은 연결을 OS가 최대 몇 개까지 쌓아 둘지
        // 대기열이 가득 차면 그 뒤에 오는 접속은 거절됨
        // 기본값인 SOMAXCONN은 200개 정도라, 서버를 다시 켠 직후처럼 접속이 한꺼번에 몰리면 모자람
        constexpr int ListenBacklog = 4096;

        void CloseSocket(SOCKET& socket)
        {
            if (socket != INVALID_SOCKET)
            {
                closesocket(socket);
                socket = INVALID_SOCKET;
            }
        }

        // WSARecv, WSASend, AcceptEx를 부른 뒤 완료 통지가 올지 확인
        // (바로 끝났어도 통지는 큐로 오고, 실패 중에는 WSA_IO_PENDING만 "아직 진행 중"이라는 뜻)
        bool WillComplete(bool succeeded)
        {
            return succeeded || WSAGetLastError() == WSA_IO_PENDING;
        }
    }

    /**
     * Operation - OS에 걸어 둔 작업 하나
     *
     * OVERLAPPED - Windows가 비동기 작업 하나를 구분하고 상태를 기록하는 구조체
     * 작업을 걸 때 이 구조체의 주소를 넘기면, 작업이 끝났을 때 완료 통지로 같은 주소가 돌아옴
     * 이를 상속해 작업 종류(type)와 Session을 덧붙였으므로, 돌아온 주소만으로 어느 연결의 어떤 작업인지 알 수 있음
     */
    struct IocpServer::Operation : OVERLAPPED
    {
        enum class Type
        {
            Accept,
            Receive,
            Send,
        };

        explicit Operation(Type type)
            : OVERLAPPED{}, type(type)
        {
        }

        // 다시 걸기 전에 OVERLAPPED 부분만 0으로 비움
        void Clear()
        {
            static_cast<OVERLAPPED&>(*this) = OVERLAPPED{};
        }

        const Type type;
        SessionPtr session;  // 작업이 걸려 있는 동안만 들고 있음 (Accept는 아직 연결이 없어 비워 둠)
    };

    /**
     * AcceptOperation - OS에 걸어 둔 접속 받기 하나
     *
     * 서버를 시작할 때 pendingAccepts개를 만들고, 접속을 하나 받을 때마다 같은 객체로 다시 걺
     */
    struct IocpServer::AcceptOperation : Operation
    {
        AcceptOperation()
            : Operation(Type::Accept)
        {
        }

        SOCKET socket = INVALID_SOCKET;        // 다음 연결이 쓸 소켓 (AcceptEx는 소켓을 미리 만들어 넘겨야 함)
        bool posted = false;                   // OS에 걸려 있는지 (걸지 못해 false로 남으면 Sweep()이 다시 걺)
        char addresses[AddressSize * 2] = {};  // AcceptEx가 서버와 클라이언트 주소를 적는 자리 (AcceptEx에 꼭 넘겨야 해서 두며, 적힌 주소는 쓰지 않음)
    };

    /**
     * Session - 접속한 클라이언트 하나의 상태
     *
     * mutex - 아래 값들에 여러 스레드가 동시에 접근하지 못하게 막는 락
     * 소켓(socket), 보낼 데이터(sending ~ isSending), 연결 끊기 정보(closing ~ reason)
     *
     * 소켓을 닫으면 OS가 같은 핸들 값을 새 연결에 다시 줄 수 있음
     * 그래서 소켓 함수를 호출할 때와 소켓을 닫을 때 모두 mutex를 잡아, 엉뚱한 연결에 데이터를 보내는 일을 방지함
     *
     * reader와 received는 락 없이 씀 (받기가 항상 1개라 한 번에 한 스레드만 접근함)
     */
    struct IocpServer::Session
    {
        Session(SessionId id, SOCKET socket, uint32_t maxPayload, std::atomic<int>& live)
            : id(id), socket(socket), reader(maxPayload), live(live)
        {
            live++;
        }

        ~Session()
        {
            CloseSocket(socket);
            live--;
        }

        size_t UnsentBytes() const { return sending.size() - sentBytes + waiting.size(); }

        const SessionId id;
        std::mutex mutex;
        SOCKET socket;

        Operation receiveOperation{Operation::Type::Receive};
        rank::FrameReader reader;
        uint8_t received[2048];         // OS가 받은 데이터를 적는 자리 (받기가 끝나면 reader로 옮김)

        Operation sendOperation{Operation::Type::Send};
        std::vector<uint8_t> sending;  // 지금 보내는 중인 데이터 (끝날 때까지 OS가 읽으므로 바꾸면 안 됨)
        size_t sentBytes = 0;          // sending에서 이미 보낸 바이트 수
        std::vector<uint8_t> waiting;  // 보내는 중에 새로 들어온 데이터 (다음에 한꺼번에 보냄)
        bool isSending = false;        // OS에 보내기를 걸어 둔 상태인지

        bool closing = false;                    // Close()를 불러 남은 데이터만 보내고 끊을 연결인지
        Clock::time_point closeDeadline;         // closing일 때, 이 시각이 지나면 Sweep()이 강제로 끊음
        CloseReason reason = CloseReason::None;  // 끊긴 이유 (가장 먼저 적힌 것을 씀)

        // 아래 셋은 여러 스레드가 mutex 없이 접근하므로 atomic으로 둠
        std::atomic<Clock::rep> lastReceived{Clock::now().time_since_epoch().count()};  // 마지막으로 데이터를 받은 시각 (idleTimeout 확인용)
        std::atomic<int> queuedFrames{0};  // 로직 스레드가 아직 꺼내지 않은 메시지 수 (maxQueuedFrames 확인용)
        std::atomic<int>& live;            // IocpServer의 liveSessions (생성자에서 1 늘리고 소멸자에서 1 줄임)
    };

    IocpServer::IocpServer(Config config)
        : config(config)
    {
    }

    IocpServer::~IocpServer()
    {
        Stop();
    }

    // Start 진행 순서
    //   1. 완료 큐를 만듦 (OS가 끝난 작업의 통지를 넣는 곳)
    //   2. 리스너를 만들어 포트를 열고 완료 큐에 연결함 (하나라도 실패하면 정리하고 false)
    //   3. Worker 스레드를 시작함
    //   4. 접속 받기를 pendingAccepts개 걸어 둠
    bool IocpServer::Start(uint16_t requestedPort)
    {
        // CreateIoCompletionPort - INVALID_HANDLE_VALUE를 넘기면 완료 큐를 새로 만들고, 소켓을 넘기면 그 소켓을 완료 큐에 연결함
        completionPort = CreateIoCompletionPort(INVALID_HANDLE_VALUE, nullptr, 0, 0);
        if (completionPort == nullptr)
        {
            return false;
        }

        listener = WSASocketW(AF_INET, SOCK_STREAM, IPPROTO_TCP, nullptr, 0, WSA_FLAG_OVERLAPPED);

        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_addr.s_addr = htonl(INADDR_ANY);
        address.sin_port = htons(requestedPort);

        // AcceptEx는 함수 주소를 소켓에서 얻어 와야 함
        GUID acceptExId = WSAID_ACCEPTEX;
        DWORD bytes = 0;
        if (listener == INVALID_SOCKET
            || bind(listener, reinterpret_cast<sockaddr*>(&address), sizeof(address)) != 0
            || listen(listener, SOMAXCONN_HINT(ListenBacklog)) != 0
            || WSAIoctl(listener, SIO_GET_EXTENSION_FUNCTION_POINTER, &acceptExId, sizeof(acceptExId),
                &acceptEx, sizeof(acceptEx), &bytes, nullptr, nullptr) != 0
            || CreateIoCompletionPort(reinterpret_cast<HANDLE>(listener), completionPort, 0, 0) == nullptr)
        {
            Stop();
            return false;
        }

        // 실제로 열린 포트 번호를 알아내 port에 저장함 (requestedPort가 0이었으면 OS가 고른 포트 번호)
        int length = sizeof(address);
        getsockname(listener, reinterpret_cast<sockaddr*>(&address), &length);
        port = ntohs(address.sin_port);

        for (int i = 0; i < config.workers; i++)
        {
            threads.emplace_back([this] { Work(); });
        }

        for (int i = 0; i < config.pendingAccepts; i++)
        {
            accepts.push_back(std::make_unique<AcceptOperation>());
        }

        for (const std::unique_ptr<AcceptOperation>& operation : accepts)
        {
            PostAccept(*operation);
        }

        return true;
    }

    // Stop 진행 순서
    //   1. 리스너를 닫아 새 접속을 막음 (걸어 둔 접속 받기는 실패로 끝남)
    //   2. 모든 연결의 소켓을 닫음 (걸어 둔 받기와 보내기도 실패로 끝남)
    //   3. 걸어 둔 작업의 완료 처리가 모두 끝나기를 기다림
    //   4. Worker 스레드에 종료 신호를 보내고, 모두 끝나기를 기다림
    //   5. 완료 큐를 닫고, 꺼내지 않은 이벤트를 버림
    // (3번을 건너뛰면 OS가 아직 쓰는 버퍼를 해제하게 됨)
    void IocpServer::Stop()
    {
        if (completionPort == nullptr)
        {
            return;
        }

        {
            std::lock_guard<std::mutex> lock(acceptMutex);
            CloseSocket(listener);
        }

        std::vector<SessionPtr> remaining;
        {
            std::lock_guard<std::mutex> lock(sessionsMutex);
            // 이 뒤로는 Register()가 새 연결을 목록에 넣지 않으므로, 아래에서 빠뜨리는 연결이 없음
            stopping = true;
            for (const auto& entry : sessions)
            {
                remaining.push_back(entry.second);
            }
        }

        for (const SessionPtr& session : remaining)
        {
            Abort(*session, CloseReason::Stopped);
        }

        remaining.clear();

        {
            std::unique_lock<std::mutex> lock(drainedMutex);
            drained.wait(lock, [this] { return pendingOperations == 0; });
        }

        // overlapped가 비어 있는 통지를 종료 신호로 씀 (Worker 스레드마다 하나씩 받고 끝나므로 스레드 수만큼 넣음)
        for (size_t i = 0; i < threads.size(); i++)
        {
            PostQueuedCompletionStatus(completionPort, 0, 0, nullptr);
        }

        for (std::thread& thread : threads)
        {
            thread.join();
        }

        threads.clear();
        accepts.clear();
        CloseHandle(completionPort);
        completionPort = nullptr;

        // 꺼내지 않은 이벤트가 들고 있던 Session도 함께 해제됨
        std::lock_guard<std::mutex> lock(eventsMutex);
        queue.clear();
    }

    // Worker 스레드 본체 - 완료 큐에서 끝난 작업을 하나씩 꺼내, 종류에 맞는 On 함수로 처리함
    // 끝난 작업이 없으면 생길 때까지 기다리고, Stop()이 보낸 종료 신호를 받으면 끝남
    void IocpServer::Work()
    {
        for (;;)
        {
            DWORD bytes = 0;
            ULONG_PTR key = 0;
            OVERLAPPED* overlapped = nullptr;

            // succeeded - 꺼낸 작업이 성공했는지 (소켓이 닫혀 실패로 끝난 작업도 완료 큐로 나옴)
            bool succeeded = GetQueuedCompletionStatus(completionPort, &bytes, &key, &overlapped, INFINITE) != FALSE;
            if (overlapped == nullptr)
            {
                // 끝난 작업이 아니라 Stop()이 보낸 종료 신호이므로, Worker 스레드를 끝냄
                // (끝난 작업이면 overlapped에 항상 그 작업의 주소가 들어 있음)
                return;
            }

            Operation* operation = static_cast<Operation*>(overlapped);

            // 작업이 들고 있던 Session 참조를 가져옴 (처리하는 동안 Session이 해제되지 않음)
            // 작업은 Session 안에 있으므로, 참조를 남겨 두면 Session이 자기 자신을 붙잡아 영영 해제되지 않음
            SessionPtr session = std::move(operation->session);
            switch (operation->type)
            {
                case Operation::Type::Accept:
                {
                    OnAccept(static_cast<AcceptOperation&>(*operation), succeeded);
                }
                break;

                case Operation::Type::Receive:
                {
                    OnReceive(session, bytes, succeeded);
                }
                break;

                case Operation::Type::Send:
                {
                    OnSent(session, bytes, succeeded);
                }
                break;
            }

            // 작업 하나의 처리가 끝났으므로 pendingOperations를 1 줄임 (Stop()은 이 값이 0이 되기를 기다림)
            // 다음 받기를 걸 때 1을 먼저 더한 뒤 여기서 빼므로, 받기가 이어지는 동안에는 0이 되지 않음
            session.reset();
            CompleteOne();
        }
    }

    // 걸어 둔 작업 하나의 처리가 끝났음을 기록하고, 남은 작업이 없으면 기다리는 Stop()을 깨움
    void IocpServer::CompleteOne()
    {
        if (--pendingOperations == 0)
        {
            std::lock_guard<std::mutex> lock(drainedMutex);
            drained.notify_all();
        }
    }

    // 다음 연결이 쓸 소켓을 만들어 OS에 접속 받기를 하나 걸어 둠
    // 걸지 못하면 posted가 false로 남고, Sweep()이 나중에 다시 걺
    // Stop()이 리스너를 닫은 뒤에는 걸지 않음
    void IocpServer::PostAccept(AcceptOperation& operation)
    {
        std::lock_guard<std::mutex> lock(acceptMutex);
        operation.posted = false;
        if (listener == INVALID_SOCKET)
        {
            return;
        }

        operation.socket = WSASocketW(AF_INET, SOCK_STREAM, IPPROTO_TCP, nullptr, 0, WSA_FLAG_OVERLAPPED);
        if (operation.socket == INVALID_SOCKET)
        {
            return;
        }

        operation.Clear();
        operation.posted = true;

        // AcceptEx가 끝나기도 전에 다른 Worker 스레드가 완료 통지를 처리할 수 있어, 부르기 전에 먼저 셈
        pendingOperations++;

        // 네 번째 인자 0 - 첫 데이터를 기다리지 않고 접속만 되면 바로 완료됨
        DWORD bytes = 0;
        if (WillComplete(acceptEx(listener, operation.socket, operation.addresses, 0,
                AddressSize, AddressSize, &bytes, &operation) != FALSE) == false)
        {
            // 걸지 못했으면 완료 통지가 오지 않으므로 여기서 되돌림
            CloseSocket(operation.socket);
            operation.posted = false;
            CompleteOne();
        }
    }

    // 걸어 둔 접속 받기가 끝났을 때 불림 (실패로 끝났을 때도 불림)
    // 다음 접속 받기를 다시 걸고, 접속한 연결을 Register()로 등록함
    void IocpServer::OnAccept(AcceptOperation& operation, bool succeeded)
    {
        // 아래 PostAccept()가 operation.socket에 다음 연결용 소켓을 넣으므로, 이번 소켓을 먼저 꺼내 둠
        SOCKET accepted = operation.socket;
        operation.socket = INVALID_SOCKET;

        // ready - 이 연결을 써도 되는지 (접속에 성공했고, 리스너의 설정도 이어받았는지)
        // AcceptEx로 받은 소켓은 리스너의 설정을 직접 이어받아야 shutdown 등을 쓸 수 있음
        bool ready = false;
        if (succeeded)
        {
            std::lock_guard<std::mutex> lock(acceptMutex);
            ready = listener != INVALID_SOCKET
                && setsockopt(accepted, SOL_SOCKET, SO_UPDATE_ACCEPT_CONTEXT,
                    reinterpret_cast<const char*>(&listener), sizeof(listener)) == 0;
        }

        // 이 연결을 처리하기 전에 다음 접속 받기부터 걸어, 새 접속을 받지 못하는 틈을 줄임
        PostAccept(operation);

        if (ready)
        {
            Register(accepted);
        }
        else
        {
            CloseSocket(accepted);
        }
    }

    // 접속한 소켓으로 Session을 만들어 목록에 넣고, Connected 이벤트를 넣은 뒤 첫 받기를 걺
    // 서버가 종료 중이거나 연결 수가 maxSessions에 도달했으면 바로 닫음
    void IocpServer::Register(SOCKET accepted)
    {
        // TCP_NODELAY - 네이글 알고리즘(작은 데이터를 모아서 보내는 TCP 기본 동작)을 꺼, 작은 메시지도 바로 보내게 함
        BOOL noDelay = TRUE;
        setsockopt(accepted, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char*>(&noDelay), sizeof(noDelay));

        // 소켓을 완료 큐에 연결함 (그래야 이 소켓의 받기와 보내기가 끝났을 때 Worker 스레드가 꺼낼 수 있음)
        if (CreateIoCompletionPort(reinterpret_cast<HANDLE>(accepted), completionPort, 0, 0) == nullptr)
        {
            CloseSocket(accepted);
            return;
        }

        SessionPtr session;
        {
            std::lock_guard<std::mutex> lock(sessionsMutex);
            if (stopping || sessions.size() >= config.maxSessions)
            {
                CloseSocket(accepted);
                return;
            }

            session = std::make_shared<Session>(nextId++, accepted, config.maxPayload, liveSessions);
            sessions[session->id] = session;
        }

        // Connected 이벤트는 첫 받기를 걸기 전에 넣음
        // (받기를 먼저 걸면 다른 Worker 스레드가 첫 메시지의 Frame을 Connected보다 먼저 넣을 수 있음)
        std::vector<QueuedEvent> items(1);
        items[0].event.type = NetEvent::Type::Connected;
        items[0].event.session = session->id;
        Push(items);

        if (PostReceive(session) == false)
        {
            // 걸린 받기가 없으면 나중에 정리해 줄 곳이 없으므로 여기서 바로 정리함
            Finish(session, CloseReason::Error);
        }
    }

    // OS에 받기를 하나 걸어 둠
    // 소켓이 이미 닫혔거나 걸지 못하면 false (이때는 부른 쪽이 Finish()를 불러야 함)
    bool IocpServer::PostReceive(const SessionPtr& session)
    {
        std::lock_guard<std::mutex> lock(session->mutex);
        if (session->socket == INVALID_SOCKET)
        {
            return false;
        }

        WSABUF buffer;
        buffer.buf = reinterpret_cast<char*>(session->received);
        buffer.len = sizeof(session->received);
        DWORD flags = 0;

        // WSARecv를 부르자마자 다른 Worker 스레드가 완료 통지를 처리할 수 있어, 필요한 준비를 먼저 끝냄
        // receiveOperation.session - 받기가 끝날 때까지 Session이 해제되지 않게 붙잡아 둠
        session->receiveOperation.Clear();
        session->receiveOperation.session = session;
        pendingOperations++;
        if (WillComplete(WSARecv(session->socket, &buffer, 1, nullptr, &flags,
                &session->receiveOperation, nullptr) == 0) == false)
        {
            // 걸지 못했으면 완료 통지가 오지 않으므로 여기서 되돌림
            session->receiveOperation.session.reset();
            CompleteOne();
            return false;
        }

        return true;
    }

    // 받기가 끝났을 때 불림, 완성된 메시지를 Frame 이벤트로 넣고 다음 받기를 걺
    void IocpServer::OnReceive(const SessionPtr& session, size_t bytes, bool succeeded)
    {
        // 연결이 끝난 경우 - bytes가 0이면 상대가 정상적으로 닫은 것이고, 실패면 연결이 깨졌거나 서버가 소켓을 닫은 것
        if (succeeded == false || bytes == 0)
        {
            Finish(session, succeeded ? CloseReason::PeerClosed : CloseReason::Error);
            return;
        }

        session->lastReceived = Clock::now().time_since_epoch().count();

        bool closing;
        {
            std::lock_guard<std::mutex> lock(session->mutex);
            closing = session->closing;
        }

        // Close()를 부른 연결이면 받은 데이터는 버리고 다음 받기만 다시 걺 (상대가 닫는 것을 받기로 알아내야 하기 때문)
        if (closing == false)
        {
            session->reader.Append(session->received, bytes);

            std::vector<QueuedEvent> items;
            std::vector<uint8_t> payload;
            rank::FrameReader::Result result;
            // 한 번에 받은 데이터에 메시지가 여러 개 들어 있거나 일부만 들어 있을 수 있어, 완성된 것만 모두 꺼냄
            while ((result = session->reader.Next(payload)) == rank::FrameReader::Result::Frame)
            {
                QueuedEvent item;
                item.event.type = NetEvent::Type::Frame;
                item.event.session = session->id;
                item.event.payload = std::move(payload);
                item.session = session;
                items.push_back(std::move(item));
                payload.clear();
            }

            // 큐에 넣기 전에 먼저 셈 (넣은 뒤에 세면 로직 스레드가 먼저 꺼내 queuedFrames가 음수가 될 수 있음)
            int queued = session->queuedFrames += static_cast<int>(items.size());
            Push(items);

            // 아래 두 경우에 끊더라도, 그 전에 완성된 메시지는 위에서 이미 이벤트 큐에 넣었으므로 로직 스레드에 전달됨
            if (result == rank::FrameReader::Result::Error)
            {
                Finish(session, CloseReason::BadFrame);
                return;
            }

            if (queued > config.maxQueuedFrames)
            {
                Finish(session, CloseReason::ReceiveOverflow);
                return;
            }
        }

        if (PostReceive(session) == false)
        {
            Finish(session, CloseReason::Error);
        }
    }

    // Finish - 연결 하나를 정리함 (목록에서 빼고, 소켓을 닫고, Closed 이벤트를 넣음)
    // 연결을 정리하는 유일한 곳이며, 걸어 둔 받기가 없을 때 연결마다 한 번만 불림
    // reason - 끊긴 이유 (Abort()나 Close()가 먼저 적어 둔 이유가 있으면 그것을 씀)
    void IocpServer::Finish(const SessionPtr& session, CloseReason reason)
    {
        {
            std::lock_guard<std::mutex> lock(sessionsMutex);
            sessions.erase(session->id);
        }

        {
            std::lock_guard<std::mutex> lock(session->mutex);
            CloseSocket(session->socket);
            if (session->reason == CloseReason::None)
            {
                session->reason = reason;
            }

            reason = session->reason;
        }

        // 목록에서 뺀 뒤에 넣으므로, 로직 스레드가 Closed를 받았을 때는 Send()와 Close()가 이 연결에 아무 일도 하지 않음
        std::vector<QueuedEvent> items(1);
        items[0].event.type = NetEvent::Type::Closed;
        items[0].event.session = session->id;
        items[0].event.reason = reason;
        Push(items);
    }

    // Abort - 못 보낸 데이터를 버리고 연결을 바로 끊음
    // 여기서는 소켓만 닫음 -> 걸어 둔 받기가 실패로 끝나면 OnReceive()가 Finish()를 불러 정리함
    // (Finish()는 걸어 둔 받기가 없을 때만 부를 수 있어 여기서 직접 부르지 않음)
    // reason - 끊는 이유 (먼저 적어 둔 이유가 있으면 바꾸지 않음)
    void IocpServer::Abort(Session& session, CloseReason reason)
    {
        std::lock_guard<std::mutex> lock(session.mutex);
        if (session.reason == CloseReason::None)
        {
            session.reason = reason;
        }

        CloseSocket(session.socket);
    }

    void IocpServer::Send(SessionId id, const std::vector<uint8_t>& frame)
    {
        SessionPtr session = Find(id);
        if (session == nullptr)
        {
            return;
        }

        bool overflow = false;
        {
            std::lock_guard<std::mutex> lock(session->mutex);
            if (session->socket == INVALID_SOCKET || session->closing)
            {
                return;
            }

            // overflow - 이 메시지까지 더하면 못 보낸 데이터가 한도를 넘는지 (상대가 데이터를 받지 않아 쌓이는 경우)
            overflow = session->UnsentBytes() + frame.size() > config.maxSendBytes;
            if (overflow == false)
            {
                // 일단 waiting에 쌓고, 보내는 중이 아니면 바로 보내기를 걺
                // (보내는 중이면 OnSent()가 지금 보내는 데이터를 다 보낸 뒤 이어서 보냄)
                session->waiting.insert(session->waiting.end(), frame.begin(), frame.end());
                if (session->isSending == false && PostSend(session) == false)
                {
                    // 소켓만 닫으면, 걸어 둔 받기가 실패로 끝나면서 연결이 정리됨
                    CloseSocket(session->socket);
                }
            }
        }

        // Abort()도 session->mutex를 잡으므로, 위에서 락을 푼 뒤에 부름 (잡은 채로 부르면 교착 상태가 됨)
        if (overflow)
        {
            Abort(*session, CloseReason::SendOverflow);
        }
    }

    // OS에 보내기를 하나 걸어 둠 (session->mutex를 잡고 불러야 함)
    // sending에 남은 데이터를 보내고, 남은 것이 없으면 waiting에 쌓인 데이터를 옮겨 와 보냄
    // 보내기도 연결마다 1개만 걸어 데이터가 섞이지 않게 함
    // 걸지 못하면 false (이때는 부른 쪽이 소켓을 닫아야 함)
    bool IocpServer::PostSend(const SessionPtr& session)
    {
        // sending을 다 보냈으면 waiting과 맞바꿈
        // (보내는 동안 OS가 sending을 읽으므로, 새 데이터는 waiting에 따로 모아 둠)
        if (session->sentBytes == session->sending.size())
        {
            session->sending.swap(session->waiting);
            session->waiting.clear();
            session->sentBytes = 0;
        }

        WSABUF buffer;
        buffer.buf = reinterpret_cast<char*>(session->sending.data() + session->sentBytes);
        buffer.len = static_cast<ULONG>(session->sending.size() - session->sentBytes);

        // WSASend를 부르자마자 다른 Worker 스레드가 완료 통지를 처리할 수 있어, 필요한 준비를 먼저 끝냄
        // sendOperation.session - 보내기가 끝날 때까지 Session이 해제되지 않게 붙잡아 둠
        session->sendOperation.Clear();
        session->sendOperation.session = session;
        session->isSending = true;
        pendingOperations++;
        if (WillComplete(WSASend(session->socket, &buffer, 1, nullptr, 0,
                &session->sendOperation, nullptr) == 0) == false)
        {
            // 걸지 못했으면 완료 통지가 오지 않으므로 여기서 되돌림
            session->sendOperation.session.reset();
            session->isSending = false;
            CompleteOne();
            return false;
        }

        return true;
    }

    // 보내기가 끝났을 때 불림, 남은 데이터가 있으면 이어서 보냄
    // 다 보냈고 Close()를 부른 연결이면 더 보낼 것이 없다고 상대에게 알림(shutdown)
    void IocpServer::OnSent(const SessionPtr& session, size_t bytes, bool succeeded)
    {
        std::lock_guard<std::mutex> lock(session->mutex);
        session->isSending = false;

        // 보내는 동안 다른 곳에서 이미 소켓을 닫았으면 할 일이 없음
        if (session->socket == INVALID_SOCKET)
        {
            return;
        }

        // 보내지 못했으면 소켓만 닫음 (걸어 둔 받기가 실패로 끝나면서 연결이 정리됨)
        if (succeeded == false)
        {
            CloseSocket(session->socket);
            return;
        }

        // 남은 데이터 - sending에서 아직 못 보낸 부분과, 보내는 동안 waiting에 쌓인 데이터
        session->sentBytes += bytes;
        if (session->UnsentBytes() > 0)
        {
            if (PostSend(session) == false)
            {
                CloseSocket(session->socket);
            }
        }
        else if (session->closing)
        {
            shutdown(session->socket, SD_SEND);
        }
    }

    // Close 진행 순서
    //   1. 아직 못 보낸 데이터를 마저 보냄 (OnSent()가 이어서 보냄)
    //   2. 다 보내면 shutdown으로 더 보낼 것이 없다고 상대에게 알림
    //   3. 상대가 연결을 닫으면 걸어 둔 받기가 0바이트로 끝나고, Finish()가 정리함
    // closeTimeout 안에 끝나지 않으면 Sweep()이 강제로 끊음
    // 바로 closesocket을 부르지 않는 이유 - 보내던 데이터가 사라질 수 있음
    void IocpServer::Close(SessionId id)
    {
        SessionPtr session = Find(id);
        if (session == nullptr)
        {
            return;
        }

        std::lock_guard<std::mutex> lock(session->mutex);
        if (session->socket == INVALID_SOCKET || session->closing)
        {
            return;
        }

        session->closing = true;
        session->closeDeadline = Clock::now() + config.closeTimeout;
        session->reason = CloseReason::Requested;
        // 보내는 중이 아니면 남은 데이터가 없으므로 바로 알림 (보내는 중이면 다 보낸 뒤 OnSent()가 알림)
        if (session->isSending == false)
        {
            shutdown(session->socket, SD_SEND);
        }
    }

    bool IocpServer::Wait(std::vector<NetEvent>& events, int timeoutMs)
    {
        events.clear();
        Sweep();

        std::vector<QueuedEvent> items;
        {
            std::unique_lock<std::mutex> lock(eventsMutex);
            // 이벤트가 있거나 Wake()가 불렸으면 기다리지 않고 바로 넘어감
            eventsReady.wait_for(lock, std::chrono::milliseconds(timeoutMs), [this] { return wakeRequested || queue.empty() == false; });

            // 큐를 통째로 맞바꿔 꺼냄 (락을 잡는 시간을 줄여 Worker 스레드가 기다리지 않게 함)
            items.swap(queue);
            wakeRequested = false;
        }

        events.reserve(items.size());
        for (QueuedEvent& item : items)
        {
            // session은 Frame일 때만 들어 있음, 메시지를 꺼냈으므로 아직 꺼내지 않은 메시지 수를 줄임
            if (item.session != nullptr)
            {
                item.session->queuedFrames--;
            }

            events.push_back(std::move(item.event));
        }

        return events.empty() == false;
    }

    void IocpServer::Wake()
    {
        {
            std::lock_guard<std::mutex> lock(eventsMutex);
            // 로직 스레드가 아직 Wait()에 들어가지 않았어도 놓치지 않게 기록해 둠 (다음 Wait()가 바로 끝남)
            wakeRequested = true;
        }

        eventsReady.notify_one();
    }

    // 이벤트를 큐에 넣고, Wait()에서 기다리는 로직 스레드를 깨움
    void IocpServer::Push(std::vector<QueuedEvent>& items)
    {
        if (items.empty())
        {
            return;
        }

        {
            std::lock_guard<std::mutex> lock(eventsMutex);
            for (QueuedEvent& item : items)
            {
                queue.push_back(std::move(item));
            }
        }

        eventsReady.notify_one();
    }

    // Sweep - 시간이 다 된 연결을 끊고, 걸지 못한 접속 받기를 다시 걺
    // 끊는 대상 - idleTimeout 동안 아무것도 안 보낸 연결, Close() 뒤 closeTimeout이 지난 연결
    // 모든 연결을 훑으므로 idleTimeout의 1/4마다(최소 10ms, 최대 1초) 한 번만 함
    void IocpServer::Sweep()
    {
        Clock::time_point now = Clock::now();
        if (now < nextSweep)
        {
            return;
        }

        nextSweep = now + std::clamp(config.idleTimeout / 4, std::chrono::milliseconds(10), std::chrono::milliseconds(1000));

        // 목록을 복사해 두고 확인함 (확인하는 동안 sessionsMutex를 잡고 있지 않기 위함)
        std::vector<SessionPtr> all;
        {
            std::lock_guard<std::mutex> lock(sessionsMutex);
            all.reserve(sessions.size());
            for (const auto& entry : sessions)
            {
                all.push_back(entry.second);
            }
        }

        for (const SessionPtr& session : all)
        {
            bool expired;
            {
                std::lock_guard<std::mutex> lock(session->mutex);
                Clock::time_point last{Clock::duration(session->lastReceived.load())};
                expired = session->closing ? now > session->closeDeadline : now - last > config.idleTimeout;
            }

            if (expired)
            {
                // Close()를 부른 연결이면 이유가 이미 Requested로 적혀 있어 IdleTimeout으로 바뀌지 않음
                Abort(*session, CloseReason::IdleTimeout);
            }
        }

        // PostAccept()도 acceptMutex를 잡으므로, 다시 걸 것을 모아 두고 락을 푼 뒤에 부름
        std::vector<AcceptOperation*> unposted;
        {
            std::lock_guard<std::mutex> lock(acceptMutex);
            for (const std::unique_ptr<AcceptOperation>& operation : accepts)
            {
                if (operation->posted == false)
                {
                    unposted.push_back(operation.get());
                }
            }
        }

        for (AcceptOperation* operation : unposted)
        {
            PostAccept(*operation);
        }
    }

    IocpServer::SessionPtr IocpServer::Find(SessionId id) const
    {
        std::lock_guard<std::mutex> lock(sessionsMutex);
        auto found = sessions.find(id);
        return found == sessions.end() ? nullptr : found->second;
    }

    size_t IocpServer::ConnectionCount() const
    {
        std::lock_guard<std::mutex> lock(sessionsMutex);
        return sessions.size();
    }
}
