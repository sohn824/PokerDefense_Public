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
        // 보스 등장 배너만 다시 설치하는 메뉴 (보스 체력 바는 CombatScreen이 적 머리 위에 그림)
        [MenuItem("Tools/Poker Defense/Install Boss HUD")]
        public static void InstallBossHudMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include).First(t => t.font != null).font;
            InstallBossHud();
            EditorSceneManager.SaveScene(game);
        }

        // RoundScreen 맨 위에 BossHud(등장 배너)를 새로 만듦
        static void InstallBossHud()
        {
            Transform roundScreen = GameObject.Find("Canvas/RoundScreen").transform;
            Transform previous = roundScreen.Find("BossHud");
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
            }

            RectTransform root = Rect("BossHud", roundScreen, Vector2.zero, Vector2.zero);
            Stretch(root);
            root.SetAsLastSibling();
            BossHud hud = root.gameObject.AddComponent<BossHud>();

            // 등장 배너 - 경기장 위쪽 가운데
            RectTransform banner = Rect("Banner", root, new Vector2(0f, 380f), new Vector2(900f, 230f));
            CanvasGroup bannerGroup = banner.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.blocksRaycasts = false;
            bannerGroup.interactable = false;
            banner.gameObject.AddComponent<CanvasRenderer>();
            ArenaPanelGraphic plate = banner.gameObject.AddComponent<ArenaPanelGraphic>();
            plate.Configure(new Color(0.04f, 0.02f, 0.02f, 0.92f), new Color(0.91f, 0.54f, 0.31f, 1f), true);
            plate.raycastTarget = false;
            TMP_Text wave = Label("Wave", banner, "", new Vector2(0f, 70f), new Vector2(840f, 44f), 30f);
            wave.color = UiStyle.TextMuted;
            TMP_Text bossName = Label("Name", banner, "", new Vector2(0f, 5f), new Vector2(840f, 90f), 76f);
            bossName.color = new Color(0.91f, 0.54f, 0.31f, 1f);
            bossName.enableAutoSizing = true;
            bossName.fontSizeMin = 40f;
            bossName.fontSizeMax = 76f;
            Label("Hint", banner, "처치하지 못하면 패배", new Vector2(0f, -70f), new Vector2(840f, 40f), 28f);

            Set(hud, "combat", UnityEngine.Object.FindAnyObjectByType<CombatController>());
            Set(hud, "banner", bannerGroup);
            Set(hud, "bannerWave", wave);
            Set(hud, "bannerName", bossName);
        }
    }
}
