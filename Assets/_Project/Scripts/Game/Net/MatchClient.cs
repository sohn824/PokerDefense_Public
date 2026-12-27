using System;
using System.Collections.Generic;
using PokerDefense.Poker;

namespace PokerDefense.Game
{
    public enum MatchClientState
    {
        Offline,       // 접속하지 않음 (끊겼으면 Error에 이유가 있음)
        Connecting,    // 접속해서 로그인하는 중
        Idle,          // 로그인함
        Queued,        // 상대를 찾는 중
        Playing,
        Reconnecting,  // 대전 중에 끊겨 다시 접속하는 중
    }

    public enum MatchClientError
    {
        None,
        Disconnected,        // 접속하지 못했거나 끊김
        ServerError,         // 서버가 계정을 저장하지 못함
        UnknownAccount,      // 서버에 없는 계정 (UseNewAccount로 새로 시작할 수 있음)
        LoggedInElsewhere,   // 같은 계정이 다른 곳에서 로그인함
        UnsupportedRuleset,  // 게임을 업데이트해야 함
        AccountFile,         // 계정 파일을 읽거나 쓰지 못함
    }

    /**
     * MatchClient - 대전 서버와 주고받으며 로그인, 매칭, 대전 진행을 맡음
     *
     * 메인 스레드에서만 씀 - Update를 프레임마다 부르면 받은 메시지를 처리하고 이벤트도 그 안에서 부름
     * Unity API를 쓰지 않고 시간도 밖에서 받음 (초 단위, 게임 속도와 관계없이 흐르는 시계)
     *
     * 재접속은 게임 쪽에서 신경 쓰지 않아도 되게 여기서 끝냄
     *   대전 중에 끊기면 1초마다 다시 접속하고, 서버가 받지 못한 것(조작, 확정, 준비, 결과)을 다시 보냄
     *   끊겨 있는 동안 게임이 보낸 것은 보관했다가 이어진 뒤에 보냄
     *   놓친 진행은 평소와 같은 이벤트로 알림 (같은 일을 두 번 알리지 않음)
     */
    public sealed class MatchClient : IDisposable
    {
        const double PingInterval = 5;
        const double SilenceLimit = 15;    // 이만큼 아무것도 오지 않으면 끊긴 것으로 봄 (서버와 같은 값)
        const double LoginLimit = 5;       // 접속부터 로그인까지
        const double RetryInterval = 1;

        // 서버는 끊긴 사람을 30초 기다리지만, 끊긴 것을 최대 15초 늦게 알 수 있음
        const double ReconnectLimit = 45;

        readonly string host;
        readonly int port;
        readonly MatchAccountFile account;

        MatchConnection connection;
        double clock;          // 마지막 Update의 시각
        double openedAt;
        double lastReceived;
        double lastPing;
        double lostAt;         // 대전 중에 끊긴 시각
        double nextRetry;
        bool loggedIn;         // 지금 연결에서 로그인까지 마침
        bool abandoning;       // 기억하지 못하는 지난 대전을 항복하고 결과를 기다리는 중
        uint houseRp;
        MatchTier houseTier;
        byte[] token;

        // 대전 전체
        ulong matchId;
        readonly List<MatchAction> actions = new List<MatchAction>();
        int receivedActions;
        int revealedTurns;     // 공개된 하우스 룰 카드 수 (첫 장은 2웨이브 앞에서 고름)

        // 이번 웨이브 (보낸 것은 재접속 때 다시 보내려고 보관함)
        MatchHand hand;
        MatchWaveResult result;
        bool ready;
        bool handAnswered;      // HandConfirmed를 알렸는지
        bool revealed;          // HandRevealed를 알렸는지
        bool combatStarted;     // CombatStarted를 알렸는지
        MatchOpponentState opponentAtStart;  // 이번 웨이브에 처음 받은 상대 상태 (합계가 늘었는지 비교함)
        bool combatPending;     // 재접속해 보니 전투가 시작돼 있음, 밀린 메시지를 다 받은 뒤에 알림

