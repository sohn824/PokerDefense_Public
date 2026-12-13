using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokerDefense.UI
{
    /**
     * TutorialOffer
     *
     * 앱을 실행해 타이틀에 처음 들어왔을 때 튜토리얼을 할지 묻고, 튜토리얼 판의 Game 씬에 진행기를 붙이는 클래스
     * 튜토리얼을 끝내거나 건너뛰기를 고르면(Answered) 다시 묻지 않음
     * 씬을 고치지 않도록 씬이 열릴 때(sceneLoaded) 코드로 창과 진행기를 만듦
     * sceneLoaded는 새 씬의 Awake 뒤, Start 전에 오므로 진행기가 첫 라운드 덱을 먼저 정할 수 있음
     */
    public static class TutorialOffer
    {
        const string AnsweredKey = "PokerDefense.Tutorial.Answered";
        const int CanvasOrder = 300;

        // 이번 실행에서 이미 물었는지
        static bool offered;

        // 튜토리얼을 끝냈거나 건너뛰기를 골랐는지
        public static bool Answered => PlayerPrefs.GetInt(AnsweredKey, 0) == 1;

        public static void MarkAnswered()
        {
            PlayerPrefs.SetInt(AnsweredKey, 1);
            PlayerPrefs.Save();
        }

        // 플레이를 시작할 때마다 static 값을 되돌리고 씬 열림을 구독함 (도메인 리로드를 꺼도 이전 플레이 값이 남지 않게)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            offered = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == GameSession.GameScene && GameSession.IsTutorial)
            {
                new GameObject("TutorialDirector").AddComponent<TutorialDirector>();
            }
            else if (scene.name == GameSession.TitleScene && offered == false && Answered == false)
            {
                offered = true;
                Show();
            }
        }

        static void Show()
        {
            TMP_FontAsset font = TutorialUi.FindFont();
            RectTransform canvas = TutorialUi.CreateCanvas("TutorialOfferCanvas", CanvasOrder);
            TutorialUi.Fill(canvas, "Dim", TutorialUi.DimColor, true);

            Transform box = TutorialUi.Panel(canvas, "Box", Vector2.zero, new Vector2(900f, 620f), TutorialUi.PlateColor).transform;
            TextMeshProUGUI title = TutorialUi.Label(box, "Title", font, 56f, 40f);
            title.alignment = TextAlignmentOptions.Top;
            title.color = TutorialUi.GoldText;
            title.text = "튜토리얼을 해 볼까요?";

            TextMeshProUGUI body = TutorialUi.Label(box, "Body", font, 38f, 60f);
            body.rectTransform.offsetMax = new Vector2(-60f, -140f);
            body.rectTransform.offsetMin = new Vector2(60f, 170f);
            body.text = "정해진 손패로 6웨이브를 진행하며\n족보·교체·배치·합치기·조합·조커를\n차례로 배웁니다.\n<size=30><color=#9AA4B0>진행 중인 저장 데이터와 기록에는 영향이 없습니다.</color></size>";

            GameObject root = canvas.gameObject;
            TutorialUi.Button(box, "Start", new Vector2(-200f, -220f), new Vector2(360f, 120f), font, "튜토리얼 시작", true, () =>
            {
                Object.Destroy(root);
                GameSession.LoadTutorial();
            });
            TutorialUi.Button(box, "Skip", new Vector2(200f, -220f), new Vector2(360f, 120f), font, "건너뛰기", false, () =>
            {
                MarkAnswered();
                Object.Destroy(root);
            });
        }
    }
}
