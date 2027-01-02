using System;
using System.Collections.Generic;

namespace PokerDefense.Game
{
    /**
     * RunSaveData
     *
     * 이어하기용으로 진행 중인 Run을 파일에 저장할 때 쓰는 값 묶음 (JsonUtility로 읽고 씀)
     * JsonUtility가 읽고 쓸 수 있도록 public 필드만 두고, null 대신 빈 문자열·-1·0으로 "없음"을 나타냄
     *
     * 라운드는 손패·덱을 저장하지 않고 시드와 행동 기록만 저장함 (RoundContext.Replay로 재현)
     * 유닛은 UnitDefinition.Id와 랭크로 저장함
     * 저장 형식을 바꾸면 FormatVersion을 올림 (옛 저장은 변환하지 않고 버림)
     */
    [Serializable]
    public sealed class RunSaveData
    {
        public const int FormatVersion = 3;

        public int version = FormatVersion;
        public string ruleset = RunResult.CurrentRuleset;

        // 스테이지 진행
        public int life;
        public int jokers;
        // 이 값이 없던 저장은 0으로 읽힘 (형식 버전은 그대로 둠)
        public int retirePoints;
        public int waveIndex;
        // 연속으로 클리어한 웨이브 수와 리엔트리를 썼는지 (이 값이 없던 저장은 0과 false로 읽힘)
        public int clearStreak;
        public bool hasReEntered;
        // 하우스 룰 조건이 보는 기록 (이 값이 없던 저장은 0과 false로 읽힘)
        // lastHand는 족보 번호에 1을 더한 값 (0이면 없음)
        public bool hasRetired;
        public int lastHand;
        public int handStreak;
        public float potPower;
        public float antePower;

        // Run 진행
        public int roundNumber;
        public float elapsedSeconds;
        public bool usedDevSkip;
        // 하우스 룰 판인지 (이 값이 없던 저장은 false로 읽혀 클래식으로 이어짐)
        public bool houseRules;
        // 하우스 룰 후보를 정하는 시드 (0이면 카드를 고르기 전 방식의 저장이라 이어하지 않음)와 고른 카드의 id
        // 등급마다 값이 달랐던 예전 저장은 이 목록이 비어 카드 수가 맞지 않으므로 이어하지 않음
        public int houseSeed;
        public List<string> houseCards = new List<string>();
        // 카드 선택 창을 띄운 채 저장했는지 (이어하면 같은 후보로 다시 띄움)
        public bool waitingForHousePick;
        public bool inCombat;
        // 라운드 결과 화면을 띄운 채 저장했는지 (전투 결과는 이미 반영됨, 이어하면 다음 손패부터 시작)
        public bool waitingForBreak;

        // 라운드
        public int roundSeed;
        public List<RoundActionData> roundActions = new List<RoundActionData>();

        // 보드 - 칸 번호 순서, 빈 칸은 빈 문자열과 랭크 0
        // 랭크 없는 유닛(조합 전용·특수)도 랭크 0으로 저장함
        public string[] boardUnitIds = NewIds();
        public int[] boardStars = new int[GridBoard.SlotCount];

        // 배치 대기 유닛 - 없으면 빈 문자열과 랭크 0
        public string pendingUnitId = string.Empty;
        public int pendingStar;
        // 배치 대기 유닛 뒤에 이어서 나올 같은 유닛 수
        public int pendingCopies;
        // 이번 손패로 소환한 유닛이 있는 칸 (n번 비트 = n번 칸)
        public int summonedSlots;

        // 결과 기록 - 최고 족보가 없으면 -1, 최고 유닛이 없으면 빈 문자열과 랭크 0
        public int summons;
        public string goalResultId;
        // 같은 결과로 가는 레시피가 여럿일 때 목표 레시피의 첫 재료 (이전 저장에는 없어 빈 값이면 첫 레시피)
        public string goalFirstId;
        public int firstMythicWave;
        public RunStats.DamageTotal[] damageTotals;
        // 이 값이 없던 저장은 0으로 읽힘 (형식 버전은 그대로 둠)
        public int combinations;
        public int bestHand = -1;
        public string bestUnitId = string.Empty;
        public int bestUnitStar;

        static string[] NewIds()
        {
            string[] ids = new string[GridBoard.SlotCount];

            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = string.Empty;
            }

            return ids;
        }
    }

    /**
     * RoundActionData
     *
     * RoundAction 하나를 저장용으로 옮긴 값
     * type은 RoundActionType의 정수 값이므로 RoundActionType 순서를 바꾸면 옛 저장을 잘못 읽음
     */
    [Serializable]
    public sealed class RoundActionData
    {
        public int type;
        public int[] indices = Array.Empty<int>();

        public static RoundActionData From(RoundAction action)
        {
            int[] copy = new int[action.Indices.Count];

            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = action.Indices[i];
            }

            return new RoundActionData { type = (int)action.Type, indices = copy };
        }

        // 저장한 값을 RoundAction으로 되돌림
        // 알 수 없는 종류면 예외 (자리 번호가 맞는지는 RoundContext.Replay가 확인함)
        public RoundAction ToAction()
        {
            switch ((RoundActionType)type)
            {
                case RoundActionType.Draw:
                case RoundActionType.FinishExchange:
                case RoundActionType.Evaluate:
                    return RoundAction.Of((RoundActionType)type);
                case RoundActionType.Exchange:
                    return RoundAction.Exchange(indices ?? Array.Empty<int>());
                case RoundActionType.PlaceJoker:
                    if (indices == null || indices.Length != 1)
                    {
                        throw new InvalidOperationException("조커 행동에는 자리가 하나 있어야 함");
                    }
                    return RoundAction.Joker(indices[0]);
                default:
                    throw new InvalidOperationException($"알 수 없는 행동 종류: {type}");
            }
        }
    }
}
