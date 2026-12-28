#pragma once

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <memory>
#include <mutex>
#include <thread>
#include <unordered_map>
#include <vector>

#include <winsock2.h>
#include <mswsock.h>

namespace net
{
    // 접속마다 1씩 올려 붙이는 번호 (소켓 핸들은 닫은 뒤 다른 접속이 같은 값을 받을 수 있어 따로 셈)
    using SessionId = uint64_t;

    // 연결이 끊긴 이유
    enum class CloseReason
    {
        None,
        PeerClosed,       // 상대가 정상적으로 닫음
        Requested,        // Close를 부름
        BadFrame,         // 길이가 0이거나 maxPayload를 넘음
        IdleTimeout,      // idleTimeout 동안 아무것도 안 옴
        SendOverflow,     // 상대가 받지 않아 보낼 데이터가 maxSendBytes를 넘게 쌓임
        ReceiveOverflow,  // 처리하지 못한 메시지가 maxQueuedFrames를 넘게 쌓임
        Error,            // 연결이 깨짐
        Stopped,          // 서버 종료
    };

    /**
     * NetEvent - Worker 스레드가 로직 스레드에게 "이 네트워크 연결에 어떤 일이 생겼다"고 전하는 이벤트
     *
     * 한 연결의 순서는 항상 Connected 1번 -> Frame 0번 이상 -> Closed 1번
     * (서버를 Stop하면 Wait()로 꺼내지 않은 이벤트는 버려져 Closed 이벤트가 오지 않을 수 있음)
     */
    struct NetEvent
    {
        enum class Type
        {
            Connected,
            Frame,
            Closed,
        };

        Type type = Type::Connected;                // 생긴 일의 종류
        SessionId session = 0;                      // 어느 연결에 생긴 일인지 나타내는 번호
        std::vector<uint8_t> payload;               // Frame일 때 메시지 본문 (앞의 길이 4바이트 제외)
        CloseReason reason = CloseReason::None;     // Closed일 때 끊긴 이유
    };

    /**
     * IocpServer - IOCP로 여러 연결을 유지하는 TCP 서버
     *
     * IOCP는 받기와 보내기를 OS에 맡겨 두고, 끝난 것만 완료 큐에서 꺼내 처리하는 방식
     * select처럼 매번 모든 소켓을 훑지 않으므로, 조용한 연결이 많아도 비용이 거의 늘지 않음
     *
     * 스레드 역할
     *   Worker 스레드(workers개) - 끝난 접속, 받기, 보내기를 처리하고, 생긴 일을 NetEvent로 이벤트 큐에 넣음
     *   로직 스레드(1개, IocpServer를 사용하는 쪽의 스레드) - Wait()로 이벤트를 꺼내 처리하고, Send()와 Close()를 부름
     * 서버의 게임 상태(로비, 대전 등)는 로직 스레드만 접근하므로, 게임 로직 코드에는 락이 필요 없음
     *
     * 연결의 수명
     *   받기는 연결마다 항상 1개만 걸어 둠 -> 메시지 순서가 지켜지고, 연결을 정리하는 곳도 한 곳이 됨
     *   어떤 이유로 끊든 정리는 마지막 받기가 끝난 뒤 Finish()가 함 -> 목록에서 빼고 소켓을 닫고 Closed를 넘김
     *   걸어 둔 받기와 보내기마다 Session의 shared_ptr을 하나씩 들고 있어, 작업이 끝나기 전에 메모리가 해제되지 않음
     */
    class IocpServer
    {
    public:
        struct Config
        {
            int workers = 4;
            uint32_t maxPayload = 1024;                    // 메시지 본문 최대 크기, 넘으면 끊음
            size_t maxSessions = 10000;                    // 동시 연결 한도, 넘는 연결은 받자마자 닫음
            size_t maxSendBytes = 64 * 1024;               // 연결마다 아직 못 보낸 데이터의 한도
            int maxQueuedFrames = 256;                     // 연결마다 로직 스레드가 아직 꺼내지 않은 메시지의 한도
            int pendingAccepts = 64;                       // 미리 걸어 두는 접속 받기 수
            std::chrono::milliseconds idleTimeout{15000};  // 이 시간 동안 아무것도 안 오면 연결을 끊음
            std::chrono::milliseconds closeTimeout{3000};  // Close()를 부른 때부터 이 시간이 지나도 안 끊기면 강제로 끊음
        };

        explicit IocpServer(Config config);
        ~IocpServer();

        IocpServer(const IocpServer&) = delete;
        IocpServer& operator=(const IocpServer&) = delete;

        // port로 서버를 열고 Worker 스레드를 시작함, 포트를 열지 못하면(이미 사용 중 등) false
        // port가 0이면 OS가 빈 포트를 고름 (실제로 열린 포트 번호는 Port()로 확인)
        // 한 객체로 한 번만 시작할 수 있고, 부르기 전에 WSAStartup을 해 두어야 함
        bool Start(uint16_t port);

        // 모든 연결을 바로 끊고(못 보낸 데이터는 버림), 걸어 둔 작업이 전부 끝난 뒤 Worker 스레드를 종료함
        // 로직 스레드에서 불러야 하며, 이미 멈췄으면 아무 일도 하지 않음 (소멸자에서도 부름)
        void Stop();

