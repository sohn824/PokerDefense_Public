using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * DisplayPreferences
     *
     * 전투 연출과 PC 화면 모드 설정 (PlayerPrefs에 저장)
     * 전체화면 - 모니터 높이에 맞춘 세로 화면을 그리고 좌우는 검게 둠 (테두리 없는 전체화면)
     * 창 모드 - 모니터 높이의 85% 크기 세로 창
     * 에디터·모바일에서는 아무것도 하지 않음
     */
    public static class DisplayPreferences
    {
        const string FullscreenKey = "PokerDefense.Display.Fullscreen";

        const string ShakeKey = "PokerDefense.Display.ScreenShake";
        const string OpponentViewKey = "PokerDefense.Display.OpponentView";
        // 기존 설정과 호환되도록 저장할 때만 투명도 기준으로 변환함
        const string TransparencyKey = "PokerDefense.Display.EffectTransparency";

        public static bool ShakeEnabled { get; private set; } = PlayerPrefs.GetInt(ShakeKey, 1) != 0;
        public static bool OpponentView { get; private set; } = PlayerPrefs.GetInt(OpponentViewKey, 1) != 0;
        public static int EffectOpacity { get; private set; } = 100 - Mathf.Clamp(PlayerPrefs.GetInt(TransparencyKey, 0), 0, 100);

        public static void SetShake(bool enabled)
        {
            ShakeEnabled = enabled;
            PlayerPrefs.SetInt(ShakeKey, enabled ? 1 : 0);
        }

        // 대전에서 상대 화면(OpponentScreen)을 보여 줄지
        public static void SetOpponentView(bool enabled)
        {
            OpponentView = enabled;
            PlayerPrefs.SetInt(OpponentViewKey, enabled ? 1 : 0);
        }

        public static void SetOpacity(int percent)
        {
            EffectOpacity = Mathf.Clamp(percent, 0, 100);
            PlayerPrefs.SetInt(TransparencyKey, 100 - EffectOpacity);
        }

        // 이펙트의 시간별 투명도에 설정값을 곱함 (옅어지는 연출은 그대로)
        public static Color EffectColor(Color color)
        {
            color.a *= EffectOpacity * 0.01f;
            return color;
        }

        // 세로 화면 비율 (가로 / 세로)
        const float Aspect = 9f / 16f;

        // 창 모드 높이 비율 (작업 표시줄·제목 표시줄 자리를 남김)
        const float WindowHeightRatio = 0.85f;

        public static bool IsSupported => Application.platform == RuntimePlatform.WindowsPlayer
            || Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.LinuxPlayer;

        public static bool Fullscreen => PlayerPrefs.GetInt(FullscreenKey, 1) == 1;

        public static void Set(bool fullscreen)
        {
            PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
            PlayerPrefs.Save();
            Apply();
        }

        // 저장된 모드로 해상도를 맞춤
        // 전체화면에서 비율이 다른 부분은 Unity가 검은 여백으로 채움
        public static void Apply()
        {
            if (IsSupported == false)
            {
                return;
            }

            int displayHeight = Display.main.systemHeight;
            int height = Fullscreen ? displayHeight : Mathf.RoundToInt(displayHeight * WindowHeightRatio);
            int width = Mathf.RoundToInt(height * Aspect);
            Screen.SetResolution(width, height, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }
}
