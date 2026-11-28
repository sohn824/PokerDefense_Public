using System;
using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * SummonVisualTable
     *
     * 유닛별 소환 원화와 표시 설정을 모아 둔 표
     * 원화가 준비된 유닛부터 등록하고, 등록하지 않은 유닛은 컷인을 건너뜀
     * 유닛 이름은 UnitDefinition에서 읽고, 다른 이름을 보여줄 때만 displayName을 채움
     */
    [CreateAssetMenu(menuName = "PokerDefense/Summon Visual Table", fileName = "SummonVisualTable")]
    public sealed class SummonVisualTable : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public UnitDefinition unit;
            public Sprite portrait;
            public string displayName;
            public string subtitle = "전장에 합류합니다";
            public Color accent = new Color(1f, 0.8f, 0.37f, 1f);
            public Vector2 portraitOffset = new Vector2(0f, 60f);
            [Min(0.1f)] public float portraitScale = 1f;
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();

        // 유닛과 원화가 모두 연결된 첫 번째 항목을 반환
        public bool TryGet(UnitDefinition unit, out Entry visual)
        {
            if (unit != null)
            {
                foreach (Entry entry in entries)
                {
                    if (entry != null && entry.unit == unit && entry.portrait != null)
                    {
                        visual = entry;
                        return true;
                    }
                }
            }
            visual = null;
            return false;
        }
    }
}