        // 이벤트가 생길 때까지 최대 timeoutMs 동안 기다린 뒤, 쌓인 이벤트를 모두 꺼내 events에 담음 (events의 기존 내용은 지움)
        // 꺼낸 이벤트가 없으면 false (시간이 다 됐거나 Wake()로 깨어난 경우)
        // idleTimeout 동안 아무것도 보내지 않은 연결을 끊는 일도 여기서 하므로, 로직 스레드가 계속 불러야 함
        bool Wait(std::vector<NetEvent>& events, int timeoutMs);

        // 이벤트를 기다리며 멈춰 있는 로직 스레드를 깨움 (Wait()가 timeoutMs를 다 기다리지 않고 바로 끝남)
        // 다른 스레드(저장 스레드 등)가 로직 스레드에 할 일이 생겼다고 알려야 할 때 부름
        void Wake();

        // id 연결에 메시지 하나를 보냄 (메시지를 다 보낼 때까지 Send() 함수 내에서 기다리지 않고 바로 return)
        // (앞서 보내던 메시지가 있으면 그 뒤에 이어서 보냄)
        // frame - 보낼 메시지 전체 (본문 앞에 길이 4바이트를 붙인 것)
        // 이미 끊겼거나 Close()를 부른 연결이면 아무 일도 하지 않음
        // 아직 못 보낸 데이터가 maxSendBytes를 넘게 되면 보내지 않고 연결을 끊음
        void Send(SessionId id, const std::vector<uint8_t>& frame);

        // id 연결을 끊기 시작함 (다 끊길 때까지 Close() 함수 내에서 기다리지 않으며, 연결이 다 끊기면 Closed 이벤트가 옴)
        // 이미 Send()한 데이터를 다 보낸 뒤 상대가 닫기를 기다림
        // Close()를 부른 때부터 closeTimeout이 지나도 끝나지 않으면, 못 보낸 데이터가 있어도 강제로 끊음
        // 부른 뒤에 새로 도착한 메시지는 버림 (이미 이벤트 큐에 들어간 메시지는 그대로 Wait()로 나옴)
        void Close(SessionId id);

        uint16_t Port() const { return port; }
        size_t ConnectionCount() const;

        // 아직 메모리에서 해제되지 않은 Session 수 (메모리 누수 확인 용도)
        // 연결이 끊겨 ConnectionCount()에서 빠졌어도,
        // OS에 걸어 둔 받기나 보내기, 꺼내지 않은 메시지가 Session을 들고 있으면 liveSessions에 포함함
        int LiveSessions() const { return liveSessions; }

    private:
        struct Session;
        struct Operation;
        struct AcceptOperation;
        using SessionPtr = std::shared_ptr<Session>;

        void Work();

        // Post로 시작하는 함수 - OS에 작업을 걸어 두고, 끝나기를 기다리지 않음
        // On으로 시작하는 함수 - 걸어 둔 작업이 끝났을 때 Worker 스레드가 부름
        void PostAccept(AcceptOperation& operation);
        void OnAccept(AcceptOperation& operation, bool succeeded);
        void Register(SOCKET accepted);
        bool PostReceive(const SessionPtr& session);
        void OnReceive(const SessionPtr& session, size_t bytes, bool succeeded);
        bool PostSend(const SessionPtr& session);
        void OnSent(const SessionPtr& session, size_t bytes, bool succeeded);
        void Abort(Session& session, CloseReason reason);
        void Finish(const SessionPtr& session, CloseReason reason);
        void Sweep();
        void CompleteOne();
        SessionPtr Find(SessionId id) const;

        // 이벤트 큐에 넣는 단위 - NetEvent에 통신 쪽만 쓰는 session을 덧붙임
        struct QueuedEvent
        {
            NetEvent event;
            SessionPtr session;  // Frame일 때만 넣음 (Wait()가 꺼낼 때 queuedFrames를 줄이는 데 씀)
        };

        void Push(std::vector<QueuedEvent>& items);

        const Config config;
        HANDLE completionPort = nullptr;
        uint16_t port = 0;
        LPFN_ACCEPTEX acceptEx = nullptr;
        std::vector<std::thread> threads;

        std::mutex acceptMutex;  // listener와 accepts를 지킴
        SOCKET listener = INVALID_SOCKET;
        std::vector<std::unique_ptr<AcceptOperation>> accepts;

        mutable std::mutex sessionsMutex;  // sessions, nextId, stopping을 지킴
        std::unordered_map<SessionId, SessionPtr> sessions;
        SessionId nextId = 1;
        bool stopping = false;

        std::mutex eventsMutex;  // queue와 wakeRequested를 지킴
        std::condition_variable eventsReady;
        std::vector<QueuedEvent> queue;
        bool wakeRequested = false;

        // OS에 걸어 두고 아직 완료 처리를 마치지 않은 작업 수 (0이 돼야 Worker 스레드를 끌 수 있음)
        std::atomic<int> pendingOperations{0};
        std::mutex drainedMutex;
        std::condition_variable drained;

        std::atomic<int> liveSessions{0};
        std::chrono::steady_clock::time_point nextSweep;
    };
}
