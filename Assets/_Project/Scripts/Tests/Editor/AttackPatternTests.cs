using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * AttackPatternTests
     *
     * 공격 패턴 7종이 때릴 적을 제대로 고르는지 검증함
     * 다루는 것 - 패턴별 대상 선택, 에셋 값 누락
     */
    public class AttackPatternTests
    {
        readonly TestAssets assets = new TestAssets();

        [TearDown]
        public void TearDown() => assets.Dispose();

        UnitDefinition MakeUnit(AttackPattern pattern, float attackPower, float attacksPerSecond, float range,
            int multiTargets = 2, float multiSpread = 100f, float splashRadius = 1f, float pierceLength = 2f)
            => assets.Unit(attackPower, attacksPerSecond, range, pattern,
                multiTargets: multiTargets, multiSpread: multiSpread, splashRadius: splashRadius, pierceLength: pierceLength);

        EnemyDefinition MakeEnemy(float maxHp, float moveSpeed) => assets.Enemy(maxHp, moveSpeed);

        WaveDefinition MakeWave(EnemyDefinition enemy, int count, float interval, float timeLimit)
            => assets.Wave(enemy, count, interval, timeLimit);

        static void Run(CombatContext combat, float seconds) => TestAssets.Run(combat, seconds);

        // 슬롯 7(보드 중앙)에 유닛 하나만 세운 보드
        static GridBoard BoardWith(UnitDefinition unit)
        {
            var board = new GridBoard();
            board.TryPlace(7, new UnitInstance(unit));
            return board;
        }

        // HP가 줄어든 적 수 (지금까지 한 번이라도 맞은 적)
        // 적 HP를 넉넉히 두고 첫 발 직후에 부르면 그 한 발이 때린 적 수가 됨
        static int HitCount(CombatContext combat)
        {
            int hit = 0;

            for (int i = 0; i < combat.Enemies.Count; i++)
            {
                if (combat.Enemies[i].Hp < combat.Enemies[i].Definition.MaxHp)
                {
                    hit++;
                }
            }

            return hit;
        }

        [Test]
        public void 엠프레스는_조합과_직접_소환이_같고_처치한_적을_다시_때리지_않는다()
        {
            var table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            var unit = table.GetDefinition(PokerDefense.Poker.HandCategory.FiveOfAKind);
            Assert.AreEqual(AttackPattern.RoyalSalvo, unit.Pattern);
            Assert.IsFalse(unit.HasStars);
            Assert.AreEqual(3300f, unit.AttackPower * unit.AttacksPerSecond * CombatContext.SalvoSize, 0.01f);
            for (int i = 0; i < 5; i++) Assert.IsNotNull(unit.SalvoIcon(i));
            var quad = new UnitInstance(table.GetDefinition(PokerDefense.Poker.HandCategory.FourOfAKind));
            var triple = UnitInstance.Restore(table.GetDefinition(PokerDefense.Poker.HandCategory.ThreeOfAKind), 3);
            Assert.AreSame(unit, table.FindCombination(quad, triple).result);
            var full = new UnitInstance(table.GetDefinition(PokerDefense.Poker.HandCategory.FullHouse));
            var splitPot = new UnitInstance(table.FindById("split_pot"));
            var king = new UnitInstance(table.GetDefinition(PokerDefense.Poker.HandCategory.Mountain));
            Assert.AreSame(table.FindById("jackpot"), table.FindCombination(splitPot, king).result);
            Assert.IsNull(table.FindCombination(full, triple));

            var combat = new CombatContext(BoardWith(unit), MakeWave(MakeEnemy(100f, 0f), 6, 0f, 100f));
            combat.Tick(0f);
            for (int i = 0; i < 40; i++) combat.Tick(0.01f);
            Assert.AreEqual(1, combat.RemainingEnemies);
            Assert.AreEqual(5, combat.RecentHits.Count);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        public void 로열_살보는_다섯_발을_순차_분배한다(int count)
        {
            var board = BoardWith(MakeUnit(AttackPattern.RoyalSalvo, 130f, 0.8f, 100f));
            var combat = new CombatContext(board, MakeWave(MakeEnemy(2000f, 0f), count, 0f, 100f));
            combat.Tick(0f);
            Assert.AreEqual(1, combat.RecentHits.Count);
            for (int i = 0; i < 40; i++) combat.Tick(0.01f);
            Assert.AreEqual(5, combat.RecentHits.Count);
            Assert.AreEqual(0, combat.RecentSplashes.Count);
            for (int i = 0; i < count; i++)
            {
                int hits = 5 / count + (i < 5 % count ? 1 : 0);
                Assert.AreEqual(2000f - 130f * hits, combat.Enemies[i].Hp);
            }
            for (int i = 0; i < 84; i++) combat.Tick(0.01f);
            Assert.AreEqual(0, combat.RecentHits.Count);
            combat.Tick(0.02f);
            Assert.AreEqual(1, combat.RecentHits[0].SalvoRound);
        }

        // ---------- 단일 (Rapid / Heavy) ----------

        [Test]
        public void 단일_패턴은_한_기만_때린다()
        {
            // Rapid와 Heavy는 때릴 적을 고르는 방식이 같음 (스탯으로만 구분)
            foreach (AttackPattern pattern in new[] { AttackPattern.Rapid, AttackPattern.Heavy })
            {
                var board = BoardWith(MakeUnit(pattern, 10f, 1f, range: 100f));
                var combat = new CombatContext(board, MakeWave(MakeEnemy(1000f, 0f), 5, 0f, 100f));

                combat.Tick(0.05f);

                Assert.AreEqual(5, combat.RemainingEnemies);
                Assert.AreEqual(1, HitCount(combat), $"{pattern}가 두 기 이상 때렸다");
            }
        }

        // ---------- Multi ----------

        [Test]
        public void Multi는_사거리_안에서_최대_타겟_수까지_동시에_때린다()
        {
            var board = BoardWith(MakeUnit(AttackPattern.Multi, 10f, 1f, range: 100f, multiTargets: 3));
            var combat = new CombatContext(board, MakeWave(MakeEnemy(1000f, 0f), 5, 0f, 100f));

            combat.Tick(0.05f);

            Assert.AreEqual(3, HitCount(combat), "타겟 수만큼 동시에 맞아야 한다");
        }

        [Test]
        public void Multi는_앞선_적부터_고른다()
        {
            var board = BoardWith(MakeUnit(AttackPattern.Multi, 10f, 1f, range: 100f, multiTargets: 2));

            // 1초 간격으로 3기 (먼저 나온 쪽이 앞서 있음)
            var combat = new CombatContext(board, MakeWave(MakeEnemy(1000f, 1f), 3, 1f, 100f));

            Run(combat, 2.05f);

            Assert.AreEqual(3, combat.RemainingEnemies);
            Assert.Less(combat.Enemies[0].Hp, combat.Enemies[0].Definition.MaxHp, "가장 앞선 적이 안 맞았다");
            Assert.Less(combat.Enemies[1].Hp, combat.Enemies[1].Definition.MaxHp, "두 번째로 앞선 적이 안 맞았다");
            Assert.AreEqual(1000f, combat.Enemies[2].Hp, 0.001f, "가장 뒤진 적까지 맞았다");
        }

        [Test]
        public void Multi는_사거리_안이라도_첫_타겟에서_MultiSpread보다_먼_적은_제외한다()
        {
            // 트랙 절반(TrackLength/2)을 1초에 가는 속도라 1초 간격으로 스폰하면
            // 두 번째 발사 때 두 적이 트랙 반대편에 있어, 사거리 안이라도 서로 아주 멂
            var board = BoardWith(MakeUnit(
                AttackPattern.Multi, 10f, 1f, range: 100f, multiTargets: 2, multiSpread: 1f));
            var combat = new CombatContext(board, MakeWave(MakeEnemy(1000f, GridBoard.TrackLength / 2f), 2, 1f, 100f));

            Run(combat, 1.2f);

            Assert.AreEqual(1, HitCount(combat), "MultiSpread 밖의 적까지 함께 맞았다");
        }

        // ---------- Splash ----------

        [Test]
        public void Splash는_착탄_지점_반경_안을_함께_때린다()
        {
            var board = BoardWith(MakeUnit(AttackPattern.Splash, 10f, 1f, range: 100f, splashRadius: 1f));

            // 정지한 적 4기가 같은 지점에 겹쳐 있음
            var combat = new CombatContext(board, MakeWave(MakeEnemy(1000f, 0f), 4, 0f, 100f));

            combat.Tick(0.05f);

            Assert.AreEqual(4, HitCount(combat));
        }

        [Test]
        public void Splash는_유닛_사거리_밖의_적도_휘말리게_한다()
        {
            // 착탄 지점이 기준이라 사거리는 누구를 겨냥할지만 정함
            // 사거리 3이면 보드 중앙에서 닿는 구간은 트랙 거리 1.6~5.2뿐임
            var enemy = MakeEnemy(1000000f, 1f);
            var wave = MakeWave(enemy, 4, 1.5f, 100f);

            var splash = new CombatContext(
                BoardWith(MakeUnit(AttackPattern.Splash, 10f, 1f, range: 3f, splashRadius: 100f)), wave);
            var single = new CombatContext(
                BoardWith(MakeUnit(AttackPattern.Rapid, 10f, 1f, range: 3f)), wave);

            // 6초면 선두(트랙 거리 6.0)는 이미 사거리를 벗어났고, 뒤따르는 두 기가 사거리 안임
            Run(splash, 6f);
            Run(single, 6f);

            float splashAhead = splash.Enemies[0].Hp;
            float singleAhead = single.Enemies[0].Hp;

            Run(splash, 1f);
            Run(single, 1f);

            Assert.AreEqual(singleAhead, single.Enemies[0].Hp, 0.001f, "단일 타겟이 사거리 밖을 때렸다");
            Assert.Less(splash.Enemies[0].Hp, splashAhead, "사거리 밖이라고 폭발에서 빠졌다");
        }

        // ---------- Pierce ----------

        [Test]
        public void Pierce는_타겟_뒤로_관통한다()
        {
            var board = BoardWith(MakeUnit(AttackPattern.Pierce, 10f, 1f, range: 100f, pierceLength: 2.5f));

            // 속도 1, 1초 간격이라 트랙 위에서 서로 1만큼 뒤짐 (관통 길이 2.5면 뒤의 두 기까지 닿음)
            var combat = new CombatContext(board, MakeWave(MakeEnemy(1000f, 1f), 4, 1f, 100f));

            Run(combat, 3.05f);

            Assert.AreEqual(4, combat.RemainingEnemies);
            Assert.AreEqual(3, HitCount(combat), "관통 길이 안의 적이 전부 맞아야 한다");
            Assert.AreEqual(1000f, combat.Enemies[3].Hp, 0.001f, "관통 길이 밖까지 맞았다");
        }

        // ---------- 적 타입 ----------

        CombatContext ShotgunScene(params float[] distances)
        {
            var combat = new CombatContext(new GridBoard(),
                MakeWave(MakeEnemy(1000f, 1f), distances.Length, 0f, 100f));
            combat.Tick(0f);
            for (int i = 0; i < distances.Length; i++) combat.Enemies[i].Move(distances[i]);
            return combat;
        }

        static void FireAt(CombatContext combat, UnitInstance unit, Vector2 origin, int target = 0)
        {
            typeof(CombatContext).GetMethod("Fire", System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic).Invoke(combat,
                    new object[] { 0, origin, unit, combat.Enemies[target] });
        }

        [Test]
        public void Shotgun은_5발을_쏘고_동일_대상은_3발까지만_맞는다()
        {
            var combat = ShotgunScene(2f);
            var unit = new UnitInstance(MakeUnit(AttackPattern.Shotgun, 12f, 1f, 2.1f));
            FireAt(combat, unit, combat.Enemies[0].Position - Vector2.up * 0.5f);
            Assert.AreEqual(964f, combat.Enemies[0].Hp);
            Assert.AreEqual(5, combat.RecentPellets.Count);
            Assert.AreEqual(1, combat.RecentHits.Count);
            Assert.AreEqual(0, combat.RecentPierces.Count);
            combat.Tick(0.6f);
            Assert.AreEqual(0, combat.RecentPellets.Count);
        }

        [Test]
        public void Shotgun은_부채꼴_안의_여러_적을_맞히고_바깥은_제외한다()
        {
            // 트랙 위쪽 직선: x=0, -0.35, +0.35, +0.8
            var combat = ShotgunScene(2f, 1.65f, 2.35f, 2.8f);
            var unit = new UnitInstance(MakeUnit(AttackPattern.Shotgun, 12f, 1f, 2.1f));
            FireAt(combat, unit, combat.Enemies[0].Position - Vector2.up);
            Assert.Less(combat.Enemies[0].Hp, 1000f);
            Assert.Less(combat.Enemies[1].Hp, 1000f);
            Assert.Less(combat.Enemies[2].Hp, 1000f);
            Assert.AreEqual(1000f, combat.Enemies[3].Hp);
            float damage = 0f;
            foreach (var enemy in combat.Enemies) damage += 1000f - enemy.Hp;
            Assert.LessOrEqual(damage, 60f);
        }

        [Test]
        public void Shotgun은_가까운_적을_관통하지_않는다()
        {
            var combat = ShotgunScene(1f, 2f);
            var unit = new UnitInstance(MakeUnit(AttackPattern.Shotgun, 12f, 1f, 2.1f));
            FireAt(combat, unit, combat.Enemies[0].Position - Vector2.right * 0.4f, 1);
            Assert.AreEqual(964f, combat.Enemies[0].Hp);
            Assert.AreEqual(1000f, combat.Enemies[1].Hp);
        }

        [Test]
        public void Shotgun은_사거리_밖과_후방을_맞히지_않는다()
        {
            var combat = ShotgunScene(2f, 1f);
            var unit = new UnitInstance(MakeUnit(AttackPattern.Shotgun, 12f, 1f, 0.5f));
            FireAt(combat, unit, combat.Enemies[0].Position - Vector2.right * 0.6f);
            Assert.AreEqual(0, HitCount(combat));
        }

        [Test]
        public void 유닛_에셋에_패턴_수치가_비어_있지_않다()
        {
            // 기존 에셋에 [SerializeField] 필드를 새로 넣으면 C# 초기값이 아니라 0이 들어감
            string[] guids = AssetDatabase.FindAssets("t:UnitDefinition");
            Assert.Greater(guids.Length, 0);

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var unit = AssetDatabase.LoadAssetAtPath<UnitDefinition>(path);

                Assert.GreaterOrEqual(unit.MultiTargets, 1, $"{unit.name}의 multiTargets가 비었다");
                Assert.Greater(unit.MultiSpread, 0f, $"{unit.name}의 multiSpread가 비었다");
                Assert.Greater(unit.SplashRadius, 0f, $"{unit.name}의 splashRadius가 비었다");
                Assert.Greater(unit.PierceLength, 0f, $"{unit.name}의 pierceLength가 비었다");
                Assert.Greater(unit.AttacksPerSecond, 0f, $"{unit.name}의 공격속도가 비었다");
            }
        }
    }
}
