using System;
using PokerDefense.Game;
using PokerDefense.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PokerDefense.Editor
{
    public static partial class GameLoopSetup
    {
        // 배치·전투 단계 정보판만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Install Phase Info Panel")]
        public static void InstallPhaseInfoPanelMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            InstallPhaseInfoPanel();
            EditorSceneManager.SaveScene(game);
        }

        // 라운드 화면의 손패 패널 바로 뒤에 정보판 루트(PhaseInfo)를 새로 만들고 참조를 연결함
        // 위치·크기와 안의 줄은 PhaseInfoPanel이 실행 중에 정함
        static void InstallPhaseInfoPanel()
        {
            Transform screen = GameObject.Find("Canvas/RoundScreen").transform;
            Transform previous = screen.Find("PhaseInfo");
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
            }

            RectTransform root = Rect("PhaseInfo", screen, Vector2.zero, Vector2.zero);
            root.SetSiblingIndex(screen.Find("HandPanel").GetSiblingIndex() + 1);
            PhaseInfoPanel panel = root.gameObject.AddComponent<PhaseInfoPanel>();
            Set(panel, "stage", UnityEngine.Object.FindAnyObjectByType<StageController>());
            Set(panel, "round", UnityEngine.Object.FindAnyObjectByType<RoundController>());
            Set(panel, "combat", UnityEngine.Object.FindAnyObjectByType<CombatController>());
            Set(panel, "flow", UnityEngine.Object.FindAnyObjectByType<GameFlowController>());
            Set(panel, "info", UnityEngine.Object.FindAnyObjectByType<UnitInfoCard>(FindObjectsInactive.Include));
            Set(panel, "opponent", UnityEngine.Object.FindAnyObjectByType<OpponentScreen>());
            Set(panel, "situationCard", screen.Find("SituationCard"));
            Set(panel, "bottomArea", screen.Find("BottomActionArea"));
            Set(panel, "template", screen.Find("SituationCard/UnitCard/Body").GetComponent<TMP_Text>());
        }
    }
}