        // account - 토큰을 보관할 파일
        public MatchClient(string host, int port, MatchAccountFile account)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.port = port;
            this.account = account ?? throw new ArgumentNullException(nameof(account));
        }

        public event Action StateChanged;                       // State가 바뀜
        public event Action WaveStarted;                        // Wave가 새 웨이브로 바뀜
        public event Action<MatchHandConfirmed> HandConfirmed;  // Automatic이면 내가 고른 것과 다를 수 있음
        public event Action<MatchHand> HandRevealed;            // 상대의 손패
        public event Action<MatchAction> OpponentActed;
        public event Action OpponentChanged;                    // OpponentState가 바뀜
        public event Action CombatStarted;
        public event Action HouseOffered;                       // HouseOffer에서 카드를 고를 차례
        public event Action<MatchHouseTurn> HouseRevealed;      // 두 사람이 고른 카드, 바로 뒤에 WaveStarted가 옴
        public event Action<MatchResult> MatchEnded;            // 끊긴 사이에 끝나 결과를 모르면 null

        public MatchClientState State { get; private set; }
        public MatchClientError Error { get; private set; }
        public string Name { get; private set; }
        public uint Rp { get; private set; }         // 클래식 대전의 RP와 계급
        public MatchTier Tier { get; private set; }

        // 규칙별 RP와 계급
        public uint RpOf(MatchMode mode) => mode == MatchMode.HouseRules ? houseRp : Rp;
        public MatchTier TierOf(MatchMode mode) => mode == MatchMode.HouseRules ? houseTier : Tier;

        // 아래는 대전 중에만 의미 있음
        public MatchFound Opponent { get; private set; }
        public MatchOpponentState OpponentState { get; private set; }
        public MatchWaveStart Wave { get; private set; }

        // 고르는 중인 하우스 룰 후보 (공개되면 null), 고르는 동안 Wave는 끝난 웨이브임
        public MatchHouseOffer HouseOffer { get; private set; }
        public double PickEndsAt { get; private set; }
        public bool IsPicked { get; private set; }
        public int PickedSlot { get; private set; }  // 고른 자리 (IsPicked일 때만 의미 있음)

        // 마지막으로 공개된 하우스 룰 카드 (없으면 null)
        public MatchHouseTurn LastHouseTurn { get; private set; }

        // 이번 웨이브의 준비가 시작된 시각 (Update에 넘긴 시계 기준)
        public double WaveStartedAt { get; private set; }
        public double PrepareEndsAt => WaveStartedAt + Wave.PrepareMs / 1000.0;
        public double BankEndsAt => PrepareEndsAt + Wave.BankMs / 1000.0;  // 추가 시간까지 다 쓰는 시각

        // 다시 접속하기를 포기하는 시각 (Reconnecting일 때만 의미 있음)
        public double ReconnectEndsAt => lostAt + ReconnectLimit;

        // 이번 웨이브에 준비 완료를 보냈는지, 서버가 전투를 시작했는지 (둘 다 다음 웨이브까지 true)
        public bool IsReady => ready;
        public bool IsCombatStarted => combatStarted;

        // 이번 웨이브의 상대 손패 (공개되기 전이면 null)
        public MatchHand OpponentHand { get; private set; }

        // 이번 웨이브에 상대가 받은 라이프 피해 (두 사람의 전투가 모두 끝나기 전이면 null)
        public uint? OpponentWaveDamage => opponentAtStart != null && OpponentState.TotalCombatMs > opponentAtStart.TotalCombatMs
            ? OpponentState.TotalDamage - opponentAtStart.TotalDamage : (uint?)null;

