using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;

namespace PokerDefense.Tests
{
    /**
     * MatchClientTests - 로그인, 재접속, 끊김 처리를 검사하는 클래스
     *
     * 실제 소켓으로 이 PC 안의 가짜 서버에 접속함, 서버는 테스트가 시키는 대로만 답함
     * 시계는 테스트가 직접 움직이므로 15초, 45초를 실제로 기다리지 않음
     */
    public class MatchClientTests
    {
        const string LoginOk = "0302" + "00" + "0141" + "000003e8" + "04" + "000003e8" + "04" + "0000000000000000" + "00";
        const string LoginInMatch = "0302" + "00" + "0141" + "000003e8" + "04" + "000003e8" + "04" + "0000000000000001" + "00";
        const string Found = "0306" + "0000000000000001" + "00" + "0142" + "000003e8" + "04";
        const string Deal = "00007530" + "0000ea60" + "00010203040506070809";
        const string OpponentAlive = "0314" + "14" + "00" + "00" + "01" + "00" + "0000000000000000";

        const string NoHouse = "00" + "00";  // MatchState 끝의 하우스 룰 값

        string directory;
        TcpListener listener;
        Socket server;
        MatchClient client;
        double now;
        List<string> events;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "match_client_test_" + Guid.NewGuid().ToString("N"));
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            now = 100;
            events = new List<string>();
            client = new MatchClient("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port,
                new MatchAccountFile(Path.Combine(directory, "account")));
            client.WaveStarted += () => events.Add("wave" + client.Wave.Wave);
            client.HandConfirmed += confirmed => events.Add(confirmed.Automatic ? "auto" : "confirmed");
            client.HandRevealed += _ => events.Add("reveal");
            client.OpponentActed += action => events.Add("action" + action.Sequence);
            client.CombatStarted += () => events.Add("combat");
            client.HouseOffered += () => events.Add("offer" + client.HouseOffer.Wave);
            client.HouseRevealed += turn => events.Add($"card{turn.Card},{turn.OpponentCard}");
            client.MatchEnded += result => events.Add(result == null ? "lost" : result.Outcome.ToString());
        }

        [TearDown]
        public void TearDown()
        {
            client.Dispose();
            server?.Close();
            server = null;
            listener.Stop();
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }

        // 조건이 될 때까지 클라이언트를 돌림 (통신은 Worker 스레드에서 하므로 잠깐씩 기다려야 함)
        void Until(Func<bool> condition, string what)
        {
            for (int i = 0; i < 3000; i++)
            {
                client.Update(now);
                if (condition())
                {
                    return;
                }

                Thread.Sleep(1);
            }

            Assert.Fail("3초 안에 되지 않음: " + what);
        }

        void Accept()
        {
            server?.Close();
            Until(() => listener.Pending(), "접속");
            server = listener.AcceptSocket();
            server.ReceiveTimeout = 3000;
        }

        void Reply(params string[] messages)
        {
            foreach (string hex in messages)
            {
                byte[] payload = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
                server.Send(RunProtocol.Frame(payload));
            }
        }

        // 클라이언트가 보낸 메시지 하나 (바이트를 16진수로)
        string Next()
        {
            byte[] Read(int count)
            {
                byte[] bytes = new byte[count];
                for (int read = 0; read < count;)
                {
                    read += server.Receive(bytes, read, count - read, SocketFlags.None);
                }

                return bytes;
            }

            return string.Concat(Read(Read(4)[3]).Select(value => value.ToString("x2")));
        }

        void Login(string result)
        {
            client.Connect(now);
            Accept();
            StringAssert.StartsWith("0301", Next());
            Reply(result);
        }

        // 1웨이브가 시작된 데까지 진행함
        void StartMatch()
        {
            Login(LoginOk);
            Until(() => client.State == MatchClientState.Idle, "로그인");
            client.JoinQueue(MatchMode.Classic);
            Assert.AreEqual("0303" + "00", Next());
            Reply(Found, "030b" + "01" + Deal, OpponentAlive);
            Until(() => client.OpponentState != null, "웨이브 시작");
            Assert.AreEqual(MatchClientState.Playing, client.State);
            Assert.AreEqual("0315" + "0000000000000001" + "0000", Next(), "대전을 받았다고 알림");
        }

        void Reconnect(string matchState, params string[] rest)
        {
            Accept();
            StringAssert.StartsWith("0301", Next());
            Reply(LoginInMatch);
            Until(() => server.Available > 0, "MatchResume");
            StringAssert.StartsWith("0315" + "0000000000000001", Next());
            Reply(matchState);
            Reply(rest);
            Until(() => client.State == MatchClientState.Playing, "대전으로 돌아옴");
        }

        [Test]
        public void 처음_받은_계정을_저장해_다음에도_쓴다()
        {
            string token = string.Concat(Enumerable.Repeat("ab", 32));
            Login(LoginOk.Substring(0, LoginOk.Length - 2) + "20" + token);
            Until(() => client.State == MatchClientState.Idle, "로그인");
            Assert.AreEqual(("A", 1000u), (client.Name, client.Rp));

            client.Disconnect();
            client.Connect(now);
            Accept();
            StringAssert.EndsWith("20" + token, Next());

            // 서버에 없는 계정이면 멋대로 새로 만들지 않고 알림, 새로 시작하기를 고르면 토큰 없이 접속함
            Reply("0302" + "01" + "00" + "00000000" + "00" + "00000000" + "00" + "0000000000000000" + "00");
            Until(() => client.State == MatchClientState.Offline, "거절");
            Assert.AreEqual(MatchClientError.UnknownAccount, client.Error);
            client.UseNewAccount();
            client.Connect(now);
            Accept();
            StringAssert.EndsWith("00", Next());
        }

        [Test]
        public void 읽을_수_없는_계정_파일은_덮어쓰지_않는다()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "account");
            File.WriteAllBytes(path, new byte[5]);
            client.Connect(now);
            Assert.AreEqual((MatchClientState.Offline, MatchClientError.AccountFile), (client.State, client.Error));
            Assert.AreEqual(5, new FileInfo(path).Length);
        }

        [Test]
        public void 기억하지_못하는_대전은_항복하고_대기할_수_있게_된다()
        {
            Login(LoginInMatch);
            Until(() => server.Available > 0, "항복");
            Assert.AreEqual("0307", Next());
            Assert.AreEqual(MatchClientState.Connecting, client.State);
            Reply("0308" + "0000000000000001" + "00" + "03" + "000003e8" + "000003d0" + "04" + "04");

            // 어느 규칙의 대전이었는지 모르므로 다시 로그인해 바뀐 RP를 받음
            Login(LoginOk.Replace("000003e8" + "04" + "0000000000000000", "000003d0" + "04" + "0000000000000000"));
            Until(() => client.State == MatchClientState.Idle, "정리");
            CollectionAssert.IsEmpty(events);
            Assert.AreEqual((1000u, 976u), (client.RpOf(MatchMode.Classic), client.RpOf(MatchMode.HouseRules)));
        }

        [Test]
        public void 끊긴_동안_한_일을_순서대로_다시_보내고_같은_일을_두_번_알리지_않는다()
        {
            StartMatch();
            client.SendAction(0, MatchActionType.Retire, 2);
            Assert.AreEqual("030f" + "01" + "0000" + "0000" + "07" + "02" + "00", Next());
            server.Close();
            Until(() => client.State == MatchClientState.Reconnecting, "끊김");

            client.SendAction(0, MatchActionType.Retire, 3);
            client.ConfirmHand(new[] { 4, 0 }, MatchHand.NoJoker, HandCategory.OnePair);
            client.SendAction(0, MatchActionType.Place, 5);
            client.SendReady();

            // 서버는 첫 조작만 받았고, 그 사이 상대는 확정했음
            string preparing = "0316" + "0000000000000001" + "00" + "000007d0" + "14" + "0001" + "00" + "00" + "00" + "01" + Deal + NoHouse;
            Reconnect(preparing, "0314" + "14" + "01" + "00" + "01" + "00" + "0000000000000000");
            Assert.AreEqual("030f" + "01" + "0001" + "0000" + "07" + "03" + "00", Next());
            Assert.AreEqual("030f" + "01" + "0002" + "0000" + "00" + "05" + "00", Next());
            Assert.AreEqual("030c" + "01" + "020400" + "ff" + "01", Next());
            Assert.AreEqual("0311" + "01", Next());

            string confirmed = "030d" + "00" + "01" + "020400" + "ff" + "01";
            string reveal = "030e" + "01" + "00" + "ff" + "00";
            string action = "0310" + "01" + "0000" + "0000" + "00" + "01" + "00";
            Reply(confirmed, reveal, action, "0312" + "01");
            Until(() => events.Contains("combat"), "전투 시작");
            server.Close();
            Until(() => client.State == MatchClientState.Reconnecting, "다시 끊김");
            client.SendResult(3, 25000);

            string fighting = "0316" + "0000000000000001" + "01" + "00006000" + "14" + "0003" + "01" + "01" + "00" + "01" + Deal + NoHouse;
            string second = "0310" + "01" + "0001" + "0000" + "03" + "01" + "02";
            Reconnect(fighting, confirmed, reveal, action, second, OpponentAlive);
            Assert.AreEqual("0313" + "01" + "0003" + "000061a8", Next());
            Until(() => events.Contains("action1"), "놓친 조작");

            // 두 사람의 전투가 모두 끝나 합계가 늘면 그 차이가 이번 웨이브의 피해
            Assert.IsNull(client.OpponentWaveDamage);
            Reply("0314" + "12" + "01" + "01" + "01" + "00" + "00000002" + "000061a8");
            Until(() => client.OpponentWaveDamage == 2, "상대의 피해");
            Reply("0308" + "0000000000000001" + "01" + "01" + "000003e8" + "00000400" + "01" + "01");
            Until(() => client.State == MatchClientState.Idle, "대전 끝");
            CollectionAssert.AreEqual(new[] { "wave1", "confirmed", "reveal", "action0", "combat", "action1", "Win" }, events);
        }

        [Test]
        public void 끊긴_사이에_지나간_진행은_평소와_같은_이벤트로_알린다()
        {
            StartMatch();
            server.Close();

            // 2웨이브의 준비가 끝나, 서버가 처음 손패로 대신 확정하고 전투를 시작했음
            string fighting = "0316" + "0000000000000001" + "01" + "000003e8" + "14" + "0000" + "01" + "01" + "00" + "02" + Deal + NoHouse;
            Reconnect(fighting, "030d" + "01" + "02" + "00" + "ff" + "00", "030e" + "02" + "00" + "ff" + "00", OpponentAlive);
            Until(() => events.Contains("combat"), "전투 시작");
            CollectionAssert.AreEqual(new[] { "wave1", "wave2", "auto", "reveal", "combat" }, events);

            // 번호를 건너뛴 상대 조작은 놓친 것이 있다는 뜻이라, 받지 않고 다시 접속함
            Reply("0310" + "02" + "0005" + "0000" + "03" + "01" + "02");
            Until(() => client.State == MatchClientState.Reconnecting, "다시 접속");

            // 돌아와 보니 대전이 이미 끝났음
            Accept();
            Next();
            Reply(LoginOk);
            Until(() => client.State == MatchClientState.Idle, "끝난 대전");
            Assert.AreEqual("lost", events.Last());
        }

        [Test]
        public void 하우스_룰_카드는_끊겼다_돌아와도_한_번씩만_고르고_받는다()
        {
            const string PickingState = "0316" + "0000000000000001" + "03" + "000003e8" + "14" + "0000" + "01" + "01" + "01" + "01" + Deal + "00";
            StartMatch();
            Reply("0317" + "02" + "00002710" + "050607" + "01020304");
            Until(() => client.HouseOffer != null, "후보");
            server.Close();
            Until(() => client.State == MatchClientState.Reconnecting, "끊김");

            // 끊긴 동안 고른 것은 돌아와서 보내고, 다시 온 후보는 남은 시간만 바꿈
            client.PickHouse(1);
            client.PickHouse(2);
            Reconnect(PickingState + "00", "0317" + "02" + "00000bb8" + "050607" + "01020304", OpponentAlive);
            Assert.AreEqual("0318" + "02" + "01", Next());
            Until(() => client.PickEndsAt == now + 3, "남은 시간");
            Reply("0319" + "02" + "01" + "ff", "030b" + "02" + Deal);
            Until(() => client.Wave.Wave == 2, "2웨이브");
            CollectionAssert.AreEqual(new[] { "wave1", "offer2", "card6,255", "wave2" }, events);

            // 끊긴 사이에 후보와 공개가 모두 지나갔으면 카드부터 알리고 웨이브를 시작함
            server.Close();
            string missed = "0316" + "0000000000000001" + "00" + "000003e8" + "14" + "0000" + "00" + "00" + "00" + "03" + Deal + "00"
                + "02" + "06ff01020304" + "080900000001";
            Reconnect(missed, OpponentAlive);
            Until(() => client.Wave.Wave == 3, "3웨이브");
            CollectionAssert.AreEqual(new[] { "card8,9", "wave3" }, events.Skip(4));
        }

        [Test]
        public void 조용해진_연결은_끊고_45초_동안_돌아가지_못하면_포기한다()
        {
            StartMatch();
            now += 5;
            client.Update(now);
            Assert.AreEqual("0309", Next());
            now += 9.9;
            client.Update(now);
            Assert.AreEqual(MatchClientState.Playing, client.State);
            now += 0.1;
            client.Update(now);
            Assert.AreEqual(MatchClientState.Reconnecting, client.State);

            // 접속은 되지만 서버가 답하지 않음
            for (int i = 0; i < 44; i++)
            {
                now += 1;
                client.Update(now);
                Assert.AreEqual(MatchClientState.Reconnecting, client.State);
            }

            for (int i = 0; i < 6; i++)
            {
                now += 1;
                client.Update(now);
            }

            Assert.AreEqual((MatchClientState.Offline, MatchClientError.Disconnected), (client.State, client.Error));
            Assert.AreEqual("lost", events.Last());
        }
    }
}
