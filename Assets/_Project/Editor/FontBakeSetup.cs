using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using PokerDefense.Game;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace PokerDefense.Editor
{
    /**
     * FontBakeSetup
     *
     * 게임에 나오는 글자를 모아 Body·Heading 폰트 에셋에 미리 굽는 클래스
     * Body는 거의 모든 글(Pretendard), Heading은 타이틀·창 제목·족보 이름 같은 제목 글(Pretendard ExtraBold)
     * Card는 카드 숫자(2~10·J·Q·K·A)만 담은 Montserrat SemiBold, 다른 글자는 Heading으로 넘김
     * 구운 에셋은 정적이라 실행 중에 아틀라스가 늘거나 파일이 바뀌지 않음
     * 목록에 없는 글자는 동적 폴백 에셋(... SDF Dynamic)이 그때그때 채움
     * 일본어는 문자열 표의 ja 칸 글자를 JP 정적 에셋(Noto Sans JP)에 따로 굽고 동적 폴백보다 앞에 붙임
     * 한국어 글꼴에도 가나·한자 일부가 있어 동적 폴백이 먼저면 일본어 글꼴이 섞임
     * 원본 글꼴 파일은 Styles 표에서 바꾸고, 에셋 파일은 그대로 고쳐 GUID와 씬의 참조를 유지함
     * 문구를 추가했으면 다시 실행함
     */
    public static class FontBakeSetup
    {
        const string Folder = "Assets/_Project/Art/Fonts/";
        // 지금 글자 수(약 470자)가 아틀라스 한 장에 여유 있게 들어가는 크기
        // 여백 비율은 기존 90pt·9px과 같은 10%로 유지함
        const int AtlasSize = 2048;
        const int SamplingSize = 80;
        const int Padding = 8;

        // 굽는 글꼴 두 벌 - 에셋 이름 앞부분, 한국어·영어 원본 파일, 일본어 원본 파일
        static readonly (string Name, string Source, string Japanese)[] Styles = {
            ("Body", "Pretendard-Medium.otf", "NotoSansJP-Medium.otf"),
            ("Heading", "Pretendard-ExtraBold.otf", "NotoSansJP-Bold.otf"),
        };

        // 카드 숫자 글꼴 - 원본 파일, 굽는 글자, 아틀라스 크기 (14자라 작은 한 장이면 충분함)
        const string CardSource = "Montserrat-SemiBold.ttf";
        const string CardCharacters = "0123456789AJQK";
        const int CardAtlasSize = 512;

        // 화면 문구 표 (ko·en 칸은 Body·Heading, ja 칸은 JP 에셋에 구움)
        const string StringTable = "Assets/_Project/Resources/" + Loc.TablePath + ".csv";
        const int JaColumn = 1 + (int)Loc.Language.Ja;

        // 화면에 나오는 문구가 들어 있는 폴더
        static readonly string[] SourceFolders = {
            "Assets/_Project/Scripts", "Assets/_Project/Scenes", "Assets/_Project/Prefabs", "Assets/_Project/Data"
        };

        // 스크립트의 문자열·문자 리터럴
        static readonly Regex Literal = new Regex("\"(?:\\\\.|[^\"\\\\\\n])*\"|'(?:\\\\.|[^'\\\\\\n])'");
        // 씬·에셋 파일은 한글을 \uXXXX로 적음
        static readonly Regex Escape =new Regex(@"\\u([0-9a-fA-F]{4})");

        [MenuItem("Tools/Poker Defense/Bake Static Fonts")]
        public static void Bake()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode before baking fonts.");
            }

            string characters = CollectCharacters();
            string japanese = CollectJapanese();
            var report = new StringBuilder($"Baked {characters.Length} characters, Japanese {japanese.Length}");
            foreach (var style in Styles)
            {
                TMP_FontAsset japaneseFont = BakeJapanese(style.Name, LoadSource(style.Japanese), japanese, out string japaneseMissing);
                report.Append($"\n{japaneseFont.name}: {japaneseFont.atlasTextures.Length} atlas");
                if (japaneseMissing.Length > 0)
                {
                    report.Append($", missing in font file: {japaneseMissing}");
                }

                Font source = LoadSource(style.Source);
                TMP_FontAsset fallback = LoadOrCreateDynamic(style.Name, source);
                TMP_FontAsset font = BakeStatic(style.Name, source, characters, fallback, japaneseFont, out string missing);
                MatchLineMetrics(japaneseFont, font);
                report.Append($"\n{font.name}: {font.atlasTextures.Length} atlas");
                if (missing.Length > 0)
                {
                    report.Append($", missing in font file: {missing}");
                }
            }
            TMP_FontAsset card = BakeCard(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(StaticPath("Heading")), out string cardMissing);
            report.Append($"\n{card.name}: {CardCharacters.Length} characters");
            if (cardMissing.Length > 0)
            {
                report.Append($", missing in font file: {cardMissing}");
            }
            AssetDatabase.SaveAssets();
            Debug.Log(report.ToString());
        }

        // 제목 글꼴을 쓰는 글 - 큰 글(44 이상) 중 이 이름인 것
        // 창 제목, 족보 이름, 결과 제목, 소환 이름판, 카드 숫자(카드 숫자만 Card 에셋)
        static readonly string[] HeadingNames = { "Title", "TitleLabel", "CategoryLabel", "Name", CardRankName };

        // 카드 숫자 글 이름 - 이 글만 Heading 대신 Card 에셋을 씀
        const string CardRankName = "Rank";
        const float HeadingMinSize = 44f;
        static readonly string[] HeadingScenes = { "Title", "Game" };

        // Apply Heading Font - Title·Game 씬의 제목 글을 Heading 에셋으로 바꿈
        // 씬을 새로 만들면 모두 Body 에셋이 되므로 다시 실행함, 여러 번 실행해도 됨
        [MenuItem("Tools/Poker Defense/Apply Heading Font")]
        public static void ApplyHeadingFont()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }

            EditorSceneManager.SaveOpenScenes();
            TMP_FontAsset heading = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(StaticPath("Heading"));
            TMP_FontAsset card = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(StaticPath("Card"));
            var report = new StringBuilder("Heading font");
            foreach (string name in HeadingScenes)
            {
                var scene = EditorSceneManager.OpenScene($"Assets/_Project/Scenes/{name}.unity");
                int count = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        // 이미 맞는 글꼴이면 타이틀 전용 머티리얼이 있을 수 있어 건드리지 않음
                        TMP_FontAsset target = text.name == CardRankName ? card : heading;
                        if (text.font == target || text.fontSize < HeadingMinSize || Array.IndexOf(HeadingNames, text.name) < 0)
                        {
                            continue;
                        }
                        text.font = target;
                        text.fontSharedMaterial = target.material;
                        EditorUtility.SetDirty(text);
                        count++;
                    }
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.Append($"\n{name}: {count}");
            }
            Debug.Log(report.ToString());
        }

        // 출력할 수 있는 ASCII 전부와, 문구 파일에 나오는 ASCII 밖의 글자
        // 스크립트는 주석을 빼고 문자열·문자 리터럴 안만 봄
        // 말줄임표는 문구에 없어도 TMP가 넘친 글자를 줄일 때 넣음
        static string CollectCharacters()
        {
            var set = new SortedSet<char> { '…' };
            for (char c = ' '; c <= '~'; c++)
            {
                set.Add(c);
            }

            foreach (string folder in SourceFolders)
            {
                foreach (string path in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                {
                    string extension = Path.GetExtension(path);
                    if (extension == ".cs")
                    {
                        if (path.Replace('\\', '/').Contains("/Tests/"))
                        {
                            continue;
                        }
                        foreach (string line in File.ReadLines(path))
                        {
                            string trimmed = line.TrimStart();
                            if (trimmed.StartsWith("//") || trimmed.StartsWith("*") || trimmed.StartsWith("/*"))
                            {
                                continue;
                            }
                            foreach (Match match in Literal.Matches(line))
                            {
                                AddNonAscii(set, match.Value);
                            }
                        }
                    }
                    else if (extension == ".unity" || extension == ".prefab" || extension == ".asset")
                    {
                        AddNonAscii(set, File.ReadAllText(path));
                    }
                }
            }

            // 문자열 표의 ja 칸을 뺀 나머지 (키·한국어·영어)
            foreach (List<string> row in Loc.ParseCsv(File.ReadAllText(StringTable)))
            {
                for (int i = 0; i < row.Count; i++)
                {
                    if (i != JaColumn)
                    {
                        AddNonAscii(set, row[i]);
                    }
                }
            }
            return new string(set.ToArray());
        }

        // 문자열 표 ja 칸의 ASCII 밖 글자
        static string CollectJapanese()
        {
            var set = new SortedSet<char>();
            foreach (List<string> row in Loc.ParseCsv(File.ReadAllText(StringTable)))
            {
                if (row.Count > JaColumn)
                {
                    AddNonAscii(set, row[JaColumn]);
                }
            }
            // 언어 버튼의 일본어 이름은 ja 칸이 아니라 ko 칸에 있음
            // 카드 무늬 ♠♣는 Pretendard에 없어 바로 다음 폴백인 일본어 에셋에 같이 구움
            foreach (char c in "日本語♠♣")
            {
                set.Add(c);
            }
            return new string(set.ToArray());
        }

        // 일본어 정적 에셋을 만들거나 다시 구움 (한국어 에셋과 같은 크기·여백·렌더 모드)
        static TMP_FontAsset BakeJapanese(string style, Font source, string characters, out string missing)
        {
            string path = Folder + $"{style} JP SDF.asset";
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (font == null)
            {
                font = TMP_FontAsset.CreateFontAsset(source, SamplingSize, Padding, GlyphRenderMode.SDFAA,
                    AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
                font.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(font, path);
                font.material.name = font.name + " Material";
                AssetDatabase.AddObjectToAsset(font.material, font);
                font.atlasTextures[0].name = font.name + " Atlas";
                AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            }

            font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            UseSource(font, source);
            font.ClearFontAssetData();
            font.TryAddCharacters(characters, out missing);
            font.atlasPopulationMode = AtlasPopulationMode.Static;

            // 아틀라스가 늘었으면 새 텍스처도 에셋 안에 넣음
            foreach (Texture2D texture in font.atlasTextures)
            {
                if (EditorUtility.IsPersistent(texture) == false)
                {
                    texture.name = font.name + " Atlas";
                    AssetDatabase.AddObjectToAsset(texture, font);
                }
                EditorUtility.SetDirty(texture);
            }
            RemoveUnusedTextures(font);
            EditorUtility.SetDirty(font);
            EditorUtility.SetDirty(font.material);
            return font;
        }

        static void AddNonAscii(SortedSet<char> set, string text)
        {
            text = Escape.Replace(text, m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
            foreach (char c in text)
            {
                if (c > '~' && char.IsControl(c) == false && char.IsSurrogate(c) == false)
                {
                    set.Add(c);
                }
            }
        }

        // 폴백용 동적 에셋을 비워서 돌려줌 (없으면 정적 에셋을 복사해 만듦)
        static TMP_FontAsset LoadOrCreateDynamic(string style, Font source)
        {
            string path = Folder + $"{style} SDF Dynamic.asset";
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) == null)
            {
                AssetDatabase.CopyAsset(StaticPath(style), path);
            }

            TMP_FontAsset dynamic = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            dynamic.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            UseSource(dynamic, source);
            dynamic.fallbackFontAssetTable = new List<TMP_FontAsset>();
            dynamic.ClearFontAssetData(true);
            RemoveUnusedTextures(dynamic);
            EditorUtility.SetDirty(dynamic);
            return dynamic;
        }

        // 기존 에셋을 그대로 고쳐 GUID·머티리얼 참조를 유지함
        static TMP_FontAsset BakeStatic(string style, Font source, string characters, TMP_FontAsset fallback, TMP_FontAsset japanese, out string missing)
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(StaticPath(style));

            // 글리프를 그리려면 원본 폰트 파일이 필요해 잠시 동적으로 돌림
            font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            UseSource(font, source);
            var serialized = new SerializedObject(font);
            serialized.FindProperty("m_AtlasWidth").intValue = AtlasSize;
            serialized.FindProperty("m_AtlasHeight").intValue = AtlasSize;
            serialized.FindProperty("m_AtlasPadding").intValue = Padding;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            font.ClearFontAssetData();
            font.TryAddCharacters(characters, out missing);
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            font.fallbackFontAssetTable = new List<TMP_FontAsset> { japanese, fallback };

            font.material.SetFloat(ShaderUtilities.ID_TextureWidth, AtlasSize);
            font.material.SetFloat(ShaderUtilities.ID_TextureHeight, AtlasSize);
            font.material.SetFloat(ShaderUtilities.ID_GradientScale, Padding + 1);
            RemoveUnusedTextures(font);

            EditorUtility.SetDirty(font);
            EditorUtility.SetDirty(font.material);
            foreach (Texture2D texture in font.atlasTextures)
            {
                EditorUtility.SetDirty(texture);
            }
            return font;
        }

        // 카드 숫자 에셋을 굽고 (처음이면 만듦) 나머지 글자는 Heading으로 넘김
        static TMP_FontAsset BakeCard(TMP_FontAsset heading, out string missing)
        {
            Font source = LoadSource(CardSource);
            string path = StaticPath("Card");
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (font == null)
            {
                font = TMP_FontAsset.CreateFontAsset(source, SamplingSize, Padding, GlyphRenderMode.SDFAA, CardAtlasSize, CardAtlasSize);
                font.name = "Card SDF";
                AssetDatabase.CreateAsset(font, path);
                font.atlasTextures[0].name = "Card SDF Atlas";
                font.material.name = "Card SDF Material";
                AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
                AssetDatabase.AddObjectToAsset(font.material, font);
            }

            font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            UseSource(font, source);
            font.ClearFontAssetData();
            font.TryAddCharacters(CardCharacters, out missing);
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            font.fallbackFontAssetTable = new List<TMP_FontAsset> { heading };
            RemoveUnusedTextures(font);

            EditorUtility.SetDirty(font);
            EditorUtility.SetDirty(font.material);
            foreach (Texture2D texture in font.atlasTextures)
            {
                EditorUtility.SetDirty(texture);
            }
            return font;
        }

        static string StaticPath(string style) => Folder + $"{style} SDF.asset";

        static Font LoadSource(string file) => AssetDatabase.LoadAssetAtPath<Font>(Folder + file);

        // TMP가 에디터에서만 쓰는 원본 글꼴 참조 (바꾸면 GUID와 동적 모드의 원본도 함께 바뀜)
        static readonly PropertyInfo SourceFontRef =
            typeof(TMP_FontAsset).GetProperty("SourceFont_EditorRef", BindingFlags.NonPublic | BindingFlags.Instance);

        // 에셋의 원본 글꼴 파일을 바꾸고 줄 높이 등 글꼴 정보를 새 파일에서 읽음 (동적 모드에서 불러야 함)
        static void UseSource(TMP_FontAsset font, Font source)
        {
            SourceFontRef.SetValue(font, source);
            FontAssetCreationSettings settings = font.creationSettings;
            settings.sourceFontFileGUID = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            settings.sourceFontFileName = source.name;
            font.creationSettings = settings;
            FontEngine.InitializeFontEngine();
            FontEngine.LoadFontFace(source, SamplingSize);
            font.faceInfo = FontEngine.GetFaceInfo();
        }

        // 일본어 에셋의 줄 위아래 높이를 본 글꼴과 같은 비율로 맞춤
        // Noto Sans JP는 줄이 Pretendard보다 높아, 높이가 빠듯한 글 칸에서 일본어 줄이 넘쳐 통째로 잘림
        static void MatchLineMetrics(TMP_FontAsset japanese, TMP_FontAsset main)
        {
            FaceInfo face = japanese.faceInfo;
            float scale = face.pointSize / main.faceInfo.pointSize;
            face.ascentLine = main.faceInfo.ascentLine * scale;
            face.descentLine = main.faceInfo.descentLine * scale;
            face.lineHeight = main.faceInfo.lineHeight * scale;
            japanese.faceInfo = face;
            EditorUtility.SetDirty(japanese);
        }

        // 아틀라스 목록에 없는 텍스처 서브에셋을 지움 (예전에 늘었다 남은 아틀라스)
        static void RemoveUnusedTextures(TMP_FontAsset font)
        {
            string path = AssetDatabase.GetAssetPath(font);
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Texture2D texture && Array.IndexOf(font.atlasTextures, texture) < 0)
                {
                    AssetDatabase.RemoveObjectFromAsset(texture);
                    UnityEngine.Object.DestroyImmediate(texture, true);
                }
            }
        }
    }
}
