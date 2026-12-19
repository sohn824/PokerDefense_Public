using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * SummonBurstGraphic
     *
     * 소환 원화 뒤의 후광과 파편을 텍스처 없이 메시로 그리는 UI 컴포넌트
     * 색은 SummonCutIn이 유닛별 표시 설정에서 읽어 넘김
     * SummonCutIn이 넘기는 진행도에 따라 파편이 바깥으로 퍼짐
     */
    public sealed class SummonBurstGraphic : MaskableGraphic
    {
        float progress;
        public bool Mythic { get; set; }

        // 컷인 진행도 (0~1)
        public float Progress
        {
            set
            {
                progress = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Vector2 center = rectTransform.rect.center;
            float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;
            Color gold = new Color(color.r, color.g, color.b, 0.22f);
            Color clear = new Color(color.r, color.g, color.b, 0f);
            // 가장자리로 갈수록 투명해지는 원형 후광
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI * 2f / 64f;
                float b = (i + 1) * Mathf.PI * 2f / 64f;
                Triangle(vh, center, center + Direction(a) * radius, center + Direction(b) * radius, gold, clear, clear);
            }
            // 빛줄기와 파편을 서로 다른 각도·거리로 배치
            float reveal = 1f - Mathf.Pow(1f - progress, 4f);
            int count = Mythic ? 42 : 28;
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.39996f + progress * 0.12f;
                Vector2 direction = Direction(angle);
                Vector2 side = new Vector2(-direction.y, direction.x);
                float reach = radius * (0.65f + (i % 4) * 0.1f) * Mathf.Lerp(.62f, 1f, reveal);
                float spread = i % 3 == 0 ? .055f : .012f;
                bool gilded = Mythic && i % 3 == 0;
                Color ray = gilded ? new Color32(255, 181, 70, 92) : gold;
                Color tip = new Color(ray.r, ray.g, ray.b, 0f);
                Triangle(vh, center + direction * 90f, center + Direction(angle - spread) * reach,
                    center + Direction(angle + spread) * reach, ray, tip, tip);

                Vector2 point = center + direction * radius * (.28f + reveal * .28f + progress * .13f + (i % 3) * .12f);
                float size = (4f + i % 4 * 2f) * (.8f + .2f * Mathf.Sin(i + progress * 11f));
                Color spark = Color.Lerp(color, new Color32(255, 239, 184, 255), .68f);
                if (gilded)
                {
                    spark = new Color32(255, 224, 134, 255);
                    size *= 1.4f;
                }
                Triangle(vh, point + direction * size * 2f, point + side * size, point - direction * size * 2f, spark, gold, gold);
                Triangle(vh, point + direction * size * 2f, point - direction * size * 2f, point - side * size, spark, gold, gold);
            }
        }

        static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        static void Triangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, ca, Vector2.zero);
            vh.AddVert(b, cb, Vector2.zero);
            vh.AddVert(c, cc, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
        }
    }
}
