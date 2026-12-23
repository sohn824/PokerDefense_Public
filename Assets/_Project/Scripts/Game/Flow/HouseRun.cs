using System;
using System.Collections.Generic;

namespace PokerDefense.Game
{
    /**
     * HouseRun
     *
     * 하우스 룰 판 하나의 카드 상태 (후보를 정하는 시드와 고른 카드 목록)
     * 첫 웨이브 뒤로 웨이브가 끝날 때마다 후보 3장 중 하나를 고르고, 고른 효과는 판이 끝날 때까지 이어짐
     * StageController가 소유하고 RunSaver가 시드와 고른 카드만 저장함
     */
    public sealed class HouseRun
    {
        // 처음 카드를 고르는 웨이브 (그 웨이브의 손패를 받기 전에 고르고, 그 뒤로 웨이브마다 한 장씩 고름)
        const int FirstPickWave = 2;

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
        public static int PicksDue(int waveNumber) => Math.Max(0, waveNumber - FirstPickWave + 1);

        // waveNumber 웨이브를 시작하기 전에 카드를 골라야 하는지
        public bool NeedsPick(int waveNumber) => picks.Count < PicksDue(waveNumber);

        // 다음에 고를 후보 3장 (NeedsPick일 때만 부름)
        // lifeFull - 라이프가 가득 찼는지 (게임에서는 StageController.HouseOffer가 넣어 부름)
        public HousePick[] Offer(bool lifeFull = false) => HouseCard.Offer(Seed, picks.Count, FirstPickWave + picks.Count, Rule, lifeFull);

        // 후보 중 index번째를 고름 (고른 카드를 반환, lifeFull은 후보를 보여줄 때와 같아야 함)
        public HousePick Pick(int index, bool lifeFull = false)
        {
            HousePick pick = Offer(lifeFull)[index];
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