        // Connect - 접속하고 로그인함 (이미 접속했으면 아무것도 안 함)
        public void Connect(double now)
        {
            if (State != MatchClientState.Offline)
            {
                return;
            }

            clock = now;
            try
            {
                token = account.Load();
            }
            catch (Exception error) when (MatchAccountFile.IsFileError(error))
            {
                GoOffline(MatchClientError.AccountFile);
                return;
            }

            Error = MatchClientError.None;
            Open();
            SetState(MatchClientState.Connecting);
        }

        // Disconnect - 접속을 끊음, 대전 중이었으면 서버가 30초 뒤에 진 것으로 처리함
        public void Disconnect()
        {
            GoOffline(MatchClientError.None);
        }

        public void Dispose()
        {
            CloseConnection();
        }

        // UseNewAccount - 지금 계정을 버리고, 다음에 접속할 때 새 계정을 만듦
        public void UseNewAccount()
        {
            Disconnect();
            try
            {
                account.SetAside();
            }
            catch (Exception error) when (MatchAccountFile.IsFileError(error))
            {
                GoOffline(MatchClientError.AccountFile);
            }
        }

        // 같은 규칙을 고른 사람끼리만 만남
        public void JoinQueue(MatchMode mode)
        {
            if (State == MatchClientState.Idle)
            {
                connection.Send(MatchProtocol.EncodeQueueJoin(mode));
                SetState(MatchClientState.Queued);
            }
        }

        // 취소되면 Idle로, 그 전에 매칭됐으면 Playing으로 바뀜
        public void LeaveQueue()
        {
            if (State == MatchClientState.Queued)
            {
                connection.Send(MatchProtocol.Encode(MatchMessageType.QueueLeave));
            }
        }

        // 결과는 MatchEnded로 옴
        public void Surrender()
        {
            SendIfPlaying(MatchProtocol.Encode(MatchMessageType.Surrender));
        }

        // ConfirmHand - 손패를 확정함 (서버가 이미 대신 확정했으면 무시함)
        // exchanged - 교체한 자리들, 바꾼 순서대로
        public void ConfirmHand(IReadOnlyList<int> exchanged, int jokerSlot, HandCategory category)
        {
            if (InMatch && hand == null)
            {
                hand = new MatchHand { Wave = Wave.Wave, Exchanged = exchanged, JokerSlot = jokerSlot, Category = category };
                SendIfPlaying(MatchProtocol.EncodeHandConfirm(hand));
            }
        }

        // SendAction - 성공한 보드 조작을 알림 (tick은 전투 전이면 0)
        public void SendAction(int tick, MatchActionType type, int from, int to = 0)
        {
            if (InMatch)
            {
                MatchAction action = new MatchAction
                {
                    Wave = Wave.Wave, Sequence = actions.Count, Tick = tick, Type = type, From = from, To = to,
                };
                actions.Add(action);
                SendIfPlaying(MatchProtocol.EncodeBoardAction(action));
            }
        }

        // SendReady - 배치까지 마쳤다고 알림 (손패를 확정한 뒤에만)
        public void SendReady()
        {
            if (InMatch && hand != null && ready == false)
            {
                ready = true;
                SendIfPlaying(MatchProtocol.EncodeReady(Wave.Wave));
            }
        }

        // SendResult - 이번 웨이브의 전투 결과를 알림
        public void SendResult(int damage, uint combatMs)
        {
            if (InMatch && combatStarted && result == null)
            {
                result = new MatchWaveResult { Wave = Wave.Wave, Damage = damage, CombatMs = combatMs };
                SendIfPlaying(MatchProtocol.EncodeWaveResult(result));
            }
        }

        // PickHouse - 하우스 룰 후보에서 고름 (고를 차례가 아니거나 이미 골랐으면 무시함)
        // slot - 후보 중 몇 번째인지, 고를 수 있는 카드가 없으면 MatchHouseTurn.NoCard
        public void PickHouse(int slot)
        {
            if (InMatch && HouseOffer != null && IsPicked == false)
            {
                IsPicked = true;
                PickedSlot = slot;
                SendIfPlaying(MatchProtocol.EncodeHousePick(HouseOffer.Wave, slot));
            }
        }

