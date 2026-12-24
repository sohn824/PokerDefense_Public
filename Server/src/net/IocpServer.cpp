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

        // 접속이 끝났지만 서버가 아직 받아 가지 않은 연결을 OS가 쌓아 두는 수, 넘으면 접속이 거절됨
        // SOMAXCONN만 쓰면 200개 정도라, 서버를 다시 켠 직후처럼 한꺼번에 몰리면 모자람
        constexpr int ListenBacklog = 4096;

        void CloseSocket(SOCKET& socket)
        {
            if (socket != INVALID_SOCKET)
            {
                closesocket(socket);
                socket = INVALID_SOCKET;
            }
        }

        // WSARecv·WSASend·AcceptEx를 부른 뒤 완료 통지가 올지 확인
        // (바로 끝났어도 통지는 큐로 오고, 실패 중에는 WSA_IO_PENDING만 "아직 진행 중"이라는 뜻)
        bool WillComplete(bool succeeded)
        {
            return succeeded || WSAGetLastError() == WSA_IO_PENDING;
        }
    }

    /**
     * Operation - OS에 걸어 둔 작업 하나
     *
     * OVERLAPPED를 상속해, 완료 통지로 돌아온 OVERLAPPED 포인터에서 어느 작업인지 바로 알 수 있음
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
        SessionPtr session;  // 작업이 걸려 있는 동안만 들고 있음 (Accept는 비움)
    };

    struct IocpServer::AcceptOperation : Operation
    {
        AcceptOperation()
            : Operation(Type::Accept)
        {
        }

        SOCKET socket = INVALID_SOCKET;  // 다음 연결이 쓸 소켓 (AcceptEx는 소켓을 미리 만들어 넘겨야 함)
        bool posted = false;
        char addresses[AddressSize * 2] = {};
    };

    /**
     * Session - 접속한 클라이언트 하나의 상태
     *
     * mutex는 소켓과 보내기 상태를 지킴
     * 소켓을 쓰는 호출과 닫는 호출을 같은 락으로 묶어, 닫힌 뒤 다른 연결이 받은 같은 핸들 값에 쓰는 일을 막음
     * reader와 received는 락 없이 씀 (받기가 항상 1개라 한 번에 한 스레드만 만짐)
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
        uint8_t received[2048];

        Operation sendOperation{Operation::Type::Send};
        std::vector<uint8_t> sending;  // 지금 보내는 중인 데이터 (끝날 때까지 OS가 읽으므로 바꾸면 안 됨)
        size_t sentBytes = 0;          // sending에서 이미 보낸 바이트 수
        std::vector<uint8_t> waiting;  // 보내는 중에 새로 들어온 데이터 (다음에 한꺼번에 보냄)
        bool isSending = false;

        bool closing = false;  // Close를 불러 남은 데이터만 보내고 끊을 연결
        Clock::time_point closeDeadline;
        CloseReason reason = CloseReason::None;

        std::atomic<Clock::rep> lastReceived{Clock::now().time_since_epoch().count()};
        std::atomic<int> queuedFrames{0};
        std::atomic<int>& live;
    };

    IocpServer::IocpServer(Config config)
        : config(config)
    {
    }

    IocpServer::~IocpServer()
    {
        Stop();
    }

    bool IocpServer::Start(uint16_t requestedPort)
    {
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
    //   4. Worker 스레드에 종료 신호를 보내고 기다림
    // 3을 건너뛰면 OS가 아직 쓰는 버퍼를 해제하게 됨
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

        // overlapped가 비어 있는 통지를 종료 신호로 씀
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

    // Worker 스레드 본체 - 끝난 작업을 하나씩 꺼내 처리
    void IocpServer::Work()
    {
        for (;;)
        {
            DWORD bytes = 0;
            ULONG_PTR key = 0;
            OVERLAPPED* overlapped = nullptr;
            bool succeeded = GetQueuedCompletionStatus(completionPort, &bytes, &key, &overlapped, INFINITE) != FALSE;
            if (overlapped == nullptr)
            {
                return;
            }

            Operation* operation = static_cast<Operation*>(overlapped);

            // 작업이 들고 있던 참조를 넘겨받음 (처리하는 동안 Session이 해제되지 않음)
            SessionPtr session = std::move(operation->session);
            switch (operation->type)
            {
                case Operation::Type::Accept:
                    OnAccept(static_cast<AcceptOperation&>(*operation), succeeded);
                    break;
                case Operation::Type::Receive:
                    OnReceive(session, bytes, succeeded);
                    break;
                case Operation::Type::Send:
                    OnSent(session, bytes, succeeded);
                    break;
            }

            // 처리하면서 새로 건 작업은 이미 세었으므로, 연결이 살아 있는데 0이 되는 일은 없음
            session.reset();
            CompleteOne();
        }
    }

    void IocpServer::CompleteOne()
    {
        if (--pendingOperations == 0)
        {
            std::lock_guard<std::mutex> lock(drainedMutex);
            drained.notify_all();
        }
    }

    // 다음 연결을 받을 소켓을 만들어 접속 받기를 걸어 둠
    // 실패하면 posted가 false로 남고, Sweep이 다시 걸어 줌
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
        pendingOperations++;

        // 네 번째 인자 0 - 첫 데이터를 기다리지 않고 접속만 되면 바로 완료됨
        DWORD bytes = 0;
        if (WillComplete(acceptEx(listener, operation.socket, operation.addresses, 0,
                AddressSize, AddressSize, &bytes, &operation) != FALSE) == false)
        {
            CloseSocket(operation.socket);
            operation.posted = false;
            CompleteOne();
        }
    }

    void IocpServer::OnAccept(AcceptOperation& operation, bool succeeded)
    {
        SOCKET accepted = operation.socket;
        operation.socket = INVALID_SOCKET;

        // AcceptEx로 받은 소켓은 리스너의 설정을 직접 이어받아야 shutdown 등을 쓸 수 있음
        bool ready = false;
        if (succeeded)
        {
            std::lock_guard<std::mutex> lock(acceptMutex);
            ready = listener != INVALID_SOCKET
                && setsockopt(accepted, SOL_SOCKET, SO_UPDATE_ACCEPT_CONTEXT,
                    reinterpret_cast<const char*>(&listener), sizeof(listener)) == 0;
        }

        // 받을 자리를 먼저 채우고 나서 이 연결을 처리함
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

    void IocpServer::Register(SOCKET accepted)
    {
        // 작은 메시지를 모아 보내느라 늦추지 않게 함
        BOOL noDelay = TRUE;
        setsockopt(accepted, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char*>(&noDelay), sizeof(noDelay));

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

        // 받기를 걸기 전에 넣어야 첫 메시지보다 Connected가 먼저 전달됨
        std::vector<QueuedEvent> items(1);
        items[0].event.type = NetEvent::Type::Connected;
        items[0].event.session = session->id;
        Push(items);

        if (PostReceive(session) == false)
        {
            Finish(session, CloseReason::Error);
        }
    }

    // 받기를 하나 걸어 둠, 소켓이 이미 닫혔거나 걸지 못하면 false (이때는 부른 쪽이 Finish를 불러야 함)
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

        session->receiveOperation.Clear();
        session->receiveOperation.session = session;
        pendingOperations++;
        if (WillComplete(WSARecv(session->socket, &buffer, 1, nullptr, &flags,
                &session->receiveOperation, nullptr) == 0) == false)
        {
            session->receiveOperation.session.reset();
            CompleteOne();
            return false;
        }

        return true;
    }

    void IocpServer::OnReceive(const SessionPtr& session, size_t bytes, bool succeeded)
    {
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

        // 끊기로 한 연결이 보낸 데이터는 버리고, 상대가 닫을 때까지 받기만 계속함
        if (closing == false)
        {
            session->reader.Append(session->received, bytes);

            std::vector<QueuedEvent> items;
            std::vector<uint8_t> payload;
            rank::FrameReader::Result result;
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

            int queued = session->queuedFrames += static_cast<int>(items.size());
            Push(items);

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

    // Finish - 연결 하나를 정리하는 유일한 곳, 받기가 더 걸려 있지 않을 때 한 번만 불림
    // reason - 끊긴 이유 (Abort나 Close가 먼저 적어 둔 이유가 있으면 그것을 씀)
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

        std::vector<QueuedEvent> items(1);
        items[0].event.type = NetEvent::Type::Closed;
        items[0].event.session = session->id;
        items[0].event.reason = reason;
        Push(items);
    }

    // Abort - 남은 데이터를 보내지 않고 바로 끊음
    // 소켓만 닫고, 정리는 걸어 둔 받기가 실패로 끝날 때 Finish가 함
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

            overflow = session->UnsentBytes() + frame.size() > config.maxSendBytes;
            if (overflow == false)
            {
                session->waiting.insert(session->waiting.end(), frame.begin(), frame.end());
                if (session->isSending == false && PostSend(session) == false)
                {
                    CloseSocket(session->socket);
                }
            }
        }

        if (overflow)
        {
            Abort(*session, CloseReason::SendOverflow);
        }
    }

    // sending의 남은 부분을, 다 보냈으면 waiting을 옮겨 와 보냄 (session->mutex를 잡고 부름)
    // 보내기도 연결마다 1개만 걸어 데이터가 섞이지 않게 함
    bool IocpServer::PostSend(const SessionPtr& session)
    {
        if (session->sentBytes == session->sending.size())
        {
            session->sending.swap(session->waiting);
            session->waiting.clear();
            session->sentBytes = 0;
        }

        WSABUF buffer;
        buffer.buf = reinterpret_cast<char*>(session->sending.data() + session->sentBytes);
        buffer.len = static_cast<ULONG>(session->sending.size() - session->sentBytes);

        session->sendOperation.Clear();
        session->sendOperation.session = session;
        session->isSending = true;
        pendingOperations++;
        if (WillComplete(WSASend(session->socket, &buffer, 1, nullptr, 0,
                &session->sendOperation, nullptr) == 0) == false)
        {
            session->sendOperation.session.reset();
            session->isSending = false;
            CompleteOne();
            return false;
        }

        return true;
    }

    void IocpServer::OnSent(const SessionPtr& session, size_t bytes, bool succeeded)
    {
        std::lock_guard<std::mutex> lock(session->mutex);
        session->isSending = false;
        if (session->socket == INVALID_SOCKET)
        {
            return;
        }

        if (succeeded == false)
        {
            CloseSocket(session->socket);
            return;
        }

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

    // 바로 closesocket을 부르면 보내던 데이터가 사라질 수 있음
    // 그래서 다 보낸 뒤 "더 보낼 것 없음"만 알리고(shutdown), 상대가 닫으면 정리함
    // (closeTimeout 안에 닫지 않으면 Sweep이 끊음)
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
            eventsReady.wait_for(lock, std::chrono::milliseconds(timeoutMs), [this] { return wakeRequested || queue.empty() == false; });
            items.swap(queue);
            wakeRequested = false;
        }

        events.reserve(items.size());
        for (QueuedEvent& item : items)
        {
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
            wakeRequested = true;
        }

        eventsReady.notify_one();
    }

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

    // Sweep - 오래 조용한 연결을 끊고, 걸지 못한 접속 받기를 다시 걺
    // 모든 연결을 훑으므로 idleTimeout의 1/4마다(최소 10ms, 최대 1초) 한 번만 함
    void IocpServer::Sweep()
    {
        Clock::time_point now = Clock::now();
        if (now < nextSweep)
        {
            return;
        }

        nextSweep = now + std::clamp(config.idleTimeout / 4, std::chrono::milliseconds(10), std::chrono::milliseconds(1000));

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
                Abort(*session, CloseReason::IdleTimeout);
            }
        }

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
