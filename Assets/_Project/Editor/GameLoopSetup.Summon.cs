using System;
using System.Linq;
using PokerDefense.Game;
using PokerDefense.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.Editor
{
    public static partial class GameLoopSetup
    {
        // 소환 컷인만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Update Summon Cut In")]
        public static void UpdateSummonCutIn()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            var game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include).First(t => t.font != null).font;
            InstallSummonCutIn();
            EditorSceneManager.SaveScene(game);
        }

        // 기존 SummonCanvas를 지우고, 원화·이름 배너·효과를 새로 만들어 연결
        static void InstallSummonCutIn()
        {
            SummonVisualTable visuals = LoadSummonVisuals();
            HandUnitTable unitTable = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            GameObject previous = GameObject.Find("SummonCanvas");
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(previous);
            }

            RectTransform root = Rect("SummonCanvas", null, Vector2.zero, Vector2.zero);
            Canvas canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120; // 안내창(150)·메뉴(200)보다 아래
            CanvasScaler scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            root.gameObject.AddComponent<GraphicRaycaster>();
            SummonCutIn screen = root.gameObject.AddComponent<SummonCutIn>();

            RectTransform panel = Rect("CutIn", root, Vector2.zero, Vector2.zero);
            Stretch(panel);
            CanvasGroup group = panel.gameObject.AddComponent<CanvasGroup>();
            Image scrim = panel.gameObject.AddComponent<Image>();
            // 아래 손패·버튼 글자가 비쳐 보이지 않을 만큼 어둡게 덮음
            scrim.color = new Color(0.015f, 0.008f, 0.012f, 0.985f);
            Button dismiss = panel.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;

            RectTransform safe = Rect("SafeArea", panel, Vector2.zero, Vector2.zero);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            RectTransform stage = Rect("Stage", safe, Vector2.zero, new Vector2(1000f, 1500f));
            // SafeArea 안에 2:3 영역을 잡음
            stage.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            stage.GetComponent<AspectRatioFitter>().aspectRatio = 2f / 3f;
            RectTransform layout = Rect("Layout", stage, Vector2.zero, new Vector2(1000f, 1500f));
            // 아래 UI는 1000×1500 기준으로 배치하고, 영역 크기에 맞춰 함께 줄이거나 키움
            layout.gameObject.AddComponent<SummonLayoutFitter>();

            RectTransform glow = Rect("GoldBurst", layout, new Vector2(0f, 170f), new Vector2(1250f, 1250f));
            glow.gameObject.AddComponent<CanvasRenderer>();
            SummonBurstGraphic burst = glow.gameObject.AddComponent<SummonBurstGraphic>();
            burst.raycastTarget = false;
            RectTransform portrait = Rect("Portrait", layout, new Vector2(0f, 60f), new Vector2(720f, 1300f));
            Image art = portrait.gameObject.AddComponent<Image>();
            art.preserveAspect = true;
            art.raycastTarget = false;
            // 원화가 이미지 끝에서 잘려 있어도 아래 경계가 보이지 않게 흐림
            portrait.gameObject.AddComponent<SummonPortraitFade>();

            RectTransform banner = Rect("Nameplate", layout, new Vector2(0f, -350f), new Vector2(900f, 220f));
            banner.gameObject.AddComponent<CanvasRenderer>();
            banner.gameObject.AddComponent<ArenaPanelGraphic>().Configure(new Color(0.025f, 0.02f, 0.02f, 0.97f), UiStyle.TitleGold, true);
            Set(screen, "categoryLabel", Label("Category", banner, "", new Vector2(0f, 65f), new Vector2(840f, 40f), 25f));
            TMP_Text nameLabel = Label("Name", banner, "", Vector2.zero, new Vector2(840f, 85f), 64f);
            nameLabel.enableAutoSizing = true;
            nameLabel.fontSizeMin = 32f;
            nameLabel.fontSizeMax = 64f;
            Set(screen, "nameLabel", nameLabel);
            TMP_Text subtitle = Label("Subtitle", banner, "", new Vector2(0f, -68f), new Vector2(840f, 40f), 27f);
            subtitle.color = UiStyle.TextMuted;
            Set(screen, "subtitleLabel", subtitle);
            // 이름판 바로 아래 - 화면 하단 버튼과 겹치지 않는 자리
            Label("DismissHint", layout, "탭하여 계속", new Vector2(0f, -505f), new Vector2(600f, 45f), 25f).color = UiStyle.TextMuted;

            RectTransform flashRect = Rect("Flash", panel, Vector2.zero, Vector2.zero);
            Stretch(flashRect);
            Image flash = flashRect.gameObject.AddComponent<Image>();
            flash.raycastTarget = false;
            flash.color = Color.clear;
            Set(screen, "round", UnityEngine.Object.FindAnyObjectByType<RoundController>());
            Set(screen, "unitTable", unitTable);
            Set(screen, "placement", UnityEngine.Object.FindAnyObjectByType<PlacementController>());
            Set(screen, "visuals", visuals);
            Set(screen, "portraitImage", art);
            Set(screen, "nameplate", banner.GetComponent<ArenaPanelGraphic>());
            Set(screen, "panel", panel.gameObject);
            Set(screen, "group", group);
            Set(screen, "portrait", portrait);
            Set(screen, "banner", banner);
            Set(screen, "flash", flash);
            Set(screen, "burst", burst);
            Set(screen, "dismiss", dismiss);
            panel.gameObject.SetActive(false);
        }

        // 처음 설치할 때만 스카우트를 등록하고, 이후에는 편집한 표를 그대로 씀
        static SummonVisualTable LoadSummonVisuals()
        {
            const string path = "Assets/_Project/Data/SummonVisualTable.asset";
            SummonVisualTable table = AssetDatabase.LoadAssetAtPath<SummonVisualTable>(path);
            if (table != null)
            {
                return table;
            }

            table = ScriptableObject.CreateInstance<SummonVisualTable>();
            SerializedObject so = new SerializedObject(table);
            SerializedProperty entries = so.FindProperty("entries");
            entries.arraySize = 1;
            SerializedProperty entry = entries.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("unit").objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Project/Data/Units/Unit_Scout.asset");
            entry.FindPropertyRelative("portrait").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Units/Scout/HighCard_Scout_Summon.png");
            entry.FindPropertyRelative("displayName").stringValue = "스카우트";
            entry.FindPropertyRelative("subtitle").stringValue = "전장에 합류합니다";
            entry.FindPropertyRelative("accent").colorValue = new Color(1f, 0.8f, 0.37f, 1f);
            entry.FindPropertyRelative("portraitOffset").vector2Value = new Vector2(0f, 60f);
            entry.FindPropertyRelative("portraitScale").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(table, path);
            return table;
        }
    }
}