        // Update - 받은 메시지를 처리하고, 끊겼으면 다시 접속함
        public void Update(double now)
        {
            clock = now;
            if (connection != null)
            {
                Receive();
            }
            else if (State == MatchClientState.Reconnecting && now >= nextRetry)
            {
                Open();
            }
        }

        bool InMatch => Wave != null
            && (State == MatchClientState.Playing || State == MatchClientState.Reconnecting);

        void Receive()
        {
            MatchConnection current = connection;
            bool closed = current.IsClosed;

            // 처리하는 중에 연결을 바꾸거나 끊을 수 있으므로 매번 확인함
            while (connection == current && current.TryReceive(out byte[] payload))
            {
                lastReceived = clock;
                if (Handle(payload) == false && connection == current)
                {
                    closed = true;
                    break;
                }
            }

            if (connection != current)
            {
                return;
            }

            bool silent = loggedIn ? clock - lastReceived >= SilenceLimit : clock - openedAt >= LoginLimit;
            if (closed || silent)
            {
                OnLost(MatchClientError.Disconnected);
            }
            else if (loggedIn && clock - lastPing >= PingInterval)
            {
                lastPing = clock;
                connection.Send(MatchProtocol.Encode(MatchMessageType.Ping));
            }
        }

        // Handle - 메시지 하나를 처리함, 형식이 잘못됐으면 false (연결을 끊음)
        bool Handle(byte[] payload)
        {
            if (MatchProtocol.TryReadType(payload, out MatchMessageType type) == false)
            {
                return false;
            }

            switch (type)
            {
                case MatchMessageType.LoginResult:
                    if (MatchProtocol.TryDecodeLoginResult(payload, out MatchLoginResult login) == false)
                    {
                        return false;
                    }

                    OnLoginResult(login);
                    return true;

                case MatchMessageType.QueueLeft:
                    if (State == MatchClientState.Queued)
                    {
                        SetState(MatchClientState.Idle);
                    }

                    return true;

                case MatchMessageType.MatchFound:
                    if (MatchProtocol.TryDecodeMatchFound(payload, out MatchFound found) == false)
                    {
                        return false;
                    }

                    ClearMatch();
                    matchId = found.MatchId;
                    Opponent = found;

                    // 대전을 받았다고 알림 (알리기 전에 끊겨 끝난 대전은 서버가 무효로 처리해 RP를 잃지 않음)
                    connection.Send(MatchProtocol.EncodeMatchResume(matchId, 0));
                    SetState(MatchClientState.Playing);
                    return true;

                case MatchMessageType.WaveStart:
                    if (MatchProtocol.TryDecodeWaveStart(payload, out MatchWaveStart start) == false)
                    {
                        return false;
                    }

                    BeginWave(start, 0);
                    return true;

                case MatchMessageType.HandConfirmed:
                    if (MatchProtocol.TryDecodeHandConfirmed(payload, out MatchHandConfirmed confirmed) == false)
                    {
                        return false;
                    }

                    if (IsThisWave(confirmed.Hand.Wave) && handAnswered == false)
                    {
                        handAnswered = true;
                        hand = confirmed.Hand;
                        HandConfirmed?.Invoke(confirmed);
                    }

                    return true;

                case MatchMessageType.HandReveal:
                    if (MatchProtocol.TryDecodeHandReveal(payload, out MatchHand opponentHand) == false)
                    {
                        return false;
                    }

                    if (IsThisWave(opponentHand.Wave) && revealed == false)
                    {
                        revealed = true;
                        OpponentHand = opponentHand;
                        HandRevealed?.Invoke(opponentHand);
                    }

                    return true;

                case MatchMessageType.OpponentAction:
                    // 번호를 건너뛰었으면 놓친 것이 있으므로, 끊고 다시 접속해 받은 데서부터 다시 받음
                    if (MatchProtocol.TryDecodeOpponentAction(payload, out MatchAction action) == false
                        || action.Sequence > receivedActions)
                    {
                        return false;
                    }

                    if (action.Sequence == receivedActions)
                    {
                        receivedActions++;
                        OpponentActed?.Invoke(action);
                    }

                    return true;

                case MatchMessageType.CombatStart:
                    if (MatchProtocol.TryDecodeCombatStart(payload, out int wave) == false)
                    {
                        return false;
                    }

                    if (IsThisWave(wave))
                    {
                        StartCombat();
                    }

                    return true;

                case MatchMessageType.OpponentState:
                    if (MatchProtocol.TryDecodeOpponentState(payload, out MatchOpponentState state) == false)
                    {
                        return false;
                    }

                    OnOpponentState(state);
                    return true;

                case MatchMessageType.MatchState:
                    if (MatchProtocol.TryDecodeMatchState(payload, out MatchState resumed) == false)
                    {
                        return false;
                    }

                    OnResumed(resumed);
                    return true;

                case MatchMessageType.HouseOffer:
                    // 웨이브가 맞지 않으면 놓친 것이 있으므로, 끊고 다시 접속해 지금 상황부터 받음
                    if (MatchProtocol.TryDecodeHouseOffer(payload, out MatchHouseOffer offer) == false
                        || InMatch == false || offer.Wave != revealedTurns + 2)
                    {
                        return false;
                    }

                    OnHouseOffer(offer);
                    return true;

                case MatchMessageType.HouseReveal:
                    if (MatchProtocol.TryDecodeHouseReveal(payload, out MatchHouseReveal reveal) == false
                        || HouseOffer == null || reveal.Wave != HouseOffer.Wave)
                    {
                        return false;
                    }

                    Reveal(new MatchHouseTurn
                    {
                        Card = CardAt(reveal.Slot), OpponentCard = CardAt(reveal.OpponentSlot), Random = HouseOffer.Random,
                    });
                    return true;

                case MatchMessageType.MatchResult:
                    if (MatchProtocol.TryDecodeMatchResult(payload, out MatchResult ended) == false)
                    {
                        return false;
                    }

                    OnMatchResult(ended);
                    return true;

                case MatchMessageType.Pong:
                    return true;

                default:
                    return false;
            }
        }

