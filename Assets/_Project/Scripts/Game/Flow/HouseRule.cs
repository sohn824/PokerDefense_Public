using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * HouseRule
     *
     * 하우스 룰 모드에서 Act 하나(10웨이브) 동안 붙는 규칙
     * 프로토타입이라 규칙 4장을 Act 순서대로 고정해 씀 (고르기·저장은 아직 없음)
     * 유닛·적 에셋은 바꾸지 않고 CombatContext가 값을 읽을 때 배율을 곱함
     * 규칙이 없는 웨이브와 클래식 모드는 null
     *
     * 순서 - Act 1(1~10웨이브)은 규칙 없음, Act 2부터 페어 테이블·산탄 시즌·스웜 나이트·블러드 베트
     * 51웨이브부터도 10웨이브마다 같은 순서를 되풀이함
     * 난이도 급상승 웨이브(StageContext.SurgeWave)부터는 강화판을 씀 (이름 뒤에 +, 좋은 면과 나쁜 면을 함께 키움)
     */
    public sealed class HouseRule
    {
        // 규칙이 붙기 시작하는 웨이브 (Act 2 시작)
        public const int FirstWave = 11;

        // 규칙 하나가 이어지는 웨이브 수 (Act 하나)
        public const int WavesPerRule = 10;

        static readonly string[] Order = { "pair_table", "spread_season", "swarm_night", "blood_bet" };

        public string Id { get; }
        public string Name => Raised ? Loc.T($"house.{Id}.name") + "+" : Loc.T($"house.{Id}.name");
        public string Description => Loc.T(Raised ? $"house.{Id}.desc_raised" : $"house.{Id}.desc");

        // 강화판인지 (난이도 급상승 웨이브부터)
        public bool Raised { get; }

        // 원페어·투페어 족보 유닛의 공격력 배율
        public float PairPower { get; private set; } = 1f;

        // 스트레이트·플러시 계열 족보 유닛의 공격력 배율
        public float StraightFlushPower { get; private set; } = 1f;

        // 한 번에 한 적만 맞히는 유닛(Rapid·Heavy)의 공격력 배율
        public float SingleTargetPower { get; private set; } = 1f;

        // 다중 공격(Multi) 유닛의 동시 타격 수에 더하는 값
        public int MultiTargetsBonus { get; private set; }

        // 산탄(Shotgun) 유닛이 한 번에 쏘는 탄 수에 더하는 값 (한 적에게 맞는 최대 탄 수는 그대로)
        public int PelletBonus { get; private set; }

        // 보스가 아닌 적의 수·체력 배율 (수가 늘면 같은 시간 안에 나오도록 나오는 간격을 줄임)
        public float EnemyCount { get; private set; } = 1f;
        public float EnemyHp { get; private set; } = 1f;

        // 시간 초과 때 깎는 라이프 배율 (보스를 놓쳐 지는 규칙은 그대로)
        public float LifeDamage { get; private set; } = 1f;

        // 규칙의 마지막 웨이브(보스 웨이브)를 클리어하면 더 받는 조커
        public int ActClearJokers { get; private set; }

        // 족보 유닛이 어느 족보에서 나오는지 (조합 전용 유닛은 없음, 표가 없으면 비어 있음)
        readonly Dictionary<UnitDefinition, HandCategory> handOf = new Dictionary<UnitDefinition, HandCategory>();

        HouseRule(string id, bool raised, HandUnitTable table)
        {
            Id = id;
            Raised = raised;

            if (table == null)
            {
                return;
            }

            foreach (HandUnitTable.Entry entry in table.Entries)
            {
                if (entry.unit != null && handOf.ContainsKey(entry.unit) == false)
                {
                    handOf.Add(entry.unit, entry.category);
                }
            }
        }

        // waveNumber 웨이브에 붙는 규칙 (없으면 null)
        // surgeWave - 강화판이 시작되는 웨이브 (StageContext.SurgeWave, 0이면 강화판 없음)
        // 유닛 배율을 쓰려면 table을 넘김 (이름·설명만 보여줄 때는 생략)
        public static HouseRule ForWave(int waveNumber, int surgeWave, HandUnitTable table = null)
        {
            if (waveNumber < FirstWave)
            {
                return null;
            }

            int index = (waveNumber - FirstWave) / WavesPerRule % Order.Length;
            bool raised = surgeWave > 0 && waveNumber >= surgeWave;
            var rule = new HouseRule(Order[index], raised, table);

            switch (rule.Id)
            {
                case "pair_table":
                    rule.PairPower = raised ? 1.8f : 1.5f;
                    rule.StraightFlushPower = raised ? 0.6f : 0.75f;
                    break;
                case "spread_season":
                    rule.MultiTargetsBonus = raised ? 4 : 2;
                    rule.PelletBonus = raised ? 4 : 2;
                    rule.SingleTargetPower = raised ? 0.65f : 0.8f;
                    break;
                case "swarm_night":
                    rule.EnemyCount = raised ? 2.5f : 2f;
                    rule.EnemyHp = raised ? 0.45f : 0.5f;
                    break;
                case "blood_bet":
                    rule.LifeDamage = raised ? 2.5f : 2f;
                    rule.ActClearJokers = raised ? 3 : 2;
                    break;
            }

            return rule;
        }

        // waveNumber가 새 규칙이 시작되는 웨이브인지
        public static bool StartsAt(int waveNumber)
        {
            return waveNumber >= FirstWave && (waveNumber - FirstWave) % WavesPerRule == 0;
        }

        // waveNumber가 규칙의 마지막 웨이브인지
        public static bool EndsAt(int waveNumber)
        {
            return waveNumber >= FirstWave && (waveNumber - FirstWave + 1) % WavesPerRule == 0;
        }

        // 규칙을 적용해 실제로 나오는 적 수 (규칙이 없거나 보스면 웨이브에 적힌 수 그대로)
        public static int CountOf(WaveDefinition.SpawnEntry entry, HouseRule rule)
        {
            return rule == null || entry.enemy.Type == EnemyType.Boss
                ? entry.count
                : Mathf.Max(1, Mathf.RoundToInt(entry.count * rule.EnemyCount));
        }

        // 이 규칙에서 unit의 공격력 배율
        public float PowerOf(UnitDefinition unit)
        {
            float power = 1f;

            if (handOf.TryGetValue(unit, out HandCategory hand))
            {
                if (IsPairFamily(hand))
                {
                    power *= PairPower;
                }
                else if (IsStraightFlushFamily(hand))
                {
                    power *= StraightFlushPower;
                }
            }

            if (unit.Pattern == AttackPattern.Rapid || unit.Pattern == AttackPattern.Heavy)
            {
                power *= SingleTargetPower;
            }

            return power;
        }

        static bool IsPairFamily(HandCategory hand)
        {
            return hand == HandCategory.OnePair || hand == HandCategory.TwoPair;
        }

        static bool IsStraightFlushFamily(HandCategory hand)
        {
            return hand == HandCategory.Straight || hand == HandCategory.Flush || hand == HandCategory.StraightFlush
                || hand == HandCategory.BackStraight || hand == HandCategory.Mountain
                || hand == HandCategory.BackStraightFlush || hand == HandCategory.RoyalStraightFlush;
        }
    }
}
