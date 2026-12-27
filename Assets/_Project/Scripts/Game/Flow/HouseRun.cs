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
        readonly List<HouseCard> picks;

        // picks - 이어하기로 되돌릴 때 이미 고른 카드 (새 판이면 생략)
        // 시드가 0이면 예외
        public HouseRun(int seed, HandUnitTable table, IEnumerable<HouseCard> picks = null)
        {
            if (seed == 0)
            {
                throw new ArgumentException("하우스 룰 시드는 0이 아니어야 함", nameof(seed));
            }

            Seed = seed;
            this.table = table;
            this.picks = picks == null ? new List<HouseCard>() : new List<HouseCard>(picks);

            Rebuild();
        }

        public int Seed { get; }

        // 고른 순서대로의 카드
        public IReadOnlyList<HouseCard> Picks => picks;

        // 고른 카드의 합산 값 (아직 고른 카드가 없으면 null)
        public HouseRule Rule { get; private set; }

        // waveNumber 웨이브를 시작할 때까지 골라야 하는 카드 수
        public static int PicksDue(int waveNumber) => Math.Max(0, waveNumber - FirstPickWave + 1);

        // waveNumber 웨이브를 시작하기 전에 카드를 골라야 하는지
        public bool NeedsPick(int waveNumber) => picks.Count < PicksDue(waveNumber);

        // 다음에 고를 후보 3장 (NeedsPick일 때만 부름)
        // life, maxLife, canPromote - 지금 라이프, 최대 라이프, 랭크를 올릴 유닛이 있는지 (게임에서는 StageController.HouseOffer가 넣어 부름)
        public HouseCard[] Offer(int life = 1, int maxLife = int.MaxValue, bool canPromote = true)
            => HouseCard.Offer(Seed, picks.Count, FirstPickWave + picks.Count, Rule, life, maxLife, canPromote);

        // 후보 중 index번째를 고름 (고른 카드를 반환, 나머지 인자는 후보를 보여줄 때와 같아야 함)
        public HouseCard Pick(int index, int life = 1, int maxLife = int.MaxValue, bool canPromote = true)
        {
            HouseCard pick = Offer(life, maxLife, canPromote)[index];
            Add(pick);
            return pick;
        }

        // 고른 카드 목록에 더함 (대전은 후보를 서버가 정하므로 StageController가 바로 부름)
        public void Add(HouseCard card)
        {
            picks.Add(card);
            Rebuild();
        }

        void Rebuild()
        {
            Rule = picks.Count == 0 ? null : new HouseRule(picks, table);
        }
    }
}
