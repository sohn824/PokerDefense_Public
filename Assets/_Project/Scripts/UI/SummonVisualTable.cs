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

            [Tooltip("정보 카드 초상화로 자를 얼굴 중심 (원화 기준 비율, x는 왼쪽에서, y는 위에서부터)")]
            public Vector2 faceCenter = new Vector2(0.5f, 0.16f);

            [Tooltip("정보 카드 초상화로 자를 정사각형의 폭 (원화 폭 기준 비율)")]
            [Range(0.05f, 1f)] public float faceSize = 0.34f;

            // 화면에 쓸 짧은 이름과 컷인 문구 (문자열 표에 있으면 표 값을 씀)
            public string DisplayName => unit == null ? displayName : Loc.Or($"unit.{unit.Id}.short", displayName);
            public string Subtitle => unit == null ? subtitle : Loc.Or($"unit.{unit.Id}.cutin", subtitle);

            [Tooltip("컷인에서 하나를 골라 재생할 등장 대사 (없으면 대사 없음)")]
            public AudioClip[] voices = Array.Empty<AudioClip>();

            [Tooltip("보드에서 유닛을 고를 때 하나를 골라 재생할 대사 (없으면 대사 없음)")]
            public AudioClip[] clickVoices = Array.Empty<AudioClip>();

            [Tooltip("승급 대사 (첫 번째가 ★2, 두 번째가 ★3, 없으면 대사 없음)")]
            public AudioClip[] promoteVoices = Array.Empty<AudioClip>();

            // 원화 텍스처에서 얼굴 중심(faceCenter) 둘레의 정사각형(폭 faceSize)을 가리키는 UV (RawImage.uvRect용)
            public Rect FaceUv()
            {
                Texture texture = portrait.texture;
                Rect rect = portrait.textureRect;
                float side = faceSize * rect.width;
                float x = rect.x + faceCenter.x * rect.width - side * 0.5f;
                float y = rect.y + (1f - faceCenter.y) * rect.height - side * 0.5f;
                return new Rect(x / texture.width, y / texture.height, side / texture.width, side / texture.height);
            }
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
