using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEngine.TestTools;

namespace PokerDefense.Tests
{
    /**
     * HandOddsThreadingTests
     *
     * 교체 확률 계산을 순차·병렬로 했을 때 결과가 같고, 취소되면 중간 결과를 내놓지 않는지 검사하는 클래스
     * CategoryOf가 모든 족보에서 Evaluate와 같은 결과를 내는지도 확인함
     */
    public class HandOddsThreadingTests
    {
        [Test]
        public void 종류_전용_판정은_기존_판정과_모든_족보에서_일치한다()
        {
            string[] examples = { "As Ks Qs Js Ts", "As 2s 3s 4s 5s", "3s 4s 5s 6s 7s",
                "As Ah Ad Ac 2s", "As Ah Ad Kc Kh", "2s 4s 6s 8s Ts", "As Kh Qd Jc Ts",
                "As 2h 3d 4c 5s", "3s 4h 5d 6c 7s", "As Ah Ad 2c 3s", "As Ah Kd Kc 3s",
                "As Ah 2d 4c 6s", "As Kh 2d 4c 6s" };
            foreach (string example in examples)
            {
                var hand = Hand.Of(example);
                Assert.AreEqual(HandEvaluator.Evaluate(hand).Category, HandEvaluator.CategoryOf(hand), example);
            }

            for (int seed = 0; seed < 1000; seed++)
            {
                var hand = new Deck(seed).DrawUpTo(5);
                Assert.AreEqual(HandEvaluator.Evaluate(hand).Category, HandEvaluator.CategoryOf(hand), "seed=" + seed);
            }
        }

        [Test]
        public void 순차와_병렬의_모든_집계가_일치한다()
        {
            const int degree = 2;
            for (int seed = 0; seed < 8; seed++)
            {
                var deck = new Deck(seed);
                var hand = deck.DrawUpTo(5);
                var pool = deck.DrawUpTo(18);
                for (int k = 1; k <= 4; k++)
                {
                    var indices = Enumerable.Range(0, k).ToArray();
                    var sequential = HandOdds.Find(hand, pool, indices, maxSlots: 4);
                    var parallel = HandOdds.FindParallel(hand, pool, indices, degree, maxSlots: 4);
                    CollectionAssert.AreEqual(sequential, parallel, $"degree={degree} seed={seed} k={k}");
                    int combinations = 1;
                    for (int i = 1; i <= k; i++)
                    {
                        combinations = combinations * (pool.Length - i + 1) / i;
                    }

                    Assert.AreEqual(combinations, parallel.Sum(x => x.Count));
                    Assert.IsTrue(parallel.All(x => x.Total == combinations));
                }
            }
        }

        [Test]
        public void 입력_복사와_기본_상한을_지킨다()
        {
            var hand = new Deck(1).DrawUpTo(5);
            var pool = Deck.BuildCards(hand).ToArray();
            var indices = new[] { 0, 1, 2 };
            var request = new HandOddsRequest(1, hand, pool, indices);
            var expected = HandOdds.Find(request.Hand, request.Unseen, request.Indices);
            hand[0] = default;
            pool[0] = default;
            indices[0] = 4;
            CollectionAssert.AreEqual(expected, HandOdds.FindParallel(request.Hand, request.Unseen, request.Indices));
            Assert.IsNull(HandOdds.FindParallel(request.Hand, request.Unseen, new[] { 0, 1, 2, 3, 4 })); // 기본 상한(4)보다 한 자리 많음
            Assert.IsNull(HandOdds.FindParallel(request.Hand, request.Unseen, new[] { -1 }));
            Assert.IsNull(HandOdds.FindParallel(request.Hand, request.Unseen, new[] { 0, 0 }));
        }

        [Test]
        public void 취소된_계산은_부분_확률을_반환하지_않는다()
        {
            using (var source = new CancellationTokenSource())
            {
                source.Cancel();
                var request = Request(1);
                Assert.Throws<OperationCanceledException>(() => HandOdds.Find(request.Hand, request.Unseen, request.Indices, source.Token));
                Assert.Throws<OperationCanceledException>(() => HandOdds.FindParallel(request.Hand, request.Unseen, request.Indices, 2, source.Token));
            }
        }

