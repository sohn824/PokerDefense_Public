using System;
using System.Collections.Generic;
using PokerDefense.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokerDefense.UI
{
    /**
     * LanguagePreferences
     *
     * 화면 언어 설정 (PlayerPrefs에 저장)
     * 첫 실행이면 기기 언어가 한국어·일본어일 때 그 언어, 그 밖에는 영어로 시작함
     * 첫 씬을 불러오기 전에 Loc.Current를 정하고, 씬을 불러올 때마다 씬 고정 문구를 바꿔 넣음
     */
    public static class LanguagePreferences
    {
        const string Key = "PokerDefense.Language";

        // 고를 수 있는 언어 (옵션의 언어 목록에 이 순서로 나옴)
        static readonly Loc.Language[] available = { Loc.Language.Ko, Loc.Language.En, Loc.Language.Ja };

        public static IReadOnlyList<Loc.Language> Available => available;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            Loc.Current = Saved();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => SceneText.Apply(scene);

        static Loc.Language Saved()
        {
            var saved = (Loc.Language)PlayerPrefs.GetInt(Key, -1);
            if (Array.IndexOf(available, saved) >= 0)
            {
                return saved;
            }
            switch (Application.systemLanguage)
            {
                case SystemLanguage.Korean:
                    return Loc.Language.Ko;
                case SystemLanguage.Japanese:
                    return Loc.Language.Ja;
                default:
                    return Loc.Language.En;
            }
        }

        // 언어 이름은 그 언어로 씀 (한국어, English, 日本語)
        public static string NameOf(Loc.Language language)
        {
            switch (language)
            {
                case Loc.Language.Ko:
                    return Loc.T("lang.ko");
                case Loc.Language.Ja:
                    return Loc.T("lang.ja");
                default:
                    return Loc.T("lang.en");
            }
        }

        public static void Set(Loc.Language language)
        {
            Loc.Current = language;
            PlayerPrefs.SetInt(Key, (int)language);
            PlayerPrefs.Save();
        }
    }
}
