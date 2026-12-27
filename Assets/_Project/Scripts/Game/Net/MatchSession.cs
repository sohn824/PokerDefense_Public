using System;
using System.IO;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * MatchSession - 씬이 바뀌어도 대전 서버와의 접속을 이어 가는 컴포넌트
     *
     * 대전 창을 처음 열 때 만들어져 게임을 끌 때까지 남음
     * MatchClient를 프레임마다 돌리고, 대전의 시작과 끝에 맞춰 씬을 바꿈
     *   상대를 찾으면 이름을 잠깐 보여 준 뒤 대전 판으로 Game 씬을 엶
     *   대전이 끝나거나 다시 접속하지 못하면 결과를 보관하고, 결과 화면(MatchResultScreen)이 타이틀로 보냄
     *   끊긴 사이에 타이틀로 나갔으면 다시 이어졌을 때 항복함
     */
    public sealed class MatchSession : MonoBehaviour
    {
        const string Host = "127.0.0.1";  // 대전 서버 주소
        const int Port = 7778;

        // 상대 이름을 보여 주는 시간 (첫 웨이브의 준비 시간이 5초 더 길어 손해 보지 않음)
        const double FoundSeconds = 1.5;

        // 한 PC에서 게임을 둘 띄울 때 계정을 나누는 실행 인자, 뒤에 파일 이름을 씀 (예: -matchAccount 2)
        const string AccountArgument = "-matchAccount";

        static MatchSession instance;

        MatchClient client;
        double foundAt = -1;  // 상대를 찾은 시각, 대전 중이 아니면 -1
        bool entered;         // 이번 대전으로 Game 씬을 열었는지
        bool surrendered;     // 이번 대전에서 나가 항복을 보냈는지
        bool ended;           // Game 씬을 연 대전이 끝났는지
        MatchResult result;
        string opponentName;
        bool rematchRequested;

        // 대전 창을 연 적이 없으면 null
        public static MatchClient Client => instance != null ? instance.client : null;

        // MatchClient에 넘기는 시계 (일시정지와 배속의 영향을 받지 않음)
        public static double Now => Time.realtimeSinceStartupAsDouble;

        // 지금 대전 판이 끝나 결과 화면을 보여 줄 때인지
        public static bool IsEnded => GameSession.IsMatch && instance != null && instance.ended;

        // 끝난 대전의 결과 (끊긴 사이에 끝나 모르면 null)
        public static MatchResult Result => instance.result;
        public static string OpponentName => instance.opponentName;

        // 나온 대전이 서버에서 끝나기를 기다리는 중인지
        public static bool IsLeaving => instance != null && instance.entered && GameSession.IsMatch == false;

        // 도메인 리로드를 꺼도 이전 플레이 값이 남지 않게 함
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            instance = null;
        }

        // Open - 접속하지 않았으면 접속함
        public static MatchClient Open()
        {
            if (instance == null)
            {
                GameObject holder = new GameObject(nameof(MatchSession));
                DontDestroyOnLoad(holder);
                instance = holder.AddComponent<MatchSession>();
            }

            instance.client.Connect(Now);
            return instance.client;
        }

        // Rematch - 타이틀로 돌아가 대전 창을 열고 곧바로 상대를 찾음
        public static void Rematch()
        {
            instance.rematchRequested = true;
            GameSession.Load(GameSession.TitleScene);
        }

        // 다시 대전하기로 타이틀에 왔는지
        public static bool IsRematchRequested => instance != null && instance.rematchRequested;

        // 다시 대전 요청을 읽고 지움 (한 번만 true)
        public static bool ConsumeRematch()
        {
            bool requested = IsRematchRequested;
            instance.rematchRequested = false;
            return requested;
        }

        void Awake()
        {
            client = new MatchClient(Host, Port, new MatchAccountFile(AccountPath()));
            client.MatchEnded += OnMatchEnded;
        }

        static string AccountPath()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, AccountArgument);
            string name = index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : "account";
            return Path.Combine(Application.persistentDataPath, "MatchAccount", name);
        }

        void OnDestroy()
        {
            client.Dispose();
        }

        // Game 씬을 열기 전에 끝난 대전은 대전 창이 그대로 받음
        void OnMatchEnded(MatchResult matchResult)
        {
            ended = entered;
            result = matchResult;
        }

        void Update()
        {
            client.Update(Now);
            if (GameSession.IsLoading)
            {
                return;
            }

            if (client.State != MatchClientState.Playing && client.State != MatchClientState.Reconnecting)
            {
                foundAt = -1;
                entered = false;
                surrendered = false;
                return;
            }

            if (foundAt < 0)
            {
                foundAt = Now;
            }

            if (entered == false && Now - foundAt >= FoundSeconds && client.Wave != null)
            {
                entered = true;
                ended = false;
                opponentName = client.Opponent.OpponentName;
                GameSession.LoadMatch(client.Opponent.Mode == MatchMode.HouseRules);
            }
            else if (IsLeaving && surrendered == false && client.State == MatchClientState.Playing)
            {
                surrendered = true;
                client.Surrender();
            }
        }
    }
}