        [Test]
        public void 스냅샷은_현재_교체_조건을_검사한다()
        {
            var round = new RoundContext(42);
            Assert.IsNull(round.CaptureOdds(1, new[] { 0 })); // 손패를 뽑기 전
            round.Draw();
            Assert.IsNull(round.CaptureOdds(1, new[] { 5 })); // 범위 밖 자리
            round.Exchange(new[] { 0 });
            Assert.IsNull(round.CaptureOdds(1, new[] { 0 })); // 잠긴 자리
            Assert.IsNotNull(round.CaptureOdds(1, new[] { 1 }));
            round.FinishExchange();
            Assert.IsNull(round.CaptureOdds(2, new[] { 1 })); // 교체 단계가 끝남
        }

        [UnityTest]
        public IEnumerator 연타는_최신_요청만_실행하고_이전_결과를_버린다()
        {
            using (var started = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                var versions = new List<int>();
                int owner = Thread.CurrentThread.ManagedThreadId;
                int workerThread = owner;
                // 진짜 계산은 금방 끝나 연타 상황을 만들 수 없음
                // 첫 요청을 신호가 올 때까지 붙잡아 두는 함수를 끼움
                using (var worker = new HandOddsWorker((request, token) =>
                {
                    workerThread = Thread.CurrentThread.ManagedThreadId;
                    lock (versions)
                    {
                        versions.Add(request.Version);
                    }

                    if (request.Version == 1)
                    {
                        started.Set();
                        if (release.Wait(10000) == false)
                        {
                            throw new TimeoutException();
                        }

                        // 취소를 무시하는 계산이어도 오래된 결과를 화면에 게시하면 안 됨
                    }

                    return Result(request.Version);
                }))
                {
                    try
                    {
                        worker.Submit(Request(1));
                        yield return Until(() => started.IsSet);
                        for (int i = 2; i <= 20; i++)
                        {
                            worker.Submit(Request(i));
                        }

                        worker.Submit(Request(20));
                        Assert.IsNull(worker.Result);
                        release.Set();
                        yield return Until(() =>
                        {
                            worker.Poll();
                            return worker.State == HandOddsState.Ready;
                        });
                        CollectionAssert.AreEqual(new[] { 1, 20 }, versions);
                        Assert.AreEqual(20, worker.Result[0].Count);
                        Assert.AreNotEqual(owner, workerThread);
                    }
                    finally
                    {
                        release.Set();
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator 취소와_종료는_대기_요청을_제거한다()
        {
            using (var started = new ManualResetEventSlim())
            using (var stopped = new ManualResetEventSlim())
            {
                int calls = 0;
                // 취소가 걸릴 때까지 계산을 붙잡아둬야 대기 요청이 제거되는지 확인할 수 있음
                var worker = new HandOddsWorker((request, token) =>
                {
                    Interlocked.Increment(ref calls);
                    started.Set();
                    token.WaitHandle.WaitOne(10000);
                    stopped.Set();
                    token.ThrowIfCancellationRequested();
                    return Result(1);
                });
                try
                {
                    worker.Submit(Request(1));
                    yield return Until(() => started.IsSet);
                    worker.Submit(Request(2));
                    worker.Cancel();
                    worker.Dispose();
                    yield return Until(() => stopped.IsSet);
                    Assert.AreEqual(1, calls);
                    Assert.IsFalse(worker.Poll());
                    Assert.AreEqual(HandOddsState.Idle, worker.State);
                    Assert.IsNull(worker.Result);
                    Assert.Throws<ObjectDisposedException>(() => worker.Submit(Request(3)));
                }
                finally
                {
                    worker.Dispose();
                }
            }
        }

        static HandOddsRequest Request(int version)
        {
            var hand = new Deck(17).DrawUpTo(5);
            return new HandOddsRequest(version, hand, Deck.BuildCards(hand), new[] { 0, 1, 2 });
        }

        static List<HandOddsEntry> Result(int count)
        {
            return new List<HandOddsEntry>
            {
                new HandOddsEntry(HandCategory.OnePair, count, count),
            };
        }

        static IEnumerator Until(Func<bool> condition)
        {
            var watch = Stopwatch.StartNew();
            while (condition() == false)
            {
                Assert.Less(watch.Elapsed.TotalSeconds, 15, "비동기 작업 시간 초과");
                yield return null;
            }
        }
    }
}
