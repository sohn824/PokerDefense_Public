using System;
using System.Linq;
using NUnit.Framework;
using PokerDefense.Poker;

namespace PokerDefense.Tests
{
    /**
     * JokerEvaluatorTests
     *
     * 조커가 든 손패를 HandEvaluator가 가장 희귀한 족보로 판정하는지 검사하는 클래스
     */
    public class JokerEvaluatorTests
    {
        static HandCategory CategoryOf(string notation) => HandEvaluator.Evaluate(Hand.Of(notation)).Category;

        [Test]
        public void 조커는_빠진_카드를_채워_가장_희귀한_족보를_만든다()
        {
            Assert.AreEqual(HandCategory.RoyalStraightFlush, CategoryOf("As Ks Qs Js Jk"));
            Assert.AreEqual(HandCategory.BackStraightFlush, CategoryOf("As 2s 3s Jk 5s"));
            Assert.AreEqual(HandCategory.StraightFlush, CategoryOf("9h Th Jh Jk Kh"), "중간이 빈 스트레이트 플러시");
            Assert.AreEqual(HandCategory.FourOfAKind, CategoryOf("As Ah Ad 5c Jk"));
            Assert.AreEqual(HandCategory.FullHouse, CategoryOf("As Ah 5d 5c Jk"));
            Assert.AreEqual(HandCategory.Flush, CategoryOf("2h 5h 9h Jh Jk"));
            Assert.AreEqual(HandCategory.Mountain, CategoryOf("Ah Kd Qs Jc Jk"));
            Assert.AreEqual(HandCategory.Straight, CategoryOf("6h 7d 8s 9c Jk"));
            Assert.AreEqual(HandCategory.ThreeOfAKind, CategoryOf("As Ah 3d 5c Jk"));
            Assert.AreEqual(HandCategory.OnePair, CategoryOf("As Kh 3d 7c Jk"), "아무것도 없으면 원페어");
        }

        [Test]
        public void 포카드와_조커는_순서와_무관하게_파이브_카드()
        {
            foreach (var notation in new[] { "As Ah Ad Ac Jk", "Jk As Ah Ad Ac", "2s 2h Jk 2d 2c" })
            {
                var hand = Hand.Of(notation);
                var result = HandEvaluator.Evaluate(hand);
                Assert.AreEqual(HandCategory.FiveOfAKind, result.Category);
                Assert.AreEqual(result.Category, HandEvaluator.CategoryOf(hand));
                CollectionAssert.AreEquivalent(hand, result.KeyCards);
            }
        }

        [Test]
        public void 네_장이_같은_무늬여도_이미_있는_카드는_넣지_않는다()
        {
            // 스페이드 네 장 + 조커 -> 플러시 무늬로 채우되 손패와 겹치지 않음
            var result = HandEvaluator.Evaluate(Hand.Of("2s 4s 6s 8s Jk"));
            Assert.AreEqual(HandCategory.Flush, result.Category);
        }

        [Test]
        public void 키카드에는_대신한_카드_대신_조커가_들어간다()
        {
            var result = HandEvaluator.Evaluate(Hand.Of("As Ah 3d 5c Jk"));

            Assert.AreEqual(HandCategory.ThreeOfAKind, result.Category);
            Assert.AreEqual(3, result.KeyCards.Count);
            Assert.AreEqual(1, result.KeyCards.Count(c => c.IsJoker));
            Assert.AreEqual(2, result.KeyCards.Count(c => c.Rank == Rank.Ace));
        }

        [Test]
        public void CategoryOf는_Evaluate와_같은_족보를_낸다()
        {
            var random = new Random(23);
            var cards = Deck.BuildCards();
            for (int round = 0; round < 2000; round++)
            {
                var hand = cards.OrderBy(_ => random.Next()).Take(5).ToArray();
                hand[random.Next(5)] = Card.Joker;

                Assert.AreEqual(HandEvaluator.Evaluate(hand).Category, HandEvaluator.CategoryOf(hand),
                    string.Join(" ", hand));
            }
        }

        [Test]
        public void 조커를_유지한_교체로_파이브_카드가_나올_수_있다()
        {
            var odds = HandOdds.Find(Hand.Of("As Ah Ad 5c Jk"), Hand.Of("Ac 2h"), new[] { 3 });
            Assert.AreEqual(1, odds.Single(o => o.Category == HandCategory.FiveOfAKind).Count);
            Assert.AreEqual(1, odds.Single(o => o.Category == HandCategory.FourOfAKind).Count);
        }

        [Test]
        public void 조커를_둔_채_다른_자리를_바꾸는_확률도_센다()
        {
            var hand = Hand.Of("As Ah 3d 5c Jk");
            var unseen = Hand.Of("Ad 2h"); // Ad면 포카드, 2h면 트리플

            var odds = HandOdds.Find(hand, unseen, new[] { 2 });

            Assert.AreEqual(1, odds.Single(o => o.Category == HandCategory.FourOfAKind).Count);
            Assert.AreEqual(1, odds.Single(o => o.Category == HandCategory.ThreeOfAKind).Count);
        }
    }
}
