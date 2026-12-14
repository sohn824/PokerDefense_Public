using PokerDefense.Poker;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    // 카드의 위치와 크기에 맞춰 테두리와 반짝임을 하나의 메시로 그림
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HandCelebration : MaskableGraphic
    {
        readonly Vector3[] corners = new Vector3[4];
        readonly float[] delays = new float[5];
        CardView[] views;
        HandCategory category;
        float elapsed;
        bool linked, royal, five;
        Color ink;

        public void Begin(CardView[] cards, Card[] hand, HandResult result)
        {
            views = cards;
            category = result.Category;
            five = category == HandCategory.FiveOfAKind;
            royal = category == HandCategory.RoyalStraightFlush;
            linked = category == HandCategory.StraightFlush || category == HandCategory.BackStraightFlush || royal;
            ink = five ? new Color(1f, .61f, .12f) : royal ? new Color(1f, .84f, .3f)
                : linked ? new Color(.32f, .92f, 1f) : new Color(1f, .78f, .28f);
            for (int i = 0; i < hand.Length; i++)
            {
                delays[i] = -1f;
                for (int k = 0; k < result.KeyCards.Count; k++)
                {
                    if (hand[i] != result.KeyCards[k]) continue;
                    // 풀하우스는 KeyCards의 앞 세 장이 트리플, 뒤 두 장이 페어이므로 이 순서로 강조함
                    delays[i] = category == HandCategory.FullHouse ? (k < 3 ? 0f : .23f)
                        : category == HandCategory.FourOfAKind ? 0f : i * .07f;
                    break;
                }
            }
            gameObject.SetActive(true);
            Tick(0f);
        }

        public void Tick(float time)
        {
            elapsed = time;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (views == null || elapsed <= 0f)
                return;
            float fade = Mathf.Clamp01((1.4f - elapsed) / .4f);
            if (five) Box(mesh, rectTransform.rect, Color.black, .28f * fade * Mathf.Clamp01(elapsed * 5));
            Vector2 previous = default;
            for (int i = 0; i < views.Length; i++)
            {
                var card = (RectTransform)views[i].transform;
                card.GetWorldCorners(corners);
                Vector2 min = rectTransform.InverseTransformPoint(corners[0]);
                Vector2 max = rectTransform.InverseTransformPoint(corners[2]);
                Rect r = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                float t = elapsed - delays[i];
                if (delays[i] < 0f || t < 0f) continue;
                float pulse = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .46f));
                float light = fade * Mathf.Clamp01(t * 13f);
                Color tint = Color.Lerp(ink, Color.white, pulse * .68f);
                if (five) Box(mesh, r, ink, .16f * light);
                Box(mesh, r, tint, pulse * .32f);
                for (int edge = 0; edge < 4; edge++)
                {
                    Vector2 a = rectTransform.InverseTransformPoint(corners[edge]);
                    Vector2 b = rectTransform.InverseTransformPoint(corners[(edge + 1) % 4]);
                    Vector2 inset = (b - a).normalized * 12f;
                    Glow(mesh, a + inset, b - inset, tint, light * (.48f + .42f * pulse));
                }
                Vector2 tip = new Vector2(r.center.x, r.yMax + 7);
                if (linked && i > 0) Glow(mesh, previous, tip, ink, light);
                previous = tip;
                Star(mesh, tip, 6 + 9 * pulse, light);
                for (int j = 0; j < 5; j++)
                {
                    float p = Mathf.Clamp01((t - j * .04f) / .73f);
                    float x = Mathf.Repeat(i * .37f + j * .61f, 1f);
                    Vector2 pos = new Vector2(r.xMin + r.width * x, r.yMax + p * (18 + j * 5));
                    Star(mesh, pos, 2 + j, Mathf.Sin(p * Mathf.PI) * fade);
                }
            }

        }

        void Star(VertexHelper m, Vector2 c, float size, float alpha)
        {
            for (int i = 0; i < 4; i++)
            {
                float angle = Mathf.PI * i / 2;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 side = new Vector2(-dir.y, dir.x) * size * .17f;
                Quad(m, c - side, c + dir * size, c + side, c, Color.white, alpha);
            }
        }

        void Glow(VertexHelper m, Vector2 a, Vector2 b, Color tint, float alpha)
        {
            Vector2 n = new Vector2(a.y - b.y, b.x - a.x).normalized;
            // 중심선에서 멀어질수록 빛이 옅어지도록 양쪽 가장자리의 투명도를 높임
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 outer = n * (side * 10f);
                int index = m.currentVertCount;
                Color bright = ink;
                bright.a = alpha * .65f;
                Color clear = ink;
                clear.a = 0;
                m.AddVert(a, bright, Vector2.zero);
                Vector2 feather = (b - a).normalized * 10f;
                m.AddVert(a + outer + feather, clear, Vector2.zero);
                m.AddVert(b + outer - feather, clear, Vector2.zero);
                m.AddVert(b, bright, Vector2.zero);
                m.AddTriangle(index, index + 1, index + 2);
                m.AddTriangle(index, index + 2, index + 3);
            }
            Quad(m, a - n, a + n, b + n, b - n, tint, alpha);
        }

        static void Box(VertexHelper m, Rect r, Color tint, float alpha) =>
            Quad(m, r.min, new Vector2(r.xMin, r.yMax), r.max, new Vector2(r.xMax, r.yMin), tint, alpha);

        static void Quad(VertexHelper m, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint, float alpha)
        {
            if (alpha <= .001f)
                return;
            tint.a = alpha;
            int start = m.currentVertCount;
            m.AddVert(a, tint, Vector2.zero);
            m.AddVert(b, tint, Vector2.zero);
            m.AddVert(c, tint, Vector2.zero);
            m.AddVert(d, tint, Vector2.zero);
            m.AddTriangle(start, start + 1, start + 2);
            m.AddTriangle(start, start + 2, start + 3);
        }
    }
}
