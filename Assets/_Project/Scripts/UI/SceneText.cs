using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokerDefense.UI
{
    /**
     * SceneText
     *
     * 씬에 한국어로 저장된 고정 문구를 현재 언어로 바꿔 넣음
     * 문자열 표의 scene. 키 한국어 문장과 똑같은 글만 바꿈 (씬 파일은 건드리지 않음)
     * 코드가 나중에 덮어쓰는 글은 그대로 코드 문구가 남음
     */
    public static class SceneText
    {
        const string Prefix = "scene.";

        static Dictionary<string, string> keyByKorean;

        public static void Apply(Scene scene)
        {
            if (Loc.Current == Loc.Language.Ko)
            {
                return;
            }
            keyByKorean ??= BuildLookup();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    // 글을 한 번도 넣지 않은 TMP는 text가 null임
                    if (string.IsNullOrEmpty(text.text))
                    {
                        continue;
                    }
                    if (keyByKorean.TryGetValue(text.text.Replace("\r", ""), out string key))
                    {
                        text.text = Loc.T(key);
                    }
                }
            }
        }

        static Dictionary<string, string> BuildLookup()
        {
            var lookup = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string[]> entry in Loc.Entries)
            {
                if (entry.Key.StartsWith(Prefix))
                {
                    lookup[entry.Value[(int)Loc.Language.Ko]] = entry.Key;
                }
            }
            return lookup;
        }
    }
}