        void OnLoginResult(MatchLoginResult login)
        {
            if (login.Status != MatchLoginStatus.Ok)
            {
                // 저장 실패는 잠시 뒤 나아질 수 있으므로 대전 중이면 계속 시도함
                if (login.Status == MatchLoginStatus.ServerError)
                {
                    OnLost(MatchClientError.ServerError);
                    return;
                }

                GoOffline(login.Status == MatchLoginStatus.UnknownToken ? MatchClientError.UnknownAccount
                    : login.Status == MatchLoginStatus.LoggedInElsewhere ? MatchClientError.LoggedInElsewhere
                    : MatchClientError.UnsupportedRuleset);
                return;
            }

            if (login.Token != null)
            {
                try
                {
                    account.Save(login.Token);
                    token = login.Token;
                }
                catch (Exception error) when (MatchAccountFile.IsFileError(error))
                {
                    // 저장하지 못한 계정으로 계속하면 게임을 끄는 순간 잃으므로 시작하지 않음
                    GoOffline(MatchClientError.AccountFile);
                    return;
                }
            }

            loggedIn = true;
            lastPing = clock;
            Name = login.Name;
            Rp = login.Rp;
            Tier = login.Tier;
            houseRp = login.HouseRp;
            houseTier = login.HouseTier;

            if (State == MatchClientState.Reconnecting)
            {
                if (login.MatchId == matchId)
                {
                    connection.Send(MatchProtocol.EncodeMatchResume(matchId, receivedActions));
                }
                else
                {
                    EndMatch(null);
                }
            }
            else if (login.MatchId != 0)
            {
                // 게임을 껐다 켜서 보드를 잃은 대전은 이어 할 수 없음, 끝날 때까지 Connecting으로 둠
                abandoning = true;
                connection.Send(MatchProtocol.Encode(MatchMessageType.Surrender));
            }
            else
            {
                SetState(MatchClientState.Idle);
            }
        }

