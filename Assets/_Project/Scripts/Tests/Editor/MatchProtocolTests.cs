using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * MatchProtocolTests - 대전 클라이언트(C#)와 서버(C++)가 같은 값을 쓰는지 검사하는 클래스
     *
     * 고정 바이트열과 족보 해시는 서버 테스트(MatchTests.cpp, MatchPlayTests.cpp)에 적힌 값과 같음
     * 어느 한쪽만 고치면 그쪽 테스트가 실패함
     */
    public class MatchProtocolTests
    {
        const string WaveHex = "03" + "00007530" + "0000ea60" + "00010203040506070833";

        static string Hex(byte[] bytes) => string.Concat(bytes.Select(value => value.ToString("x2")));

        static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2)
            .Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

        [Test]
        public void 보내는_메시지는_서버와_같은_바이트가_된다()
        {
            byte[] token = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
            string rulesetHex = "0c" + "68616e642d6c6f6f702d7637";
            Assert.AreEqual("0301" + rulesetHex + "00", Hex(MatchProtocol.EncodeLogin("hand-loop-v7", null)));
            Assert.AreEqual("0301" + rulesetHex + "20" + Hex(token), Hex(MatchProtocol.EncodeLogin("hand-loop-v7", token)));
            Assert.AreEqual("0303" + "01", Hex(MatchProtocol.EncodeQueueJoin(MatchMode.HouseRules)));

            MatchHand hand = new MatchHand { Wave = 3, Exchanged = new[] { 4, 0 }, JokerSlot = 2, Category = HandCategory.Flush };
            Assert.AreEqual("030c" + "03" + "020400" + "02" + "05", Hex(MatchProtocol.EncodeHandConfirm(hand)));
            MatchAction action = new MatchAction { Wave = 3, Sequence = 258, Tick = 600, Type = MatchActionType.Merge, From = 14, To = 2 };
            Assert.AreEqual("030f" + "03" + "0102" + "0258" + "05" + "0e" + "02", Hex(MatchProtocol.EncodeBoardAction(action)));
            Assert.AreEqual("0311" + "03", Hex(MatchProtocol.EncodeReady(3)));
            MatchWaveResult result = new MatchWaveResult { Wave = 3, Damage = 7, CombatMs = 30000 };
            Assert.AreEqual("0313" + "03" + "0007" + "00007530", Hex(MatchProtocol.EncodeWaveResult(result)));
            Assert.AreEqual("0315" + "0000000000000001" + "0009", Hex(MatchProtocol.EncodeMatchResume(1, 9)));
        }

        [Test]
        public void 받는_메시지는_서버가_보낸_값_그대로_읽는다()
        {
            Assert.IsTrue(MatchProtocol.TryDecodeLoginResult(
                Bytes("0302" + "00" + "07" + "41636530303432" + "000003e8" + "04" + "00000456" + "06" + "0000000000000005" + "00"), out MatchLoginResult login));
            Assert.AreEqual((MatchLoginStatus.Ok, "Ace0042", 1000u, 5ul), (login.Status, login.Name, login.Rp, login.MatchId));
            Assert.AreEqual((MatchTier.SilverII, 1110u, MatchTier.GoldIII), (login.Tier, login.HouseRp, login.HouseTier));
            Assert.IsNull(login.Token);

            Assert.IsTrue(MatchProtocol.TryDecodeWaveStart(Bytes("030b" + WaveHex), out MatchWaveStart wave));
            Assert.AreEqual((3, 30000u, 60000u), (wave.Wave, wave.PrepareMs, wave.BankMs));
            CollectionAssert.AreEqual(Hand.Of("2s 2h 2d 2c 3s 3h 3d 3c 4s Ac"), wave.Deal);

            Assert.IsTrue(MatchProtocol.TryDecodeHandConfirmed(Bytes("030d" + "01" + "03" + "020400" + "02" + "05"), out MatchHandConfirmed confirmed));
            Assert.IsTrue(confirmed.Automatic);
            CollectionAssert.AreEqual(new[] { 4, 0 }, confirmed.Hand.Exchanged);
            Assert.AreEqual((3, 2, HandCategory.Flush), (confirmed.Hand.Wave, confirmed.Hand.JokerSlot, confirmed.Hand.Category));
            Assert.IsTrue(MatchProtocol.TryDecodeHandReveal(Bytes("030e" + "03" + "00" + "ff" + "00"), out MatchHand reveal));
            Assert.AreEqual(MatchHand.NoJoker, reveal.JokerSlot);

            Assert.IsTrue(MatchProtocol.TryDecodeOpponentAction(Bytes("0310" + "03" + "0102" + "0258" + "05" + "0e" + "02"), out MatchAction action));
            Assert.AreEqual((3, 258, 600, MatchActionType.Merge, 14, 2),
                (action.Wave, action.Sequence, action.Tick, action.Type, action.From, action.To));
            Assert.IsTrue(MatchProtocol.TryDecodeCombatStart(Bytes("0312" + "03"), out int combatWave));
            Assert.AreEqual(3, combatWave);
            Assert.IsTrue(MatchProtocol.TryDecodeOpponentState(Bytes("0314" + "14" + "01" + "00" + "01" + "01" + "00000007" + "00007530"), out MatchOpponentState opponent));
            Assert.AreEqual((20, true, false, true, true),
                (opponent.Life, opponent.Confirmed, opponent.Ready, opponent.Connected, opponent.Picked));
            Assert.AreEqual((7u, 30000u), (opponent.TotalDamage, opponent.TotalCombatMs));
            Assert.IsTrue(MatchProtocol.TryDecodeMatchResult(
                Bytes("0308" + "0000000000000001" + "01" + "01" + "00000442" + "0000045a" + "05" + "06"), out MatchResult result));
            Assert.AreEqual((1ul, MatchOutcome.Win, MatchEndReason.Damage), (result.MatchId, result.Outcome, result.Reason));
            Assert.AreEqual((1090u, 1114u, MatchTier.SilverI, MatchTier.GoldIII),
                (result.RpBefore, result.RpAfter, result.TierBefore, result.TierAfter));

            Assert.IsTrue(MatchProtocol.TryDecodeMatchState(
                Bytes("0316" + "0000000000000001" + "01" + "000003e8" + "14" + "0009" + "01" + "01" + "00" + WaveHex + "00" + "01" + "05ff01020304"), out MatchState state));
            Assert.AreEqual((MatchPhase.Fighting, 1000u, 20, 9, true, true, false, 3),
                (state.Phase, state.PhaseMs, state.Life, state.NextSequence, state.Confirmed, state.Ready, state.HasResult, state.Wave.Wave));
            Assert.AreEqual((false, 1, 5, MatchHouseTurn.NoCard, 0x01020304u),
                (state.Picked, state.Turns.Length, state.Turns[0].Card, state.Turns[0].OpponentCard, state.Turns[0].Random));
        }

        [Test]
        public void 로열까지_상대_계급을_읽는다()
        {
            Assert.AreEqual("0318" + "02" + "01", Hex(MatchProtocol.EncodeHousePick(2, 1)));
            int last = HouseCard.All.Count - 1;
            string Offered(int card) => "0317" + "02" + "00002710" + "05" + card.ToString("x2") + "00" + "01020304";
            Assert.IsTrue(MatchProtocol.TryDecodeHouseOffer(Bytes(Offered(last)), out MatchHouseOffer offer));
            Assert.AreEqual((2, 10000u, 0x01020304u), (offer.Wave, offer.PickMs, offer.Random));
            CollectionAssert.AreEqual(new[] { 5, last, 0 }, offer.Cards);
            Assert.IsFalse(MatchProtocol.TryDecodeHouseOffer(Bytes(Offered(last + 1)), out _), "없는 카드");
            Assert.IsTrue(MatchProtocol.TryDecodeHouseReveal(Bytes("0319" + "02" + "01" + "ff"), out MatchHouseReveal reveal));
            Assert.AreEqual((2, 1, MatchHouseTurn.NoCard), (reveal.Wave, reveal.Slot, reveal.OpponentSlot));
            Assert.IsFalse(MatchProtocol.TryDecodeHouseReveal(Bytes("0319" + "02" + "03" + "ff"), out _), "없는 자리");

            const string found = "0306" + "0000000000000001" + "01" + "0142" + "000006a4";
            Assert.IsTrue(MatchProtocol.TryDecodeMatchFound(Bytes(found + "0f"), out MatchFound opponent));
            Assert.AreEqual((MatchMode.HouseRules, MatchTier.Royal), (opponent.Mode, opponent.OpponentTier));
            Assert.IsFalse(MatchProtocol.TryDecodeMatchFound(Bytes(found + "10"), out _));
        }

        [Test]
        public void 바이트가_모자라거나_남거나_없는_값이면_거절한다()
        {
            byte[] valid = Bytes("030b" + WaveHex);
            for (int length = 2; length < valid.Length; length++)
            {
                Assert.IsFalse(MatchProtocol.TryDecodeWaveStart(valid.Take(length).ToArray(), out _), "길이 " + length);
            }

            Assert.IsFalse(MatchProtocol.TryDecodeWaveStart(valid.Append((byte)0).ToArray(), out _));
            valid[valid.Length - 1] = 52;
            Assert.IsFalse(MatchProtocol.TryDecodeWaveStart(valid, out _), "없는 카드");
            Assert.IsFalse(MatchProtocol.TryDecodeHandReveal(Bytes("030e" + "03" + "0105" + "ff" + "00"), out _), "없는 손패 자리");
            Assert.IsFalse(MatchProtocol.TryDecodeOpponentAction(Bytes("0310" + "03" + "0000" + "0000" + "03" + "0f" + "00"), out _), "없는 보드 칸");
            Assert.IsFalse(MatchProtocol.TryReadType(Bytes("0205"), out _), "다른 버전");
        }

        [Test]
        public void 모든_손패의_족보_판정이_서버와_같다()
        {
            // 카드 번호가 커지는 순서로 모든 조합을 판정한 결과의 해시
            uint plain = 2166136261;
            uint joker = 2166136261;
            Card[] cards = Enumerable.Range(0, 52).Select(i => new Card((Rank)(i / 4 + 2), (Suit)(i % 4))).ToArray();
            Card[] hand = new Card[5];
            for (int a = 0; a < 52; a++)
            {
                hand[0] = cards[a];
                for (int b = a + 1; b < 52; b++)
                {
                    hand[1] = cards[b];
                    for (int c = b + 1; c < 52; c++)
                    {
                        hand[2] = cards[c];
                        for (int d = c + 1; d < 52; d++)
                        {
                            hand[3] = cards[d];
                            hand[4] = Card.Joker;
                            joker = unchecked((joker ^ (uint)HandEvaluator.CategoryOf(hand)) * 16777619);
                            for (int e = d + 1; e < 52; e++)
                            {
                                hand[4] = cards[e];
                                plain = unchecked((plain ^ (uint)HandEvaluator.CategoryOf(hand)) * 16777619);
                            }
                        }
                    }
                }
            }

            Assert.AreEqual(0x45ac3cdf, plain);
            Assert.AreEqual(0xed6633b4, joker);
        }

        [Test]
        public void 서버의_대전_규칙이_게임_데이터와_같다()
        {
            string rules = File.ReadAllText("Server/src/match/MatchRules.h");
            int[] Numbers(string name) => Regex.Match(rules, name + @"(?:\[\w+\])? = \{?([\d, ]+)").Groups[1].Value
                .Split(',').Select(int.Parse).ToArray();

            StageDefinition stage = AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset");
            int waveCount = Numbers("WaveCount")[0];
            Assert.AreEqual(15, waveCount);
            CollectionAssert.AreEqual(stage.Waves.Take(waveCount).Select(wave => wave.TimeLimit), Numbers("WaveSeconds"));
            CollectionAssert.AreEqual(stage.Waves.Take(waveCount).Select(wave => wave.JokerReward), Numbers("WaveJokers"));
            Assert.AreEqual(stage.StartingLife, Numbers("StartingLife")[0]);
            Assert.AreEqual(GridBoard.SlotCount, Numbers("BoardSlots")[0]);
            Assert.AreEqual(StageContext.RetirePointsPerJoker, Numbers("RetirePointsPerJoker")[0]);
            StringAssert.Contains($"SupportedRuleset = \"{RunResult.CurrentRuleset}\"", rules);

            // 서버는 조커 보상이 있는 웨이브를 보스 웨이브로 봄
            Assert.IsTrue(stage.Waves.Take(waveCount).All(wave => wave.HasBoss == (wave.JokerReward > 0)));
        }

        [Test]
        public void 서버의_하우스_룰_카드가_게임과_같다()
        {
            string header = File.ReadAllText("Server/src/match/HouseCards.h");
            string source = File.ReadAllText("Server/src/match/HouseCards.cpp");
            string stats = Regex.Match(header, @"enum class HouseStat[^{]*\{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;

            // 서버가 검사하지 않는 값은 종류를 Other, 크기를 0으로 적음
            string Value(HouseStat stat, float value) => Regex.IsMatch(stats, $@"^\s+{stat},", RegexOptions.Multiline)
                ? $"{stat} {value}" : "Other 0";

            CollectionAssert.AreEqual(
                HouseCard.All.Select(card => $"{card.Id} {card.Grade} {Value(card.Stat, card.Value)} "
                    + (card.PenaltyStat.HasValue ? Value(card.PenaltyStat.Value, card.Penalty) : "None 0")),
                Regex.Matches(source, @"\{""(\w+)"", Grade::(\w+), Stat::(\w+), ([-\d.]+)f?, Stat::(\w+), ([-\d.]+)f?\}").Cast<Match>()
                    .Select(row => string.Join(" ", row.Groups.Cast<Group>().Skip(1).Select(group => group.Value))));

            // 합산 값의 하한과 상한, 없는 쪽은 100
            MatchCollection limits = Regex.Matches(header, @"\{HouseStat::(\w+), (-?\d+), (-?\d+)\}");
            Assert.AreEqual(6, limits.Count);
            foreach (Match limit in limits)
            {
                HouseStat stat = (HouseStat)Enum.Parse(typeof(HouseStat), limit.Groups[1].Value);
                Assert.AreEqual(float.Parse(limit.Groups[2].Value), HouseRule.SumAfter(null, stat, -100f), stat + " 하한");
                Assert.AreEqual(float.Parse(limit.Groups[3].Value), HouseRule.SumAfter(null, stat, 100f), stat + " 상한");
            }

            StringAssert.Contains($"JokerWaves = {HouseRule.JokerWaves};", header);
            StringAssert.Contains($"DoubleUpWaves = {HouseRule.DoubleUpWaves};", header);
            StringAssert.Contains($"SummonTwiceWaves = {HouseRule.SummonTwiceWaves};", header);
        }
    }
}
