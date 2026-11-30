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
        // 유닛 정보 카드만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Install Unit Info Card")]
        public static void InstallUnitInfoCardMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include).First(t => t.font != null).font;
            InstallUnitInfoCard();
            EditorSceneManager.SaveScene(game);
        }

        // 상황 카드(SituationCard) 맨 아래에 정보 카드를 새로 만들고 BoardScreen·ActionBarController에 연결
        // 상황 카드는 세로 레이아웃이라 카드 높이만큼 늘어남
        static void InstallUnitInfoCard()
        {
            Transform situation = GameObject.Find("Canvas/RoundScreen/SituationCard").transform;
            Transform previous = situation.Find("UnitCard");
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
            }

            // 교체 단계에서 아래 손패 패널과 겹치지 않는 높이
            const float height = 128f;
            const float portraitSize = 120f;

            RectTransform card = Rect("UnitCard", situation, Vector2.zero, new Vector2(0f, height));
            card.SetAsLastSibling();
            LayoutElement layout = card.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = height;
            layout.preferredHeight = height;
            UnitInfoCard info = card.gameObject.AddComponent<UnitInfoCard>();

            // 왼쪽 초상화 - 테두리 판 안에 원화의 얼굴 부분을 그림
            RectTransform frame = Rect("PortraitFrame", card, new Vector2(portraitSize * 0.5f, 0f), new Vector2(portraitSize, portraitSize));
            frame.anchorMin = frame.anchorMax = new Vector2(0f, 0.5f);
            Image border = frame.gameObject.AddComponent<Image>();
            border.color = UiStyle.Border;
            border.raycastTarget = false;
            RectTransform face = Rect("Portrait", frame, Vector2.zero, Vector2.zero);
            Stretch(face);
            face.offsetMin = new Vector2(3f, 3f);
            face.offsetMax = new Vector2(-3f, -3f);
            RawImage portrait = face.gameObject.AddComponent<RawImage>();
            portrait.raycastTarget = false;

            // 오른쪽 글자 - 위에 이름 줄, 아래에 능력치·안내 두 줄
            float left = portraitSize + 20f;
            TMP_Text nameLabel = Label("Name", card, "", Vector2.zero, Vector2.zero, 36f);
            Anchor(nameLabel.rectTransform, left, 0f, 48f);
            nameLabel.alignment = TextAlignmentOptions.MidlineLeft;
            nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;
            TMP_Text bodyLabel = Label("Body", card, "", Vector2.zero, Vector2.zero, 26f);
            Anchor(bodyLabel.rectTransform, left, 52f, height - 52f);
            bodyLabel.alignment = TextAlignmentOptions.TopLeft;
            bodyLabel.color = UiStyle.TextBody;

            Set(info, "visuals", AssetDatabase.LoadAssetAtPath<SummonVisualTable>("Assets/_Project/Data/SummonVisualTable.asset"));
            Set(info, "units", AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset"));
            Set(info, "portrait", portrait);
            Set(info, "nameLabel", nameLabel);
            Set(info, "bodyLabel", bodyLabel);
            Set(UnityEngine.Object.FindAnyObjectByType<BoardScreen>(FindObjectsInactive.Include), "unitCard", info);
            Set(UnityEngine.Object.FindAnyObjectByType<ActionBarController>(FindObjectsInactive.Include), "unitCard", card.gameObject);

            // 예전에 상황 카드를 탭해 수치를 펼치던 버튼 (정보 카드가 수치를 늘 보여줘서 쓰지 않음)
            Button oldToggle = situation.Find("DetailPlate")?.GetComponent<Button>();
            if (oldToggle != null)
            {
                UnityEngine.Object.DestroyImmediate(oldToggle);
            }
            card.gameObject.SetActive(false);
        }

        // 카드 왼쪽 left만큼 비우고 위에서 top 아래에 height 높이로 가로로 꽉 차게 둠
        static void Anchor(RectTransform rt, float left, float top, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -top - height);
            rt.offsetMax = new Vector2(0f, -top);
        }
    }
}