        // OnResumed - 대전에 다시 붙음, 서버가 받지 못한 것을 원래 보낸 순서에 맞춰 다시 보냄
        // 이 뒤로 서버가 HandConfirmed, HandReveal, 놓친 OpponentAction, OpponentState를 차례로 보냄
        void OnResumed(MatchState state)
        {
            if (State != MatchClientState.Reconnecting)
            {
                return;
            }

            // 다시 보내기를 마친 뒤에 이벤트를 부름 (이벤트에서 보낸 새 조작이 밀린 조작보다 먼저 나가면 안 됨)
            State = MatchClientState.Playing;

            // 조작이 확정보다 먼저여야 함 (유닛을 퇴장시켜 받은 조커를 손패에 썼을 수 있음)
            for (int i = state.NextSequence; i < actions.Count; i++)
            {
                SendIfPlaying(MatchProtocol.EncodeBoardAction(actions[i]));
            }

            // 끊긴 사이에 다음 웨이브로 넘어갔으면, 앞 웨이브의 확정부터 결과까지는 서버가 이미 다 받은 것
            bool sameWave = IsThisWave(state.Wave.Wave);
            if (sameWave && state.Confirmed == false && hand != null)
            {
                SendIfPlaying(MatchProtocol.EncodeHandConfirm(hand));
            }

            if (sameWave && state.Ready == false && ready)
            {
                SendIfPlaying(MatchProtocol.EncodeReady(state.Wave.Wave));
            }

            if (sameWave && state.Phase == MatchPhase.Fighting && state.HasResult == false && result != null)
            {
                SendIfPlaying(MatchProtocol.EncodeWaveResult(result));
            }

            if (state.Phase == MatchPhase.Picking && state.Picked == false && IsPicked && state.Turns.Length == revealedTurns)
            {
                SendIfPlaying(MatchProtocol.EncodeHousePick(HouseOffer.Wave, PickedSlot));
            }

            StateChanged?.Invoke();
            if (State != MatchClientState.Playing)
            {
                return;
            }

            // 끊긴 사이에 공개된 카드
            for (int i = revealedTurns; i < state.Turns.Length; i++)
            {
                Reveal(state.Turns[i]);
            }

            // 준비가 이미 끝났으면 언제 시작했는지는 알 수 없지만, 그때는 남은 준비 시간을 쓸 일이 없음
            if (sameWave == false)
            {
                BeginWave(state.Wave, state.PhaseMs);
            }

            combatPending = state.Phase == MatchPhase.Fighting;
        }

        void OnOpponentState(MatchOpponentState state)
        {
            OpponentState = state;
            opponentAtStart ??= state;
            OpponentChanged?.Invoke();

            // 재접속할 때 서버가 마지막으로 보내는 메시지라, 밀린 것을 다 받았음
            if (combatPending)
            {
                combatPending = false;
                StartCombat();
            }
        }

        // 재접속하면 같은 후보가 남은 시간만 바뀌어 다시 옴
        void OnHouseOffer(MatchHouseOffer offer)
        {
            bool again = HouseOffer != null;
            HouseOffer = offer;
            PickEndsAt = clock + offer.PickMs / 1000.0;
            if (again == false)
            {
                HouseOffered?.Invoke();
            }
        }

        int CardAt(int slot) => slot == MatchHouseTurn.NoCard ? MatchHouseTurn.NoCard : HouseOffer.Cards[slot];

