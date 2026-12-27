using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokerDefense.Game
{
    /**
     * GameSession
     *
     * 씬 전환·일시정지·배속 상태 관리 (메뉴 표현은 UI가 맡음)
     * 새 씬에 이전 시간 배율이나 오디오 정지가 남지 않게 한곳에서 복원함
     */
    public static class GameSession
    {
        public const string TitleScene = "Title";
        public const string GameScene = "Game";

        public static bool IsPaused { get; private set; }
        public static bool IsLoading { get; private set; }
        public static float Speed { get; private set; } = 1f;

        // 타이틀에서 이어하기를 골랐는지 (Game 씬의 RunSaver가 한 번 읽고 지움)
        static bool continueRequested;

        // 지금 Game 씬이 튜토리얼 판인지 (LoadTutorial로 켜고, 다른 씬을 열면 끔)
        // 튜토리얼 판은 이어하기 저장·플레이 기록·결과 제출·가이드 진행을 건드리지 않음
        public static bool IsTutorial { get; private set; }

        // 지금 Game 씬이 하우스 룰 판인지 (LoadHouseRules나 LoadMatch로 켜고, 이어하기는 저장에 적힌 값으로 되돌림)
        public static bool IsHouseRules { get; private set; }

        // 지금 Game 씬이 1:1 대전 판인지 (LoadMatch로 켜고, 다른 씬을 열면 끔)
        public static bool IsMatch { get; private set; }

        // 이어하기 저장, 플레이 기록, 결과 제출, 최고 기록을 남기는 판인지
        public static bool IsRecorded => IsTutorial == false && IsMatch == false;

        // 플레이를 시작할 때마다 static 멤버를 초기값으로 되돌림 (도메인 리로드를 꺼도 이전 플레이 값이 남지 않게)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            IsLoading = false;
            Speed = 1f;
            continueRequested = false;
            IsTutorial = false;
            IsHouseRules = false;
            IsMatch = false;
            SetPaused(false);
        }

        // 저장한 Run을 이어서 하도록 표시하고 Game 씬을 엶
        public static void LoadContinue()
        {
            continueRequested = true;
            Load(GameScene);
        }

        // 튜토리얼 판으로 Game 씬을 엶
        public static void LoadTutorial()
        {
            Load(GameScene, true);
        }

        // 하우스 룰 판으로 Game 씬을 엶
        public static void LoadHouseRules()
        {
            Load(GameScene, false, true);
        }

        // 대전 판으로 Game 씬을 엶 (호출부는 MatchSession)
        public static void LoadMatch(bool houseRules)
        {
            Load(GameScene, false, houseRules, true);
        }

        // 이어하기 - 저장한 판의 모드로 되돌림 (호출부는 RunSaver)
        public static void RestoreHouseRules(bool houseRules)
        {
            IsHouseRules = houseRules;
        }

        // 이어하기 요청을 읽고 지움 (한 번만 true)
        public static bool ConsumeContinueRequest()
        {
            bool requested = continueRequested;
            continueRequested = false;
            return requested;
        }

        // 대전은 서버와 상대가 기다려 주지 않으므로 창을 열어도 멈추지 않고, 끝난 뒤에만 멈춤
        public static void SetPaused(bool paused)
        {
            paused = IsMatch ? MatchSession.IsEnded : paused;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : Speed;
            AudioListener.pause = paused;
        }

        // 배속 토글이 호출함, 일시정지 중에는 실제 timeScale에 반영하지 않고 값만 기억해 둠
        public static void SetSpeed(float speed)
        {
            Speed = speed;

            if (IsPaused == false)
            {
                Time.timeScale = Speed;
            }
        }

        public static void Load(string scene)
        {
            Load(scene, false);
        }

        static void Load(string scene, bool tutorial, bool houseRules = false, bool match = false)
        {
            if (IsLoading)
            {
                return;
            }

            IsLoading = true;
            IsTutorial = tutorial;
            IsHouseRules = houseRules;
            IsMatch = match;
            Speed = 1f;
            SetPaused(false);
            SceneManager.sceneLoaded += OnLoaded;
            try
            {
                SceneManager.LoadSceneAsync(scene);
            }
            catch
            {
                SceneManager.sceneLoaded -= OnLoaded;
                IsLoading = false;
                throw;
            }
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnLoaded;
            IsLoading = false;
        }
    }
}
