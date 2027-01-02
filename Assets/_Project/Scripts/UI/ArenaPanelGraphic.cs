using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * ArenaPanelGraphic
     *
     * 모서리를 비스듬히 깎은 패널을 텍스처 없이 메시로 그리는 UI 컴포넌트 (해상도에 영향 받지 않음)
     * 면은 그라데이션 없이 평평하게, 테두리는 1~2px 얇은 선으로 그림 (소환 이름판만 금속 장식을 씀)
     *
     * 마감(Finish)이 Default면 기본 팔각형 패널을 그림
     * 그 밖의 마감은 테이블 UI용 모양으로 그림 (손패 판 장식, 배너, 확률판, 버튼, 배지 등)
     */
    [AddComponentMenu("UI/Arena Panel Graphic")]
    public sealed class ArenaPanelGraphic : MaskableGraphic
    {
        // 패널을 그리는 모양 (마감)
        // Hand - 손패 판 (아무것도 그리지 않음) / Banner - 이번 적 바·족보 설명 판 / Odds - 교체 확률판 / Footer - 아래 행동 영역 그늘
        // Action - 아래 행동 버튼 / Badge - 카드 상태 배지 / Hud - 상단 바
        // Navigation - 상단 메뉴·족보·조합·딜미터 버튼 / Speed - 배속 버튼
        // Summon - 소환 이름판 / Mythic - 빛이 지나가는 신화 소환 이름판
        // Window - 메뉴 창 / Tab - 탭·보조 버튼 / UnitInfo - 유닛 정보판 / TitleShade - 타이틀 버튼 뒤 그늘
        public enum Finish { Default, Hand, Banner, Odds, Footer, Action, Badge, Hud, Navigation, Speed, Summon, Mythic, Window, Tab, UnitInfo, TitleShade }

        // 타이틀 그늘 윗선 - 타이틀 기준선에서 위로 떨어진 거리, 그 위로 투명해지는 길이
        const float TitleShadeTop = 340f;
        const float TitleShadeFade = 150f;

        // 마지막으로 메시를 그릴 때의 화면 배율 (창 크기가 바뀌면 선 두께를 다시 맞춤)
        float drawnScale;

        float sheen;

        public void SetSheen(float progress)
        {
            if (finish != Finish.Mythic || sheen == progress)
            {
                return;
            }
            sheen = progress;
            SetVerticesDirty();
        }

        [SerializeField] Finish finish;

        // 마감을 바꾸고 메시를 다시 그림
        public void SetFinish(Finish value)
        {
            finish = value;
            SetVerticesDirty();
        }

        // 창 제목 아래 구분선을 그릴지 (제목 바로 아래 탭이 있는 창은 탭이 구분을 대신해 끔)
        bool titleRule = true;
        public bool TitleRule
        {
            set
            {
                titleRule = value;
                SetVerticesDirty();
            }
        }

        // ButtonSkin이 버튼 종류에 맞는 색을 고를 때 씀
        public bool IsTableButton => finish == Finish.Action;
        public bool IsHudButton => finish == Finish.Navigation || finish == Finish.Speed;
        public bool IsSpeedButton => finish == Finish.Speed;

        [SerializeField] Color rim = new Color(0.30f, 0.22f, 0.12f, 1f);
        [SerializeField] float corner = 12f;
        [SerializeField] float border = 2f;
        [SerializeField] bool ornaments = true;

        bool champagneButton;

        public void Configure(Color fill, Color edge, bool decorate, bool champagne = false)
        {
            champagneButton = champagne;
            color = fill;
            rim = edge;
            ornaments = decorate;
            raycastTarget = false;
            SetVerticesDirty();
        }

        float ScreenScale => canvas == null ? 1f : canvas.rootCanvas.scaleFactor;

        void Update()
        {
            if (Mathf.Approximately(drawnScale, ScreenScale) == false)
            {
                SetVerticesDirty();
            }
        }

        // 선 두께 width를 화면 픽셀의 정수배(최소 1픽셀)로 맞춤
        // 작은 창에서 두께가 1픽셀보다 얇아지면 놓인 위치에 따라 선이 통째로 사라짐
        float Line(float width) => Mathf.Max(1f, Mathf.Round(width * drawnScale)) / drawnScale;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            drawnScale = Mathf.Max(0.01f, ScreenScale);

            Rect r = GetPixelAdjustedRect();

            if (r.width < 2f || r.height < 2f)
            {
                return;
            }

            if (finish == Finish.TitleShade)
            {
                // 그늘 윗선은 제목(기준선 위 249, 높이 120) 위쪽 끝보다 조금 위라 제목 전체가 진한 그늘 위에 놓임
                // 윗선 위는 위로 갈수록 투명해지고, 아래는 바닥 쪽으로 옅어짐
                float y = r.yMin + r.height * MenuScreen.TitleAnchorY + TitleShadeTop;
                Polygon(vh, Rect.MinMaxRect(r.xMin, y, r.xMax, y + TitleShadeFade), 0, Color.clear, UiStyle.TitleShade);
                Polygon(vh, Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, y), 0, UiStyle.TitleShade, UiStyle.TitleShadeBase);
                return;
            }
            if (finish == Finish.Window)
            {
                DrawWindow(vh, r, titleRule);
                return;
            }
            if (finish == Finish.UnitInfo)
            {
                Polygon(vh, r, 12, UiStyle.OddsEdge, UiStyle.OddsEdge);
                Polygon(vh, Inset(r, Line(2)), 10, UiStyle.BannerFill, UiStyle.BannerFill);
                // 왼쪽 초상화 칸과 본문 사이 구분선
                float x = r.xMin + 153;
                Quad(vh, new Rect(x - 1, r.yMin + 14, Line(1), r.height - 28), UiStyle.Border);
                return;
            }
            if (finish == Finish.Tab)
            {
                Polygon(vh, r, 8, rim, rim);
                Polygon(vh, Inset(r, Line(2)), 6, color, color);
                return;
            }
            if (finish == Finish.Summon || finish == Finish.Mythic)
            {
                DrawSummonPlate(vh, r);
                return;
            }
            if (finish != Finish.Default)
            {
                DrawTablePanel(vh, r);
                return;
            }

            // 바깥 팔각형은 테두리 색, 그 안을 border만큼 줄여 채움 (가장자리에 테두리만 남음)
            Polygon(vh, r, corner, rim, rim);
            float line = border > 0f ? Line(border) : 0f;
            DrawFill(vh, Inset(r, line), Mathf.Max(0f, corner - line), color);
        }

        void DrawFill(VertexHelper vh, Rect rect, float cut, Color fill)
        {
            if (!champagneButton)
            {
                Polygon(vh, rect, cut, fill, fill);
                return;
            }

            // 누를 때 밝아지는 정도를 위아래 색에도 똑같이 반영함
            Color delta = fill - UiStyle.Champagne;
            Polygon(vh, rect, cut, UiStyle.ChampagneTop + delta, UiStyle.ChampagneBottom + delta);
            if (rect.width > cut * 2 && rect.height > 2)
            {
                Quad(vh, new Rect(rect.xMin + cut, rect.yMax - 2, rect.width - 2 * cut, 2), UiStyle.ChampagneHighlight);
            }
        }

        // Default가 아닌 마감을 그림
        // 바탕 위 위쪽 164 안에 제목을 두고, 제목 아래에 짧은 샴페인 선 하나로 본문과 나눔
        void DrawWindow(VertexHelper vh, Rect r, bool rule)
        {
            Polygon(vh, r, 24, UiStyle.OddsEdge, UiStyle.OddsEdge);
            Polygon(vh, Inset(r, Line(2)), 22, UiStyle.PanelBg, UiStyle.PanelBg);
            if (rule == false)
            {
                return;
            }
            float y = r.yMax - 164;
            Quad(vh, new Rect(r.xMin + 60, y, r.width - 120, Line(1)), UiStyle.Border);
            Quad(vh, new Rect(r.center.x - 60, y - 1, 120, 3), UiStyle.Champagne);
        }

        void DrawTablePanel(VertexHelper vh, Rect r)
        {
            Color gold = UiStyle.TableGold;
            if (finish == Finish.Hand)
            {
                // 테이블 펠트가 그대로 보이게 아무것도 그리지 않음
                return;
            }
            if (finish == Finish.Footer)
            {
                Polygon(vh, r, 0, Color.clear, UiStyle.FooterShade);
                return;
            }
            if (finish == Finish.Badge)
            {
                Polygon(vh, r, 8, rim, rim);
                Polygon(vh, Inset(r, Line(2)), 6, color, color);
                return;
            }

            bool action = IsTableButton || IsHudButton;
            bool banner = finish == Finish.Banner;
            Color edge = action ? rim : UiStyle.OddsEdge;
            Color fill = action ? color : banner ? UiStyle.BannerFill : UiStyle.OddsFill;
            float cut = IsTableButton ? 12 : 10;
            float lip = Line(2);
            Polygon(vh, r, cut, edge, edge);
            DrawFill(vh, Inset(r, lip), cut - lip, fill);
            if (finish == Finish.Hud)
            {
                // 조커 카드와 게이지 양쪽 여백에 맞춘 구분선
                Divider(vh, r.xMin + 174, r, gold);
                Divider(vh, r.xMin + 592, r, gold);
            }
        }

        // 조커 정보 양옆의 세로 구분선
        void Divider(VertexHelper vh, float x, Rect r, Color tint)
        {
            Color line = tint * new Color(1f, 1f, 1f, 0.48f);
            Quad(vh, new Rect(x - 1, r.yMin + 26, Line(2), r.height - 52), line);
        }

        // 소환 이름판의 금속 테두리와 양쪽 장식에 등급색을 반영함
        void DrawSummonPlate(VertexHelper vh, Rect r)
        {
            bool mythic = finish == Finish.Mythic;
            Color gold = mythic ? new Color32(255, 176, 141, 255) : new Color32(236, 186, 102, 255);
            Color light = Color.Lerp(rim, Color.white, .55f);
            Color dark = new Color32(27, 15, 16, 255);
            Color metal = ornaments ? gold : rim;
            Polygon(vh, r, 34, light, metal * new Color(.68f, .58f, .48f));
            Polygon(vh, Inset(r, 4), 31, dark, dark);
            Polygon(vh, Inset(r, 10), 27, metal, metal * new Color(.65f, .6f, .5f));
            Polygon(vh, Inset(r, 12), 25, color, Color.Lerp(color, new Color32(10, 8, 17, 255), .85f));
            if (mythic)
            {
                DrawMythicTrim(vh, r, gold, light);
            }
            float y = r.center.y;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = r.center.x + side * (r.width / 2 - 58);
                float lineStart = side < 0 ? x + 14 : x - 134;
                Quad(vh, new Rect(lineStart, y - 1, 120, 2), metal);
                if (mythic)
                {
                    Diamond(vh, x, y, 29, gold);
                    Diamond(vh, x, y, 25, dark);
                    Diamond(vh, x, y, 22, rim);
                }
                Diamond(vh, x, y, 16, light);
                Diamond(vh, x, y, 13, dark);
                Diamond(vh, x, y, 10, rim);
                if (ornaments)
                {
                    Diamond(vh, x - side * 36, y, 7, gold);
                    Diamond(vh, x - side * 55, y, 4, light);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Quad(vh, new Rect(side < 0 ? x : x - 95, y + sign * 10, 95, 2), metal);
                    }
                }
            }
        }

        // 신화 이름판 위아래에 빛이 서로 반대 방향으로 한 번씩 지나감
        void DrawMythicTrim(VertexHelper vh, Rect r, Color gold, Color light)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float y = r.center.y + side * (r.height * .5f - 3);
                float x = r.center.x + side * (sheen - .5f) * (r.width - 96);
                Color shine = Color.Lerp(light, Color.white, .65f);
                shine.a = Mathf.Sin(sheen * Mathf.PI);
                Color clear = new Color(shine.r, shine.g, shine.b, 0f);
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float length = Mathf.Min(136, r.width * .5f - 35 - dir * (x - r.center.x));
                    int n = vh.currentVertCount;
                    Add(vh, new Vector2(x, y - 5), shine);
                    Add(vh, new Vector2(x + dir * length, y), clear);
                    Add(vh, new Vector2(x, y + 5), shine);
                    vh.AddTriangle(n, n + 1, n + 2);
                }
                Diamond(vh, x, y, 7, shine);
                Diamond(vh, r.center.x, y, 16, gold);
                Diamond(vh, r.center.x, y, 12, color);
                Diamond(vh, r.center.x, y, 8, rim);
                Diamond(vh, r.center.x, y, 4, light);
            }
        }

        // (x, y)를 중심으로 세로로 조금 긴 마름모를 그림
        static void Diamond(VertexHelper vh, float x, float y, float radius, Color tint)
        {
            int n = vh.currentVertCount;
            Add(vh, new Vector2(x - radius, y), tint);
            Add(vh, new Vector2(x, y + radius * 1.4f), tint);
            Add(vh, new Vector2(x + radius, y), tint);
            Add(vh, new Vector2(x, y - radius * 1.4f), tint);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }

        // 사각형 r을 n만큼 안쪽으로 줄인 사각형 반환
        static Rect Inset(Rect r, float n)
        {
            return new Rect(r.x + n, r.y + n, Mathf.Max(0f, r.width - n * 2f), Mathf.Max(0f, r.height - n * 2f));
        }

        // 중심점 기준 삼각형 8개로 네 모서리를 cut만큼 깎은 팔각형을 만듦 (위는 top, 아래는 bottom 색)
        static void Polygon(VertexHelper vh, Rect r, float cut, Color top, Color bottom)
        {
            float c = Mathf.Min(cut, Mathf.Min(r.width, r.height) * 0.25f);
            int start = vh.currentVertCount;

            Add(vh, r.center, Color.Lerp(bottom, top, 0.5f));
            Add(vh, new Vector2(r.xMin + c, r.yMin), bottom);
            Add(vh, new Vector2(r.xMax - c, r.yMin), bottom);
            Add(vh, new Vector2(r.xMax, r.yMin + c), bottom);
            Add(vh, new Vector2(r.xMax, r.yMax - c), top);
            Add(vh, new Vector2(r.xMax - c, r.yMax), top);
            Add(vh, new Vector2(r.xMin + c, r.yMax), top);
            Add(vh, new Vector2(r.xMin, r.yMax - c), top);
            Add(vh, new Vector2(r.xMin, r.yMin + c), bottom);

            for (int i = 0; i < 8; i++)
            {
                vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % 8);
            }
        }

        // 사각형 r을 색 c로 채움
        static void Quad(VertexHelper vh, Rect r, Color c)
        {
            int n = vh.currentVertCount;

            Add(vh, new Vector2(r.xMin, r.yMin), c);
            Add(vh, new Vector2(r.xMax, r.yMin), c);
            Add(vh, new Vector2(r.xMax, r.yMax), c);
            Add(vh, new Vector2(r.xMin, r.yMax), c);

            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }

        // vh에 점 p를 색 c로 추가
        static void Add(VertexHelper vh, Vector2 p, Color c)
        {
            UIVertex v = UIVertex.simpleVert;
            v.position = p;
            v.color = c;
            vh.AddVert(v);
        }
    }
}