        void Reveal(MatchHouseTurn turn)
        {
            revealedTurns++;
            LastHouseTurn = turn;
            HouseOffer = null;
            IsPicked = false;
            HouseRevealed?.Invoke(turn);
        }

        void OnMatchResult(MatchResult ended)
        {
            if (abandoning)
            {
                // 어느 규칙의 대전이었는지 모르므로, 다시 로그인해 바뀐 RP와 계급을 받음
                CloseConnection();
                Open();
            }
            else if (matchId == ended.MatchId)
            {
                if (Opponent.Mode == MatchMode.HouseRules)
                {
                    houseRp = ended.RpAfter;
                    houseTier = ended.TierAfter;
                }
                else
                {
                    Rp = ended.RpAfter;
                    Tier = ended.TierAfter;
                }

                EndMatch(ended);
            }
        }

        bool IsThisWave(int wave) => Wave != null && Wave.Wave == wave;

        void BeginWave(MatchWaveStart start, uint elapsedMs)
        {
            Wave = start;
            WaveStartedAt = clock - elapsedMs / 1000.0;
            hand = null;
            result = null;
            ready = false;
            handAnswered = false;
            revealed = false;
            OpponentHand = null;
            opponentAtStart = null;
            combatStarted = false;
            combatPending = false;
            WaveStarted?.Invoke();
        }

        void StartCombat()
        {
            if (combatStarted == false)
            {
                combatStarted = true;
                CombatStarted?.Invoke();
            }
        }

        // 끊겨 있으면 보내지 않음, 보관해 둔 것을 OnResumed가 다시 보냄
        void SendIfPlaying(byte[] payload)
        {
            if (State == MatchClientState.Playing)
            {
                connection.Send(payload);
            }
        }

        void Open()
        {
            connection = new MatchConnection(host, port);
            openedAt = clock;
            lastReceived = clock;
            loggedIn = false;
            abandoning = false;
            connection.Send(MatchProtocol.EncodeLogin(RunResult.CurrentRuleset, token));
        }

        // OnLost - 연결이 끊김, 대전 중이면 다시 접속하고 아니면 끝냄
        void OnLost(MatchClientError error)
        {
            if (State == MatchClientState.Playing)
            {
                lostAt = clock;
            }

            bool inMatch = State == MatchClientState.Playing || State == MatchClientState.Reconnecting;
            if (inMatch == false || clock - lostAt >= ReconnectLimit)
            {
                GoOffline(error);
                return;
            }

            // 막 끊겼으면 바로, 다시 접속하다 실패했으면 1초 뒤에 시도함
            CloseConnection();
            nextRetry = State == MatchClientState.Playing ? clock : clock + RetryInterval;
            SetState(MatchClientState.Reconnecting);
        }

        void GoOffline(MatchClientError error)
        {
            CloseConnection();
            Error = error;
            bool inMatch = State == MatchClientState.Playing || State == MatchClientState.Reconnecting;
            ClearMatch();
            SetState(MatchClientState.Offline);

            // 스스로 끊었으면 이미 아는 일이라 알리지 않음
            if (inMatch && error != MatchClientError.None)
            {
                MatchEnded?.Invoke(null);
            }
        }

        void EndMatch(MatchResult ended)
        {
            ClearMatch();
            SetState(MatchClientState.Idle);
            MatchEnded?.Invoke(ended);
        }

        void ClearMatch()
        {
            matchId = 0;
            actions.Clear();
            receivedActions = 0;
            revealedTurns = 0;
            HouseOffer = null;
            IsPicked = false;
            LastHouseTurn = null;
            Opponent = null;
            OpponentState = null;
            OpponentHand = null;
            opponentAtStart = null;
            Wave = null;
        }

        void CloseConnection()
        {
            connection?.Dispose();
            connection = null;
            loggedIn = false;
        }

        void SetState(MatchClientState state)
        {
            if (State != state)
            {
                State = state;
                StateChanged?.Invoke();
            }
        }
    }
}
