using System;
using System.Collections.Generic;

namespace PokerDefense.Game
{
    /**
     * HouseRun
     *
     * 하우스 룰 판 하나의 카드 상태 (후보를 정하는 시드와 고른 카드 목록)
     * 정해진 웨이브를 앞두고 후보 3장 중 하나를 고르고, 고른 효과는 판이 끝날 때까지 이어짐
     * StageController가 소유하고 RunSaver가 시드와 고른 카드만 저장함
     */
    public sealed class HouseRun
    {
        // 카드를 고르는 웨이브 (그 웨이브의 손패를 받기 전에 고름)
        static readonly int[] PickWaves = { 6, 11, 16, 21, 26, 31, 36, 41, 46, 51, 61, 71, 81, 91 };

        readonly HandUnitTable table;
        readonly List<HousePick> picks;

        // picks - 이어하기로 되돌릴 때 이미 고른 카드 (새 판이면 생략)
        // 시드가 0이거나 모르는 카드·등급이 있으면 예외
        public HouseRun(int seed, HandUnitTable table, IReadOnlyList<HousePick> picks = null)
        {
            if (seed == 0)
            {
                throw new ArgumentException("하우스 룰 시드는 0이 아니어야 함", nameof(seed));
            }

            Seed = seed;
            this.table = table;
            this.picks = picks == null ? new List<HousePick>() : new List<HousePick>(picks);

            foreach (HousePick pick in this.picks)
            {
                HouseCard.Of(pick.id);
                if (Enum.IsDefined(typeof(HouseGrade), pick.grade) == false)
                {
                    throw new ArgumentException($"알 수 없는 등급: {pick.grade}", nameof(picks));
                }
            }

            Rebuild();
        }

        public int Seed { get; }

        // 고른 순서대로의 카드
        public IReadOnlyList<HousePick> Picks => picks;

        // 고른 카드의 합산 값 (아직 고른 카드가 없으면 null)
        public HouseRule Rule { get; private set; }

        // waveNumber 웨이브를 시작할 때까지 골라야 하는 카드 수
        public static int PicksDue(int waveNumber)
        {
            int due = 0;
            while (due < PickWaves.Length && PickWaves[due] <= waveNumber)
            {
                due++;
            }
            return due;
        }

        // waveNumber 웨이브를 시작하기 전에 카드를 골라야 하는지
        public bool NeedsPick(int waveNumber) => picks.Count < PicksDue(waveNumber);

        // 다음에 고를 후보 3장 (NeedsPick일 때만 부름)
        public HousePick[] Offer() => HouseCard.Offer(Seed, picks.Count, PickWaves[picks.Count]);

        // 후보 중 index번째를 고름 (고른 카드를 반환)
        public HousePick Pick(int index)
        {
            HousePick pick = Offer()[index];
            picks.Add(pick);
            Rebuild();
            return pick;
        }

        void Rebuild()
        {
            Rule = picks.Count == 0 ? null : new HouseRule(picks, table);
        }
    }
}
