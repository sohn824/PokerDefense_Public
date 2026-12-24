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
     * NetEvent - 통신 쪽이 로직 스레드에 넘기는 일 하나
     *
     * 한 연결의 순서는 항상 Connected 1번 -> Frame 여러 번 -> Closed 1번
     */
    struct NetEvent
    {
        enum class Type
        {
            Connected,
            Frame,
            Closed,
        };

        Type type = Type::Connected;
        SessionId session = 0;
        std::vector<uint8_t> payload;            // Frame일 때 메시지 본문 (앞의 길이 4바이트 제외)
        CloseReason reason = CloseReason::None;  // Closed일 때 끊긴 이유
    };

    /**
     * IocpServer - IOCP로 여러 연결을 유지하는 TCP 서버
     *
     * IOCP는 받기와 보내기를 OS에 맡겨 두고, 끝난 것만 큐에서 꺼내 처리하는 방식
     * select처럼 매번 모든 소켓을 훑지 않으므로, 조용한 연결이 많아도 비용이 거의 늘지 않음
     *
     * 스레드 역할
     *   Worker 스레드(workers개) - 끝난 받기와 보내기를 처리하고, 다 모인 메시지를 이벤트 큐에 넣음
     *   로직 스레드(부르는 쪽 1개) - Wait로 이벤트를 꺼내 처리하고, Send와 Close를 부름
     * 게임 상태는 로직 스레드만 만지므로 게임 쪽에는 락이 필요 없음
     *
     * 연결의 수명
     *   받기는 연결마다 항상 1개만 걸어 둠 -> 메시지 순서가 지켜지고, 연결을 정리하는 곳도 한 곳이 됨
     *   어디서 끊든 소켓만 닫음 -> 걸어 둔 받기가 실패로 끝나면 Finish가 목록에서 빼고 Closed를 넘김
     *   걸어 둔 작업마다 Session의 shared_ptr을 하나씩 들고 있어, 작업이 끝나기 전에 메모리가 해제되지 않음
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
            std::chrono::milliseconds idleTimeout{15000};  // 이 시간 동안 아무것도 안 오면 끊음
            std::chrono::milliseconds closeTimeout{3000};  // Close 뒤 상대가 닫기를 기다리는 시간
        };

        explicit IocpServer(Config config);
        ~IocpServer();

        IocpServer(const IocpServer&) = delete;
        IocpServer& operator=(const IocpServer&) = delete;

        // port가 0이면 OS가 빈 포트를 고름 (실제 포트는 Port())
        // 한 객체로 한 번만 시작할 수 있음
        bool Start(uint16_t port);

        // 모든 연결을 끊고, 걸어 둔 작업이 전부 끝난 뒤 Worker 스레드를 종료함 (로직 스레드에서 부름)
        void Stop();

        // 이벤트가 생길 때까지 최대 timeoutMs 기다렸다가 쌓인 것을 모두 꺼냄 (없으면 false)
        // 오래 조용한 연결을 끊는 일도 여기서 하므로 로직 스레드가 계속 불러야 함
        bool Wait(std::vector<NetEvent>& events, int timeoutMs);

        // 기다리는 Wait를 바로 돌아오게 함, 다른 스레드(저장 스레드 등)가 로직 스레드에 할 일이 생겼다고 알릴 때 부름
        void Wake();

        // frame - 길이 4바이트까지 붙은 메시지 (이미 끊긴 연결이면 아무 일도 하지 않음)
        void Send(SessionId id, const std::vector<uint8_t>& frame);

        // 이미 Send한 데이터를 다 보낸 뒤 끊음 (부른 뒤에 오는 메시지는 버림)
        void Close(SessionId id);

        uint16_t Port() const { return port; }
        size_t ConnectionCount() const;

        // 메모리에 남은 Session 수 (목록에서 빠졌어도 걸어 둔 작업이 있으면 포함, 누수 확인용)
        int LiveSessions() const { return liveSessions; }

    private:
        struct Session;
        struct Operation;
        struct AcceptOperation;
        using SessionPtr = std::shared_ptr<Session>;

        void Work();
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

        struct QueuedEvent
        {
            NetEvent event;
            SessionPtr session;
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

        std::mutex eventsMutex;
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
