using System;
using System.Collections.Generic;
using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * VoicePreferences
     *
     * 유닛 음성 설정 (PlayerPrefs에 저장, 화면 언어와 따로 고름)
     * 녹음된 음성 언어 하나를 고르거나 끔
     * 저장 값이 없으면 화면 언어와 같은 음성이 있을 때 그 음성, 없으면 첫 음성으로 시작함
     */
    public static class VoicePreferences
    {
        const string Key = "PokerDefense.Voice";
        const int Off = -1;

        // 녹음된 음성 언어 (영어는 녹음 중이라 없는 대사는 한국어로 나옴)
        static readonly Loc.Language[] available = { Loc.Language.Ko, Loc.Language.En, Loc.Language.Ja };

        public static IReadOnlyList<Loc.Language> Available => available;

        // 고른 음성 언어 (null이면 끔)
        public static Loc.Language? Current { get; private set; } = Saved();

        public static bool Enabled => Current.HasValue;

        static Loc.Language? Saved()
        {
            int saved = PlayerPrefs.GetInt(Key, int.MinValue);
            if (saved == Off)
            {
                return null;
            }
            if (Array.IndexOf(available, (Loc.Language)saved) >= 0)
            {
                return (Loc.Language)saved;
            }
            return Array.IndexOf(available, Loc.Current) >= 0 ? Loc.Current : available[0];
        }

        public static void Set(Loc.Language? voice)
        {
            Current = voice;
            PlayerPrefs.SetInt(Key, voice.HasValue ? (int)voice.Value : Off);
            PlayerPrefs.Save();
        }
    }
}
