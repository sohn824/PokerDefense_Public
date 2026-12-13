using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * GuideProgress
     *
     * 처음 몇 Run 동안만 보여 주는 조작 안내(버튼 깜빡임·칸 문구)의 진행 상태 (PlayerPrefs에 저장)
     * 끝난 Run 수가 LearningRuns보다 적으면 안내를 보여 줌
     * 튜토리얼 판에서는 끝난 Run 수와 관계없이 보여 줌
     */
    public static class GuideProgress
    {
        const string FinishedRunsKey = "PokerDefense.Guide.FinishedRuns";
        const int LearningRuns = 3;

        public static bool IsLearning => GameSession.IsTutorial || PlayerPrefs.GetInt(FinishedRunsKey, 0) < LearningRuns;

        // Run이 끝날 때 한 번 호출
        public static void FinishRun()
        {
            PlayerPrefs.SetInt(FinishedRunsKey, PlayerPrefs.GetInt(FinishedRunsKey, 0) + 1);
            PlayerPrefs.Save();
        }
    }
}
