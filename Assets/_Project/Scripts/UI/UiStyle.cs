using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * UiStyle
     *
     * 모든 화면이 함께 쓰는 색·글자 크기·간격 값을 모아 둔 클래스
     */
    public static class UiStyle
    {
        // 강조색 - 샴페인 골드 한 가지 (주 행동 채움·테두리·장식선), 밝은 단계는 제목·강조 글
        public static readonly Color Champagne      = new Color32(210, 181, 122, 255);
        public static readonly Color ChampagneLight = new Color32(230, 207, 159, 255);
        public static readonly Color ChampagneTop = new Color32(228, 205, 155, 255);
        public static readonly Color ChampagneBottom = new Color32(194, 164, 102, 255);
        public static readonly Color ChampagneHighlight = new Color32(255, 242, 203, 255);
        public static readonly Color TextDisabled = new Color32(147, 145, 141, 255);

        // 샴페인 채움 위에 쓰는 어두운 글
        public static readonly Color Ink = new Color32(28, 21, 8, 255);

        // TMP 서식 태그용 - 강조 글(제목·족보·랭크)과 흐린 보조 글
        public const string GoldHex  = "#E6CF9F";
        public const string MutedHex = "#9A958C";
        public const string WarningHex = "#FF6B5A";

        // 경고 - WarningHex와 같은 색
        public static readonly Color Warning = new Color32(255, 107, 90, 255);

        // 패널 - 검정에 가까운 무채색 바탕
        public static readonly Color PanelBg = new Color32(18, 19, 21, 255);    // 창·패널 바탕
        public static readonly Color Plate   = new Color32(26, 27, 30, 255);    // 정보판·배지 바탕
        public static readonly Color Scrim   = new Color(0f, 0f, 0f, 0.72f);    // 창 뒤에 까는 어두운 막

        // 버튼 - 주 행동은 샴페인 채움, 보조는 바탕보다 한 단계 밝은 면, 위험은 낮은 채도의 벽돌색
        public static readonly Color ButtonPrimary   = Champagne;
        public static readonly Color ButtonSecondary = new Color32(30, 31, 35, 255);
        public static readonly Color ButtonDanger    = new Color32(142, 59, 46, 255);

        // 비활성 버튼 바탕 - 역할색 없이 확실히 죽은 어두운 중립색
        public static readonly Color ButtonDisabled = new Color32(23, 24, 26, 255);

        // 테두리 - 1~2px 얇은 선 (기본은 반투명 샴페인, 죽은 상태는 옅은 흰색, 주 행동은 밝은 샴페인)
        public static readonly Color Border        = new Color32(210, 181, 122, 90);
        public static readonly Color BorderMuted   = new Color32(255, 255, 255, 20);
        public static readonly Color BorderPrimary = ChampagneLight;

        // 본문 - 따뜻한 미색 세 단계
        public static readonly Color TextPrimary = new Color32(245, 241, 234, 255);
        public static readonly Color TextBody    = new Color32(228, 222, 212, 255);
        public static readonly Color TextMuted   = new Color32(154, 149, 140, 255);

        // 강조 - 현재 족보 강조·음소거 체크 표시 등
        public static readonly Color Accent = Champagne;

        // 제목 - 창·결과 화면·라운드 결과 제목
        public static readonly Color TitleGold = ChampagneLight;

        // 타이틀 화면 - 게임 이름과 부제
        public static readonly Color TitleLogo    = new Color32(241, 229, 214, 255);

        // 타이틀 그늘 - 제목 아래는 진하게, 바닥 쪽은 옅어짐
        public static readonly Color TitleShade     = new Color32(10, 6, 13, 226);
        public static readonly Color TitleShadeBase = new Color32(8, 8, 10, 70);

        // 옵션 슬라이더 - 채워진 부분
        public static readonly Color SliderFill = Champagne;

        // 테이블 장식 - 장식선의 샴페인과 그보다 어두운 선
        public static readonly Color TableGold   = Champagne;
        public static readonly Color TableBronze = new Color32(110, 96, 70, 255);

        // 테이블 패널 - 배너 바탕, 확률판 바탕·테두리, 아래 행동 영역 그늘
        public static readonly Color BannerFill  = new Color32(23, 24, 27, 255);
        public static readonly Color OddsFill    = new Color32(20, 21, 24, 255);
        public static readonly Color OddsEdge    = new Color32(210, 181, 122, 115);
        public static readonly Color FooterShade = new Color32(6, 6, 8, 150);

        // 상단 HUD 버튼 - 메뉴류·배속 모두 어두운 면에 반투명 샴페인 테두리
        public static readonly Color HudButton      = new Color32(30, 31, 35, 255);
        public static readonly Color HudSpeedButton = new Color32(30, 31, 35, 255);
        public static readonly Color HudButtonEdge  = new Color32(210, 181, 122, 115);

        // 아래 행동 버튼 - 주 행동은 샴페인 채움, 보조는 어두운 면, 비활성은 더 어두운 면
        public static readonly Color TableButtonPrimary   = Champagne;
        public static readonly Color TableButtonSecondary = new Color32(30, 31, 35, 255);
        public static readonly Color TableButtonDisabled  = new Color32(23, 24, 26, 255);
        public static readonly Color TableButtonEdge      = ChampagneLight;
        public static readonly Color TableButtonEdgeMuted = new Color32(255, 255, 255, 36);

        // 탭·목록 줄 - 고르지 않은 탭, 고른 탭(어두운 샴페인), 탭 테두리, 줄무늬 두 단계, 창 뒤 막
        public static readonly Color TabIdle = new Color32(26, 27, 30, 255);
        public static readonly Color TabSelected = new Color32(48, 42, 31, 255);
        public static readonly Color TabEdge = new Color32(255, 255, 255, 30);
        public static readonly Color RowEven = new Color32(24, 25, 28, 255);
        public static readonly Color RowOdd = new Color32(20, 21, 24, 255);
        // 목표 조합 표시 (보드의 재료 칸과 조합표가 같이 씀)
        public static readonly Color Goal = new Color32(99, 255, 228, 255);
        public static readonly Color WindowShade = new Color32(4, 4, 6, 235);

        // 글자 크기 네 단계 - 제목 / 행동(버튼) / 본문 / 보조
        public const float TitleSize   = 72f;
        public const float ActionSize  = 40f;
        public const float BodySize    = 34f;
        public const float CaptionSize = 30f;

        // 간격 공통 배수
        public const float Unit = 8f;
    }
}
