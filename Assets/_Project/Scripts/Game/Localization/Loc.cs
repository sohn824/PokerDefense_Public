using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * Loc
     *
     * 화면 문구를 키로 찾아 현재 언어 문장으로 돌려주는 문자열 표
     * 표는 Resources/Localization/Strings.csv (열 순서: key, ko, en, ja)
     * 번역 칸이 비어 있으면 한국어로 대신함
     * 없는 키는 키 그대로 돌려주고 에디터에서 경고함
     * 현재 언어는 LanguagePreferences가 게임 시작 때 정함 (테스트에서는 한국어)
     */
    public static class Loc
    {
        public enum Language { Ko, En, Ja }

        public const string TablePath = "Localization/Strings";

        public static Language Current { get; set; } = Language.Ko;

        static Dictionary<string, string[]> table;

        public static IReadOnlyDictionary<string, string[]> Entries => Table;

        public static string T(string key)
        {
            if (Table.TryGetValue(key, out string[] row) == false)
            {
#if UNITY_EDITOR
                Debug.LogWarning($"[Loc] 표에 없는 키: {key}");
#endif
                return key;
            }
            string text = row[(int)Current];
            return string.IsNullOrEmpty(text) ? row[(int)Language.Ko] : text;
        }

        public static string F(string key, params object[] args) => string.Format(T(key), args);

        // 데이터 에셋 문구용, 표에 키가 없으면 에셋 값을 그대로 씀
        public static string Or(string key, string fallback) => Table.ContainsKey(key) ? T(key) : fallback;

        static Dictionary<string, string[]> Table => table ??= Load();

        static Dictionary<string, string[]> Load()
        {
            var result = new Dictionary<string, string[]>();
            TextAsset asset = Resources.Load<TextAsset>(TablePath);
            if (asset == null)
            {
                Debug.LogError($"[Loc] 문자열 표를 찾지 못함: Resources/{TablePath}");
                return result;
            }
            List<List<string>> rows = ParseCsv(asset.text);
            int languages = System.Enum.GetValues(typeof(Language)).Length;
            for (int i = 1; i < rows.Count; i++)
            {
                List<string> row = rows[i];
                if (row.Count == 0 || string.IsNullOrEmpty(row[0])) continue;
                var texts = new string[languages];
                for (int l = 0; l < languages; l++) texts[l] = l + 1 < row.Count ? row[l + 1] : string.Empty;
                result[row[0]] = texts;
            }
            return result;
        }

        // 큰따옴표로 감싼 칸 안의 쉼표·줄바꿈·"" 이스케이프를 지원하는 CSV 읽기
        // 칸 안의 줄바꿈은 \n 하나로 맞춤
        public static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            int start = text.Length > 0 && text[0] == '﻿' ? 1 : 0;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    // git이 칸 안의 줄바꿈도 CRLF로 바꿀 수 있어 \r은 버림
                    if (c == '\r') continue;
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(cell.ToString()); cell.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row);
            }
            return rows;
        }
    }
}
