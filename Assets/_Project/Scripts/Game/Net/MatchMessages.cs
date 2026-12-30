using System.Collections.Generic;
using PokerDefense.Poker;

namespace PokerDefense.Game
{
    // 대전 메시지 종류 - 값은 C++ 서버의 MatchProtocol.h와 같아야 함
    // (C->S = 클라이언트가 보냄, S->C = 서버가 보냄)
    public enum MatchMessageType : byte
    {
        Login = 1,            // 접속하고 처음 보냄, 토큰이 없으면 새 게스트 계정을 만듦 (C->S)
        LoginResult = 2,      // 로그인 결과와 내 계정 정보 (S->C)
        QueueJoin = 3,        // 매칭 시작 (값은 MatchMode 1바이트) (C->S)
        QueueLeave = 4,       // 매칭 취소, 답은 QueueLeft나 MatchFound 중 하나 (먼저 매칭됐으면 취소되지 않음) (C->S)
        QueueLeft = 5,        // 매칭이 취소됨 (S->C)
        MatchFound = 6,       // 매칭됨, 대전 번호와 상대 정보 (S->C)
        Surrender = 7,        // 항복, 게임을 껐다 켜서 이어 할 수 없는 대전을 포기할 때도 보냄 (C->S)
        MatchResult = 8,      // 대전 결과와 RP 변화 (S->C)
        Ping = 9,             // 로그인한 뒤 5초마다 보냄, 15초 동안 아무것도 안 오면 서버가 끊음 (C->S)
        Pong = 10,            // Ping의 답 (S->C)
        WaveStart = 11,       // 웨이브 시작, 이번에 쓸 카드와 준비 시간 (S->C)
        HandConfirm = 12,     // 손패 확정 (MatchHand) (C->S)
        HandConfirmed = 13,   // 서버가 받아들인 내 손패 (시간이 지나 서버가 대신 확정했을 때도 옴) (S->C)
        HandReveal = 14,      // 상대의 손패, 둘 다 확정한 뒤에만 옴 (MatchHand) (S->C)
        BoardAction = 15,     // 보드 조작 하나, 웨이브 내내 보냄 (C->S)
        OpponentAction = 16,  // 상대의 BoardAction, 이번 웨이브 것은 HandReveal 뒤에만 옴 (S->C)
        Ready = 17,           // 배치까지 마침 (값은 웨이브 번호 1바이트) (C->S)
        CombatStart = 18,     // 둘 다 Ready라 전투 시작 (값은 웨이브 번호 1바이트) (S->C)
        WaveResult = 19,      // 내 전투 결과 (C->S)
        OpponentState = 20,   // 상대의 라이프와 진행 상태 (S->C)
        MatchResume = 21,     // 대전에 들어감 (매칭 직후와 재접속했을 때) (C->S)
        MatchState = 22,      // 재접속한 사람에게 알리는 지금 상황 (S->C)
        HouseOffer = 23,      // 고를 수 있는 하우스 룰 카드 후보 (S->C)
        HousePick = 24,       // 고른 하우스 룰 카드 (C->S)
        HouseReveal = 25,     // 두 사람이 고른 카드, 둘 다 고른 뒤에만 옴 (S->C)
    }

    // 대전 규칙, 규칙이 다르면 만나지 않고 RP도 따로 셈
    public enum MatchMode : byte
    {
        Classic = 0,
        HouseRules = 1,
    }

    // Ok가 아니면 서버가 LoginResult를 보낸 뒤 연결을 끊음
    public enum MatchLoginStatus : byte
    {
        Ok = 0,
        UnknownToken = 1,       // 서버에 없는 계정
        ServerError = 2,        // 저장 실패, 잠시 뒤 다시 접속하면 됨
        LoggedInElsewhere = 3,  // 같은 계정이 다른 연결로 로그인함 (로그인한 뒤에도 옴)
        UnsupportedRuleset = 4, // 서버와 규칙 버전이 다름, 게임을 업데이트해야 함
    }

    // RP로 정하는 계급, 구간은 서버가 정하므로 게임은 모름
    public enum MatchTier : byte
    {
        BronzeIII = 0,
        BronzeII = 1,
        BronzeI = 2,
        SilverIII = 3,
        SilverII = 4,
        SilverI = 5,
        GoldIII = 6,
        GoldII = 7,
        GoldI = 8,
        PlatinumIII = 9,
        PlatinumII = 10,
        PlatinumI = 11,
        DiamondIII = 12,
        DiamondII = 13,
        DiamondI = 14,
        Royal = 15,
    }

    public sealed class MatchLoginResult
    {
        public MatchLoginStatus Status;
        public string Name;
        public uint Rp;         // 클래식 대전의 RP와 계급
        public MatchTier Tier;
        public uint HouseRp;    // 하우스 룰 대전의 RP와 계급
        public MatchTier HouseTier;
        public ulong MatchId;  // 이어서 할 대전, 없으면 0
        public byte[] Token;   // 계정을 새로 만들었을 때만 있음, 아니면 null
    }

    public sealed class MatchFound
    {
        public ulong MatchId;
        public MatchMode Mode;
        public string OpponentName;
        public uint OpponentRp;
        public MatchTier OpponentTier;
    }

    public sealed class MatchWaveStart
    {
        public int Wave;       // 1부터
        public uint PrepareMs; // 준비 시간
        public uint BankMs;    // 준비 시간을 넘기면 깎이는, 내게 남은 추가 시간
        public Card[] Deal;    // 10장 - 앞 5장이 손패, 뒤 5장이 교체하면 차례로 나올 카드
    }

