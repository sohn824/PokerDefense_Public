using PokerDefense.Game;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * RoundRecap
     *
     * 교체·배치 단계에 직전 전투의 "딜미터" 버튼을 보여주는 클래스 (전투 중이면 숨김)
     * 직전 전투가 없는 1라운드에 누르면 아직 기록이 없다는 안내 창을 띄움
     * 누르면 라운드 결과 화면(RoundBreakScreen)을 다시 열어 남은 적·조커·유닛별 피해(딜미터) 전체를 보여줌
     * GameFlowController.LastRound를 읽어 표시함
     */
    public sealed class RoundRecap : MonoBehaviour
    {
        [SerializeField] GameFlowController flow;
        [SerializeField] CombatController combat;
        [SerializeField] RoundBreakScreen breakScreen;

        [Tooltip("메뉴 버튼 아래의 딜미터 버튼")]
        [SerializeField] Button button;

        void Awake()
        {
            button.onClick.AddListener(Open);
        }

        void Open()
        {
            if (flow.LastRound.HasValue)
            {
                breakScreen.ShowReview(flow.LastRound.Value);
            }
            else
            {
                breakScreen.ShowNoRecord();
            }
        }

        void Update()
        {
            bool show = combat.IsFighting == false
                        && flow.IsFinished == false;

            if (button.gameObject.activeSelf != show)
            {
                button.gameObject.SetActive(show);
            }
        }
    }
}
