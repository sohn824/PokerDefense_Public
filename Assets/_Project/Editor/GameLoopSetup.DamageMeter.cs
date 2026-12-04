using System;
using System.Linq;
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
        // 직전 전투 딜미터를 다시 여는 버튼만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Install Damage Meter Button")]
        public static void InstallDamageMeterButtonMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }

            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include).First(t => t.font != null).font;
            InstallDamageMeterButton();
            EditorSceneManager.SaveScene(game);
        }

        // 오른쪽 위 메뉴 버튼 바로 아래에 "딜미터" 버튼(DamageMeterButtonCanvas)을 새로 만들어 RoundRecap에 연결함
        // 왼쪽의 족보·조합 버튼과 마주 보는 자리, 같은 크기·같은 순서(50)
        static void InstallDamageMeterButton()
        {
            GameObject previous = GameObject.Find("DamageMeterButtonCanvas");
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(previous);
            }

            // 예전에 손패 위 상황 카드에 있던 직전 전투 줄은 버튼으로 옮겼으므로 지움
            GameObject oldLine = GameObject.Find("Canvas/RoundScreen/SituationCard/RecapLabel");
            if (oldLine != null)
            {
                UnityEngine.Object.DestroyImmediate(oldLine);
            }

            RectTransform root = OverlayCanvas("DamageMeterButtonCanvas", 50);
            RectTransform safe = Rect("SafeArea", root, Vector2.zero, Vector2.zero);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            Button button = Button("DamageMeterButton", safe, "딜미터", 0f, UiStyle.ButtonSecondary);
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-95f, -385f);
            rect.sizeDelta = new Vector2(160f, 100f);

            RoundRecap recap = UnityEngine.Object.FindAnyObjectByType<RoundRecap>(FindObjectsInactive.Include);
            Set(recap, "breakScreen", UnityEngine.Object.FindAnyObjectByType<RoundBreakScreen>(FindObjectsInactive.Include));
            Set(recap, "button", button);
        }
    }
}
