using System.Collections.Generic;
using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * CombatTests
     *
     * CombatContext.Tick이 시간을 인자로 받으므로 씬 없이 웨이브 전투 한 번을 통째로 돌려 볼 수 있음
     * 다루는 것 - 이동, 스폰, 공격, 딜미터, 연출 기록, 결과 판정
     */
    public class CombatTests
    {
        readonly TestAssets assets = new TestAssets();

        [TearDown]
        public void TearDown() => assets.Dispose();

        static void Run(CombatContext combat, float seconds) => TestAssets.Run(combat, seconds);

        // 슬롯 7(보드 중앙)에 유닛 하나만 세운 보드
        static GridBoard BoardWith(UnitInstance unit)
        {
            var board = new GridBoard();
            board.TryPlace(7, unit);
            return board;
        }

        // ---------- 이동과 스폰 ----------

        [Test]
        public void 적은_트랙을_따라_나아가고_한_바퀴를_넘어도_계속_돈다()
        {
            var enemy = new EnemyInstance(assets.Enemy(100f, GridBoard.TrackLength));

            enemy.Move(0.5f);
            Assert.AreEqual(0.5f, enemy.Progress, 0.0001f, "트랙 길이만큼의 속도면 1초에 한 바퀴다");

            enemy.Move(2f);
            Assert.AreEqual(2.5f, enemy.Progress, 0.0001f, "진행도는 바퀴 수를 포함해 누적된다");
        }

        [Test]
        public void 스폰은_데이터의_수량과_간격을_따른다()
        {
            var combat = new CombatContext(new GridBoard(), assets.Wave(assets.Enemy(1000f, 0f), 3, interval: 1f));

            combat.Tick(0.1f);
            Assert.AreEqual(1, combat.RemainingEnemies, "0초에 첫 마리");

            Run(combat, 1f);
            Assert.AreEqual(2, combat.RemainingEnemies, "1초에 둘째");

            Run(combat, 1f);
            Assert.AreEqual(3, combat.RemainingEnemies, "2초에 셋째");

            Run(combat, 5f);
            Assert.AreEqual(3, combat.RemainingEnemies, "예정된 3마리를 넘지 않는다");
        }

        [Test]
        public void 무리_크기만큼_붙어_나오고_체력_배율이_곱해진다()
        {
            var wave = assets.Wave(assets.Enemy(100f, 0f), 5, interval: 2f);
            var so = new SerializedObject(wave);
            var entry = so.FindProperty("entries").GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("packSize").intValue = 3;
            entry.FindPropertyRelative("hpMultiplier").floatValue = 2.5f;
            so.ApplyModifiedPropertiesWithoutUndo();
            var combat = new CombatContext(new GridBoard(), wave);

            Run(combat, 1f);
            Assert.AreEqual(3, combat.RemainingEnemies, "첫 무리 3마리가 1초 안에 나온다");

            Run(combat, 1.5f);
            Assert.AreEqual(5, combat.RemainingEnemies, "2초 뒤 남은 2마리가 다음 무리로 나온다");

            Assert.AreEqual(250f, combat.Enemies[0].Hp, 0.001f, "에셋 체력 100에 배율 2.5를 곱한다");
            Assert.AreEqual(250f, combat.Enemies[0].MaxHp, 0.001f);
        }

        [Test]
        public void 전투_기록은_같은_유닛도_슬롯별로_구분하고_초과_피해를_제외한다()
        {
            var definition = assets.Unit(60f, range: 100f);
            var board = BoardWith(new UnitInstance(definition));
            board.TryPlace(8, new UnitInstance(definition));
            board.TryPlace(9, new UnitInstance(definition));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(100f, 0f), 1));
            Run(combat, 1f);

            var record = new RunJournal.WaveRecord(1, board, combat);
            Assert.AreEqual(3, record.board.Count);
            Assert.AreEqual(7, record.board[0].slot);
            Assert.AreEqual(60f, record.board[0].damage);
            Assert.AreEqual(40f, record.board[1].damage);
            Assert.AreEqual(0f, record.board[2].damage);
            Assert.IsEmpty(record.remainingEnemies);
            Assert.AreEqual(0f, record.remainingHp);

            var summary = new GameFlowController.RoundSummary(1, 0, 0, combat);
            Assert.IsTrue(summary.Cleared);
            Assert.AreEqual(combat.ElapsedTime, summary.Elapsed);
            Assert.Less(summary.Elapsed, summary.TimeLimit);
            Assert.AreEqual(0f, summary.RemainingMaxHp);
            Assert.AreEqual(100f, summary.Damage[0].Amount);
        }

        [Test]
        public void 전투_기록은_생존한_적과_등장_전인_적의_체력을_구분해_저장한다()
        {
            var board = BoardWith(new UnitInstance(assets.Unit(30f, range: 100f)));
            var wave = assets.Wave(assets.Enemy(100f, 0f), 2, interval: 10f, timeLimit: 0.5f);
            var so = new SerializedObject(wave);
            so.FindProperty("entries").GetArrayElementAtIndex(0).FindPropertyRelative("hpMultiplier").floatValue = 2f;
            so.ApplyModifiedPropertiesWithoutUndo();
            var combat = new CombatContext(board, wave);
            Run(combat, 1f);

            string json = UnityEngine.JsonUtility.ToJson(new RunJournal.WaveRecord(99, board, combat));
            var record = UnityEngine.JsonUtility.FromJson<RunJournal.WaveRecord>(json);
            Assert.AreEqual(99, record.wave);
            Assert.AreEqual("TimedOut", record.outcome);
            Assert.AreEqual(30f, record.board[0].damage);
            Assert.AreEqual(2, record.remainingEnemies.Count);
            Assert.IsFalse(record.remainingEnemies[0].pending);
            Assert.AreEqual(170f, record.remainingEnemies[0].hp);
            Assert.AreEqual(200f, record.remainingEnemies[0].maxHp);
            Assert.IsTrue(record.remainingEnemies[1].pending);
            Assert.AreEqual(200f, record.remainingEnemies[1].hp);
            Assert.AreEqual(370f, record.remainingHp);

            var summary = new GameFlowController.RoundSummary(99, 2, 0, combat);
            Assert.AreEqual(record.remainingHp, summary.RemainingHp);
            Assert.AreEqual(400f, summary.RemainingMaxHp);
            Assert.AreEqual(0.5f, summary.Elapsed);
            Assert.AreEqual(2, summary.EnemiesLeft);
            Assert.IsFalse(summary.Cleared);
        }

        [Test]
        public void 라이프_피해는_남은_적의_체력_비율을_더해_올린다()
        {
            // 첫 무리 3마리, 10초 뒤 둘째 무리 3마리 (둘째 무리는 등장 전에 시간 초과)
            var wave = assets.Wave(assets.Enemy(100f, 0f), 6, interval: 10f, timeLimit: 2f);
            var so = new SerializedObject(wave);
            so.FindProperty("entries").GetArrayElementAtIndex(0).FindPropertyRelative("packSize").intValue = 3;
            so.ApplyModifiedPropertiesWithoutUndo();
            var combat = new CombatContext(new GridBoard(), wave);
            Run(combat, 1f);
            Assert.AreEqual(3, combat.RemainingEnemies, "첫 무리 3마리는 1초 안에 나온다");

            foreach (var enemy in combat.Enemies)
            {
                enemy.TakeDamage(80f);
            }
            Run(combat, 2f);

            Assert.AreEqual(CombatOutcome.TimedOut, combat.Outcome);
            Assert.AreEqual(6, combat.UnresolvedEnemies);
            Assert.AreEqual(4, combat.LifeDamage, "0.2 × 3 + 등장 전 3 = 3.6 → 4");

            var almostDead = new CombatContext(new GridBoard(), assets.Wave(assets.Enemy(100f, 0f), 1, timeLimit: 0.5f));
            almostDead.Tick(0.1f);
            almostDead.Enemies[0].TakeDamage(99.99f);
            Run(almostDead, 1f);
            Assert.AreEqual(1, almostDead.LifeDamage, "처치하지 못한 적이 있으면 최소 1");
        }

        [Test]
        public void 다음_웨이브는_유닛별로_마지막_방향만_이어받는다()
        {
            var definition = assets.Unit(100f, range: 100f);
            var unit = new UnitInstance(definition);
            var board = BoardWith(unit);
            var wave = assets.Wave(assets.Enemy(10f, 0f), 1);
            var first = new CombatContext(board, wave);
            Run(first, 1f);
            var direction = first.AimOf(unit);
            Assert.AreNotEqual(AimDirection.Down, direction);

            Assert.IsTrue(board.TryMoveSlot(7, 8));
            var newcomer = new UnitInstance(definition);
            board.TryPlace(7, newcomer);
            var next = new CombatContext(board, wave, first);
            Assert.AreEqual(direction, next.AimOf(unit));
            Assert.AreEqual(AimDirection.Down, next.AimOf(newcomer));
            Assert.AreEqual(0, next.ShotCountOf(unit));
            Assert.AreEqual(-1f, next.SecondsSinceShot(unit));
            Run(next, 1f);
            Assert.AreEqual(0, next.ShotCountOf(unit));
            Assert.AreEqual(direction, new CombatContext(board, wave, next).AimOf(unit));
        }

        [Test]
        public void 전투_요약의_총_피해에는_퇴장한_유닛도_포함된다()
        {
            var board = BoardWith(new UnitInstance(assets.Unit(40f, range: 100f)));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(100f, 0f), 1, timeLimit: 1f));
            combat.Tick(0.1f);
            board.ClearAt(7);
            Run(combat, 1f);

            var summary = new GameFlowController.RoundSummary(1, 1, 0, combat);
            Assert.IsEmpty(summary.Damage);
            Assert.AreEqual(40f, summary.TotalDamage);
            Assert.AreEqual(60f, summary.RemainingHp);
            var stats = new RunStats();
            combat.RecordRunDamage(stats);
            Assert.AreEqual(40d, stats.RankedDamage()[0].amount);
        }

        // ---------- 공격 ----------

        [Test]
        public void 사거리_밖의_적은_피해를_받지_않는다()
        {
            var board = BoardWith(new UnitInstance(assets.Unit(50f, range: 0.1f)));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(100f, 0f), 1));

            Run(combat, 5f);

            Assert.AreEqual(100f, combat.Enemies[0].Hp, 0.001f, "사거리 밖인데 맞았다");
        }

        [Test]
        public void 사거리_안의_적은_공격속도만큼_맞는다()
        {
            var board = BoardWith(new UnitInstance(assets.Unit(10f, range: 100f)));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(1000f, 0f), 1));

            // 0초에 1발, 이후 1초마다 1발 -> 3.05초면 4발
            Run(combat, 3.05f);

            Assert.AreEqual(1000f - 40f, combat.Enemies[0].Hp, 0.001f);
        }

        [Test]
        public void 체력_우선_유닛은_앞선_적보다_체력이_많은_적을_겨눈다()
        {
            // 0초에 앞선 적을 맞혀 900으로 만든 뒤, 2초에 뒤따라온 1000짜리 적이 있을 때 누구를 쏘는지 봄
            foreach (bool highestHp in new[] { false, true })
            {
                UnitDefinition definition = assets.Unit(100f, attacksPerSecond: 0.5f, range: 100f);
                var so = new SerializedObject(definition);
                so.FindProperty("targetHighestHp").boolValue = highestHp;
                so.ApplyModifiedPropertiesWithoutUndo();
                var combat = new CombatContext(BoardWith(new UnitInstance(definition)), assets.Wave(assets.Enemy(1000f, 0.5f), 2, 1f));

                Run(combat, 2.05f);

                Assert.AreEqual(highestHp ? 900f : 800f, combat.Enemies[0].Hp, 0.001f, $"앞선 적 highestHp={highestHp}");
                Assert.AreEqual(highestHp ? 900f : 1000f, combat.Enemies[1].Hp, 0.001f, $"뒤따른 적 highestHp={highestHp}");
            }
        }

        [Test]
        public void 공격_간격이_Tick으로_나누어떨어지지_않아도_공격속도가_유지된다()
        {
            // 초당 3.9회(약 0.256초 간격)를 0.05초 Tick으로 9.5초 돌림
            // 0초·0.256초·…·9.487초에 쏴서 38발이어야 함
            // 늦게 쏜 만큼을 다음 쿨타임에서 빼지 않으면 6 Tick(0.3초)마다 쏘게 되어 32발에 그침
            var unit = new UnitInstance(assets.Unit(1f, attacksPerSecond: 3.9f, range: 100f));
            var combat = new CombatContext(BoardWith(unit), assets.Wave(assets.Enemy(1000000f, 0f), 1));

            for (int i = 0; i < 190; i++)
            {
                combat.Tick(0.05f);
            }

            Assert.AreEqual(38, combat.ShotCountOf(unit));
        }

        [Test]
        public void 전투_중에_유닛을_옮겨도_연사가_되지_않는다()
        {
            // 쿨타임을 슬롯으로 들고 있으면 빈 칸으로 옮길 때마다 쿨타임 0을 물려받아 이동만으로 연사가 됨
            var unit = assets.Unit(10f, range: 100f);
            var wave = assets.Wave(assets.Enemy(1000000f, 0f), 1, timeLimit: 1000f);

            var still = new GridBoard();
            still.TryPlace(0, new UnitInstance(unit));
            var stillCombat = new CombatContext(still, wave);

            var moving = new GridBoard();
            moving.TryPlace(0, new UnitInstance(unit));
            var movingCombat = new CombatContext(moving, wave);

            int at = 0;

            for (int i = 0; i < 100; i++)
            {
                stillCombat.Tick(0.1f);
                movingCombat.Tick(0.1f);

                int next = (at + 1) % GridBoard.SlotCount;
                if (moving.TryMoveSlot(at, next))
                {
                    at = next;
                }
            }

            Assert.AreEqual(stillCombat.Enemies[0].Hp, movingCombat.Enemies[0].Hp, 0.001f, "이동한 쪽이 더 때렸다");
        }

        [Test]
        public void 같은_Tick에_먼저_쓰러진_적은_다음_유닛이_겨누지_않는다()
        {
            // 한 방에 죽는 적 2기가 같은 자리에 나옴, 두 유닛이 같은 Tick에 쏘면 한 기씩 맡아야 함
            UnitDefinition definition = assets.Unit(10f, 1f, 100f);
            var board = new GridBoard();
            board.TryPlace(0, new UnitInstance(definition));
            board.TryPlace(1, new UnitInstance(definition));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(5f, 0.1f), 2));

            combat.Tick(0.05f);

            Assert.AreEqual(0, combat.RemainingEnemies, "두 번째 유닛이 남은 적을 쏜다");
            Assert.AreEqual(CombatOutcome.Cleared, combat.Outcome);
        }

        // ---------- 딜미터 ----------

        [Test]
        public void 딜미터는_깎은_HP만_세고_같은_유닛_같은_성급을_합쳐_피해_순으로_모은다()
        {
            // 공격력 30 두 기가 HP 50인 적을 같은 Tick에 쏘면 두 번째는 남은 20만 들어감 (합 50)
            // 사거리 밖 유닛은 못 쐈어도 0으로 나오고, 성급이 다르면 따로 나옴
            UnitDefinition shooter = assets.Unit(30f, range: 100f);
            UnitDefinition idle = assets.Unit(50f, range: 0.1f, id: "idle");
            var first = new UnitInstance(shooter);
            var board = new GridBoard();
            board.TryPlace(0, UnitInstance.Restore(idle, 1));
            board.TryPlace(3, UnitInstance.Restore(idle, 2));
            board.TryPlace(6, first);
            board.TryPlace(7, new UnitInstance(shooter));

            var combat = new CombatContext(board, assets.Wave(assets.Enemy(50f, 0f), 1));
            Run(combat, 1f);

            List<CombatContext.UnitDamage> damage = combat.CollectDamage();
            Assert.AreEqual(CombatOutcome.Cleared, combat.Outcome);
            Assert.AreEqual(3, damage.Count);
            Assert.AreEqual(0.6f, combat.DamageShareOf(first).Value, 0.001f);
            Assert.AreEqual(0.4f, combat.DamageShareOf(board[7]).Value, 0.001f);
            Assert.AreEqual(0f, combat.DamageShareOf(board[0]).Value);
            Assert.IsNull(combat.DamageShareOf(new UnitInstance(shooter)));
            Assert.AreSame(first, damage[0].Unit, "피해가 큰 쪽이 앞이고 대표는 앞 칸 유닛");
            Assert.AreEqual(2, damage[0].Count);
            Assert.AreEqual(50f, damage[0].Amount, 0.001f, "적 HP보다 큰 피해까지 셌다");
            Assert.AreEqual(0f, damage[1].Amount);
            Assert.AreEqual(1, damage[1].Unit.Star, "같으면 칸 번호 순");
            Assert.AreEqual(2, damage[2].Unit.Star);
        }

        // ---------- 결과 판정 ----------

        [Test]
        public void 제한시간_안에_전멸시키면_클리어다()
        {
            var board = BoardWith(new UnitInstance(assets.Unit(100f, attacksPerSecond: 5f, range: 100f)));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(100f, 0f), 3, 0.5f, 30f));

            Run(combat, 30f);

            Assert.AreEqual(CombatOutcome.Cleared, combat.Outcome);
            Assert.AreEqual(0, combat.RemainingEnemies);
            Assert.Less(combat.ElapsedTime, 30f);
        }

        [Test]
        public void 전멸시키면_남은_스폰을_앞당겨_바로_내보낸다()
        {
            // 0초에 1기, 10초에 1기지만 첫 적을 잡으면 둘째 적이 바로 나옴
            var board = BoardWith(new UnitInstance(assets.Unit(1000f, attacksPerSecond: 5f, range: 100f)));
            var combat = new CombatContext(board, assets.Wave(assets.Enemy(100f, 0f), 2, 10f, 30f));

            Run(combat, 5f);

            Assert.AreEqual(CombatOutcome.Cleared, combat.Outcome);
            Assert.Less(combat.ElapsedTime, 10f, "둘째 적의 원래 스폰 시각을 기다리지 않는다");
            Assert.AreEqual(-1f, combat.SecondsToNextSpawn, "더 나올 적이 없다");
        }

        [Test]
        public void 적이_남아_있으면_스폰_간격은_그대로다()
        {
            // 유닛이 없어 첫 적이 살아 있으므로 둘째 적은 원래 시각인 10초에 나옴
            var combat = new CombatContext(new GridBoard(), assets.Wave(assets.Enemy(100f, 0f), 2, 10f, 30f));

            Run(combat, 5f);

            Assert.AreEqual(1, combat.RemainingEnemies);
            Assert.AreEqual(10f - combat.ElapsedTime, combat.SecondsToNextSpawn, 0.001f);
        }

        [Test]
        public void 제한시간을_넘기면_시간_초과고_안_나온_적도_잔여로_친다()
        {
            // 유닛이 없어 적이 죽지 않음, 제한시간이 스폰보다 먼저 끝나면 안 나온 적도 라이프를 깎음
            var combat = new CombatContext(new GridBoard(), assets.Wave(assets.Enemy(100f, 0f), 5, 10f, 1f));

            Run(combat, 5f);

            Assert.AreEqual(CombatOutcome.TimedOut, combat.Outcome);
            Assert.AreEqual(1, combat.RemainingEnemies, "1마리만 나왔다");
            Assert.AreEqual(5, combat.UnresolvedEnemies, "안 나온 4마리도 잔여로 친다");
        }
    }
}
