using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PokerDefense.Game;
using PokerDefense.UI;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Editor
{
    /**
     * VoiceLinkSetup
     *
     * 한국어 대사와 같은 이름의 다른 언어 대사를 찾아 SummonVisualTable의 localizedVoices에 연결하는 메뉴
     * 대사 파일은 Voices/언어/유닛/파일 구조로 두고, 언어 폴더 이름은 Loc.Language 이름(ko, ja, en)을 씀
     * 예: Voices/ko/Scout/voice_scout_1.wav ↔ Voices/ja/Scout/voice_scout_1.wav
     * 새 언어 대사 파일을 넣었으면 다시 실행함
     */
    public static class VoiceLinkSetup
    {
        const string TablePath = "Assets/_Project/Data/SummonVisualTable.asset";
        const string KoreanFolder = "/Voices/ko/";
        const string VoicesRoot = "Assets/_Project/Audio/Voices";

        static readonly string[] Extensions = { ".wav", ".mp3", ".ogg" };

        [MenuItem("Tools/Poker Defense/Link Localized Voices")]
        public static void Link()
        {
            var table = AssetDatabase.LoadAssetAtPath<SummonVisualTable>(TablePath);
            var entries = (SummonVisualTable.Entry[])typeof(SummonVisualTable)
                .GetField("entries", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(table);

            var languages = new List<(Loc.Language language, string folder)>();
            foreach (string folder in AssetDatabase.GetSubFolders(VoicesRoot))
            {
                string name = Path.GetFileName(folder);
                if (Enum.TryParse(name, true, out Loc.Language language) && language != Loc.Language.Ko)
                {
                    languages.Add((language, name));
                }
            }

            var linked = new Dictionary<Loc.Language, int>();
            int total = 0;
            foreach (SummonVisualTable.Entry entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }
                total += entry.voices.Length + entry.clickVoices.Length + entry.promoteVoices.Length;

                var sets = new List<SummonVisualTable.VoiceSet>();
                foreach ((Loc.Language language, string folder) in languages)
                {
                    var set = new SummonVisualTable.VoiceSet
                    {
                        language = language,
                        voices = Find(entry.voices, folder).Where(clip => clip != null).ToArray(),
                        clickVoices = Find(entry.clickVoices, folder).Where(clip => clip != null).ToArray(),
                        // 승급 대사는 순서가 ★2·★3을 뜻하므로 없는 자리도 null로 둠
                        promoteVoices = Find(entry.promoteVoices, folder),
                    };
                    int count = set.voices.Length + set.clickVoices.Length + set.promoteVoices.Count(clip => clip != null);
                    if (count == 0)
                    {
                        continue;
                    }
                    if (set.promoteVoices.All(clip => clip == null))
                    {
                        set.promoteVoices = Array.Empty<AudioClip>();
                    }
                    linked[language] = (linked.TryGetValue(language, out int sum) ? sum : 0) + count;
                    sets.Add(set);
                }
                entry.localizedVoices = sets.ToArray();
            }

            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            string summary = string.Join(", ", languages.Select(l => $"{l.folder} {(linked.TryGetValue(l.language, out int n) ? n : 0)}/{total}"));
            Debug.Log("Linked localized voices: " + summary);
        }

        // 한국어 대사마다 같은 자리의 다른 언어 파일 (없으면 null)
        static AudioClip[] Find(AudioClip[] korean, string folder)
        {
            var found = new AudioClip[korean.Length];
            for (int i = 0; i < korean.Length; i++)
            {
                string path = korean[i] == null ? null : AssetDatabase.GetAssetPath(korean[i]);
                if (string.IsNullOrEmpty(path) || path.Contains(KoreanFolder) == false)
                {
                    continue;
                }
                string stem = Path.ChangeExtension(path.Replace(KoreanFolder, "/Voices/" + folder + "/"), null);
                foreach (string extension in Extensions)
                {
                    found[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(stem + extension);
                    if (found[i] != null)
                    {
                        break;
                    }
                }
            }
            return found;
        }
    }
}
