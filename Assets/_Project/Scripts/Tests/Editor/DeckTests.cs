using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PokerDefense.Poker;

namespace PokerDefense.Tests
{
    /**
     * DeckTests
     *
     * 덱이 중복 없는 52장이고 뽑을 때마다 줄어드는지 검사하는 클래스
     */
    public class DeckTests
    {
        [Test]
        public void 덱은_중복_없는_52장이다()
        {
            var deck = new Deck(seed: 1);
            Assert.AreEqual(52, deck.Remaining);

            var drawn = new List<Card>();
            while (deck.Remaining > 0)
            {
                drawn.Add(deck.Draw());
            }

            Assert.AreEqual(52, drawn.Distinct().Count());
        }

        [Test]
        public void 맨_위_카드를_정하면_그_순서로_먼저_뽑히고_나머지는_중복_없이_남는다()
        {
            var top = new[] { new Card(Rank.Seven, Suit.Spade), new Card(Rank.Ace, Suit.Heart), new Card(Rank.Two, Suit.Club) };
            var deck = new Deck(1, top);

            var drawn = new List<Card>();
            while (deck.Remaining > 0)
            {
                drawn.Add(deck.Draw());
            }

            CollectionAssert.AreEqual(top, drawn.Take(3).ToList());
            Assert.AreEqual(52, drawn.Distinct().Count());
        }

        [Test]
        public void 맨_위_카드가_중복이면_예외()
        {
            var seven = new Card(Rank.Seven, Suit.Spade);
            Assert.Throws<System.ArgumentException>(() => new Deck(1, new[] { seven, seven }));
        }
    }
}
