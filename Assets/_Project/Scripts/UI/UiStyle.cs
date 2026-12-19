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
        // 패널 - 어두운 무채색 바탕
        public static readonly Color PanelBg = new Color(0.045f, 0.045f, 0.045f, 1f);   // 창·패널 바탕
        public static readonly Color Plate   = new Color(0.055f, 0.055f, 0.055f, 1f);   // 정보판·배지 바탕
        public static readonly Color Scrim   = new Color(0f, 0f, 0f, 0.72f);            // 창 뒤에 까는 어두운 막

        // 버튼 - 주 행동은 채운 강조색, 보조는 낮은 대비의 어두운 바탕, 위험은 따뜻한 붉은색
        public static readonly Color ButtonPrimary   = new Color(0.035f, 0.235f, 0.155f, 1f);
        public static readonly Color ButtonSecondary = new Color(0.055f, 0.065f, 0.074f, 1f);
        public static readonly Color ButtonDanger    = new Color(0.245f, 0.066f, 0.048f, 1f);

        // 비활성 버튼 바탕 - 역할색 없이 확실히 죽은 어두운 중립색
        public static readonly Color ButtonDisabled = new Color(0.032f, 0.037f, 0.042f, 1f);

        // 테두리 - 패널·버튼 가장자리 (기본은 따뜻한 금속색, 죽은 상태는 어둡게, 주 행동은 초록)
        public static readonly Color Border        = new Color(0.300f, 0.225f, 0.135f, 1f);
        public static readonly Color BorderMuted   = new Color(0.090f, 0.105f, 0.120f, 1f);
        public static readonly Color BorderPrimary = new Color(0.180f, 0.480f, 0.320f, 1f);

        // 본문 - 밝은 중립색 세 단계
        public static readonly Color TextPrimary = new Color(0.925f, 0.929f, 0.949f, 1f);
        public static readonly Color TextBody    = new Color(0.843f, 0.851f, 0.878f, 1f);
        public static readonly Color TextMuted   = new Color(0.604f, 0.627f, 0.690f, 1f);

        // 강조 금색 - 현재 족보 강조·음소거 체크 표시 등
        public static readonly Color Accent =new Color(1f, 0.843f, 0.420f, 1f);

        // 제목 금색 - 결과 화면·라운드 결과 제목
        public static readonly Color TitleGold = new Color(0.92f, 0.78f, 0.53f, 1f);

        // 타이틀 화면 - 게임 이름과 부제
        public static readonly Color TitleLogo    = new Color32(255, 221, 152, 255);
        public static readonly Color TitleTagline = new Color32(255, 239, 204, 255);

        // 타이틀 그늘 - 제목 아래는 진하게, 바닥 쪽은 옅은 청록으로 풀림
        public static readonly Color TitleShade     = new Color32(10, 6, 13, 226);
        public static readonly Color TitleShadeBase = new Color32(2, 16, 16, 70);

        // 옵션 슬라이더 - 채워진 부분
        public static readonly Color SliderFill = new Color32(42, 177, 132, 255);

        // 테이블 장식 - 장식선·마름모의 금색과 청동색
        public static readonly Color TableGold   = new Color32(224, 177, 95, 255);
        public static readonly Color TableBronze = new Color32(110, 67, 32, 255);

        // 테이블 패널 - 배너 바탕, 확률판 바탕·테두리, 아래 행동 영역 그늘
        public static readonly Color BannerFill  = new Color32(58, 17, 30, 255);
        public static readonly Color OddsFill    = new Color32(9, 42, 38, 255);
        public static readonly Color OddsEdge    = new Color32(166, 134, 79, 255);
        public static readonly Color FooterShade = new Color32(9, 5, 6, 145);

        // 상단 HUD 버튼 - 메뉴류는 자주, 배속은 초록, 테두리는 밝은 금색
        public static readonly Color HudButton      = new Color32(68, 24, 38, 255);
        public static readonly Color HudSpeedButton = new Color32(15, 89, 69, 255);
        public static readonly Color HudButtonEdge  = new Color32(226, 179, 103, 255);

        // 아래 행동 버튼 - 주 행동은 초록, 보조는 자주, 비활성은 어두운 회색
        public static readonly Color TableButtonPrimary   = new Color32(13, 102, 75, 255);
        public static readonly Color TableButtonSecondary = new Color32(119, 32, 53, 255);
        public static readonly Color TableButtonDisabled  = new Color32(41, 36, 41, 255);
        public static readonly Color TableButtonEdge      = new Color32(245, 200, 120, 255);
        public static readonly Color TableButtonEdgeMuted = new Color32(122, 101, 77, 255);
        public static readonly Color TabIdle = new Color32(31, 53, 52, 255);
        public static readonly Color TabEdge = new Color32(78, 107, 99, 255);
        public static readonly Color RowEven = new Color32(15, 41, 40, 255);
        public static readonly Color RowOdd = new Color32(10, 30, 32, 255);
        public static readonly Color WindowShade = new Color32(3, 5, 9, 241);

        // 글자 크기 네 단계 - 제목 / 행동(버튼) / 본문 / 보조
        public const float TitleSize   = 72f;
        public const float ActionSize  = 40f;
        public const float BodySize    = 34f;
        public const float CaptionSize = 30f;

        // 간격 공통 배수
        public const float Unit = 8f;
    }
}
