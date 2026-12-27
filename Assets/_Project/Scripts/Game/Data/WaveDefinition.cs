using System;
using System.Collections.Generic;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * WaveDefinition
     *
     * 웨이브 하나의 스폰 구성·제한시간·보상을 담는 ScriptableObject (Data/Waves에 50개)
     * 엔트리마다 "어떤 적을, 언제부터, 몇 마리를, 몇 초 간격으로" 내보낼지 적음
     */
    [CreateAssetMenu(menuName = "PokerDefense/Wave Definition", fileName = "Wave_")]
    public sealed class WaveDefinition : ScriptableObject
    {
        // enemy를 startDelay초부터 interval초 간격으로 count마리 내보내는 엔트리
        // packSize가 2 이상이면 packSize마리씩 붙어 나오고 무리 사이가 interval초
        // enemy가 비어 있으면 이 엔트리로는 적이 나오지 않음
        [Serializable]
        public struct SpawnEntry
        {
            // 내보낼 적 종류
            public EnemyDefinition enemy;

            // 내보낼 마리 수
            public int count;

            [Tooltip("이 엔트리에서 한 마리씩 나오는 간격(초)\n0이면 모두 같은 시각에 나옴")]
            public float interval;

            [Tooltip("웨이브 시작 후 이 엔트리의 첫 마리가 나오는 시각(초)")]
            public float startDelay;

            [Tooltip("적 에셋 체력에 곱하는 배율\n0이나 1이면 에셋 체력 그대로")]
            public float hpMultiplier;

            [Tooltip("한 무리로 붙어 나오는 마리 수\n0이나 1이면 한 마리씩 나오고, 2 이상이면 interval은 무리 사이 간격")]
            public int packSize;

            // 실제로 곱할 체력 배율 (값을 적지 않은 옛 엔트리는 0이라 1로 봄)
            public float HpMultiplier => hpMultiplier > 0f ? hpMultiplier : 1f;

            // 실제 무리 크기 (값을 적지 않은 옛 엔트리는 0이라 1로 봄)
            public int PackSize => Mathf.Max(1, packSize);
        }

        // 화면에 보이는 웨이브 번호
        [SerializeField] int waveNumber = 1;

        // 제한시간(초)
        [SerializeField] float timeLimit = 30f;

        [Tooltip("이 웨이브를 클리어하면 받는 조커 카드 수")]
        [SerializeField] int jokerReward;

        // 이 웨이브의 SpawnEntry 목록
        // 배열 순서는 상관없음, CombatContext가 적이 나오는 시각순으로 다시 정렬
        [SerializeField] SpawnEntry[] entries;

        // 적 체력에 scale을 더 곱한 웨이브 (대전 판, 에셋으로 저장하지 않음)
        public static WaveDefinition CreateScaled(WaveDefinition source, float scale)
        {
            WaveDefinition scaled = Instantiate(source);
            scaled.name = source.name;
            for (int i = 0; i < scaled.entries.Length; i++)
            {
                scaled.entries[i].hpMultiplier = source.entries[i].HpMultiplier * scale;
            }

            return scaled;
        }

        public int WaveNumber => waveNumber;
        public float TimeLimit => timeLimit;
        public int JokerReward => jokerReward;
        public IReadOnlyList<SpawnEntry> Entries => entries;

        // 보스가 나오는 웨이브인지
        public bool HasBoss
        {
            get
            {
                foreach (SpawnEntry entry in entries)
                {
                    if (entry.enemy != null && entry.enemy.Type == EnemyType.Boss)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