    // 손패를 받은 뒤 확정할 때까지 한 일과 그 결과
    public sealed class MatchHand
    {
        public const int NoJoker = -1;

        public int Wave;
        public IReadOnlyList<int> Exchanged;  // 교체한 자리들, 바꾼 순서대로 (순서에 따라 받는 카드가 달라짐)
        public int JokerSlot = NoJoker;       // 조커를 넣은 자리
        public HandCategory Category;
    }

    public sealed class MatchHandConfirmed
    {
        public bool Automatic;  // 시간이 지나 서버가 처음 손패로 대신 확정함
        public MatchHand Hand;
    }

    public enum MatchActionType : byte
    {
        Place = 0,    // 대기 유닛을 From에 놓거나 합침
        Replace = 1,  // From의 유닛을 퇴장시키고 대기 유닛을 놓음
        Discard = 2,  // 대기 유닛을 버림
        Move = 3,     // From -> 빈 칸 To
        Swap = 4,     // From <-> To
        Merge = 5,    // From을 To에 합침
        Combine = 6,  // From과 To를 조합해 To에 놓음
        Retire = 7,   // From을 퇴장시킴
    }

    // 보드 조작 하나
    public sealed class MatchAction
    {
        public int Wave;
        public int Sequence;  // 대전 전체에서 0부터 1씩 늘어남
        public int Tick;      // 전투 시작 뒤 몇 번째 계산 단계인지 (1초에 60번, 전투 전이면 0)
        public MatchActionType Type;
        public int From;
        public int To;        // 칸을 하나만 쓰는 조작은 0
    }

    public sealed class MatchWaveResult
    {
        public int Wave;
        public int Damage;    // 라이프 피해, 막아 냈으면 0 (남은 라이프보다 커도 그대로 보냄)
        public uint CombatMs; // 게임 시간으로 잰 전투 시간
    }

    public sealed class MatchOpponentState
    {
        public int Life;
        public bool Confirmed;
        public bool Ready;
        public bool Connected;
        public bool Picked;         // 고르는 중인 하우스 룰 카드를 골랐는지
        public uint TotalDamage;    // 끝난 웨이브의 라이프 피해 합계
        public uint TotalCombatMs;  // 끝난 웨이브의 전투 시간 합계
    }

    public enum MatchOutcome : byte
    {
        Lose = 0,
        Win = 1,
        Draw = 2,
        Void = 3,  // 무효, 승패가 없음
    }

    public enum MatchEndReason : byte
    {
        Life = 0,         // 라이프가 0이 됨
        Damage = 1,       // 라이프 피해 합계로 가림
        CombatTime = 2,   // 피해까지 같아 전투 시간 합계로 가림 (이것도 같으면 무승부)
        Surrender = 3,
        Disconnected = 4,
        InvalidPlay = 5,  // 규칙에 어긋난 행동을 보냄
        ServerError = 6,  // 서버가 결과를 저장하지 못함
        LifeLeft = 7,     // 끝까지 버티고 남은 라이프로 가림 (하우스 룰만)
    }

    public sealed class MatchResult
    {
        public ulong MatchId;
        public MatchOutcome Outcome;
        public MatchEndReason Reason;

        // 내 RP와 계급, 무효면 전과 후가 같음
        public uint RpBefore;
        public uint RpAfter;
        public MatchTier TierBefore;
        public MatchTier TierAfter;
    }

    public enum MatchPhase : byte
    {
        Preparing = 0,
        Fighting = 1,
        Settling = 2,
        Picking = 3,    // 다음 웨이브의 하우스 룰 카드를 고르는 중
    }

    public sealed class MatchHouseOffer
    {
        public int Wave;      // 이 웨이브의 손패를 받기 전에 고름
        public uint PickMs;   // 고를 수 있는 남은 시간
        public int[] Cards;   // 후보 3장, HouseCard.All에서의 순서
        public uint Random;   // 카드 효과가 쓰는 무작위 값
    }

    // 두 사람이 고른 자리(후보 중 몇 번째), 받지 않았으면 MatchHouseTurn.NoCard
    public sealed class MatchHouseReveal
    {
        public int Wave;
        public int Slot;
        public int OpponentSlot;
    }

    // 한 웨이브에 두 사람이 고른 하우스 룰 카드
    public sealed class MatchHouseTurn
    {
        public const int NoCard = 0xFF;

        public int Card;          // HouseCard.All에서의 순서, 받지 않았으면 NoCard
        public int OpponentCard;
        public uint Random;       // 카드 효과가 쓰는 무작위 값 (딜러스 초이스가 올릴 유닛)
    }

    // 다시 접속했을 때 지금 상황, 아래에서 false인 것은 서버가 받지 못한 것이므로 다시 보내야 함
    public sealed class MatchState
    {
        public ulong MatchId;
        public MatchPhase Phase;
        public uint PhaseMs;      // 이 단계가 시작된 뒤 지난 시간
        public int Life;
        public int NextSequence;  // 서버가 다음에 받을 BoardAction의 순서 번호
        public bool Confirmed;
        public bool Ready;
        public bool HasResult;
        public MatchWaveStart Wave;     // Picking이면 끝난 웨이브의 것
        public bool Picked;             // Picking일 때 내가 고른 카드를 서버가 받았는지
        public MatchHouseTurn[] Turns;  // 지금까지 공개한 카드, 2웨이브부터 순서대로
    }
}
