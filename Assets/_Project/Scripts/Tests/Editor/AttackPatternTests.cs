using System.Collections.Generic;
using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * AttackPatternTests
     *
     * 공격 패턴 6종이 때릴 적을 제대로 고르는지 검증함
     * 다루는 것 - 패턴별 대상 선택, 적 타입 값, 에셋 값 누락
     */
    public class AttackPatternTests
    {
        readonly List<ScriptableObject> created = new List<ScriptableObject>();

        T Make<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            created.Add(asset);
            return asset;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < created.Count; i++)
            {
                Object.DestroyImmediate(created[i]);
            }

            created.Clear();
        }

        UnitDefinition MakeUnit(
            AttackPattern pattern,
            float attackPower,
            float attacksPerSecond,
            float range,
            int multiTargets = 2,
            float multiSpread = 100f,
            float splashRadius = 1f,
            float pierceLength = 2f)
        {
            var unit = Make<UnitDefinition>();
            var so = new SerializedObject(unit);
            so.FindProperty("id").stringValue = "test_unit";
            so.FindProperty("displayName").stringValue = "Test Unit";
            so.FindProperty("attackPower").floatValue = attackPower;
            so.FindProperty("attacksPerSecond").floatValue = attacksPerSecond;
            so.FindProperty("range").floatValue = range;
            so.FindProperty("attackPattern").enumValueIndex = (int)pattern;
            so.FindProperty("multiTargets").intValue = multiTargets;
            so.FindProperty("multiSpread").floatValue = multiSpread;
            so.FindProperty("splashRadius").floatValue = splashRadius;
            so.FindProperty("pierceLength").floatValue = pierceLength;

            var multipliers = so.FindProperty("starMultipliers");
            multipliers.arraySize = 3;
            multipliers.GetArrayElementAtIndex(0).floatValue = 1f;
            multipliers.GetArrayElementAtIndex(1).floatValue = 2f;
            multipliers.GetArrayElementAtIndex(2).floatValue = 4f;

            so.ApplyModifiedPropertiesWithoutUndo();
            return unit;
        }

        EnemyDefinition MakeEnemy(float maxHp, float moveSpeed)
        {
            var enemy = Make<EnemyDefinition>();
            var so = new SerializedObject(enemy);
            so.FindProperty("id").stringValue = "test_enemy";
            so.FindProperty("displayName").stringValue = "Test Enemy";
            so.FindProperty("maxHp").floatValue = maxHp;
            so.FindProperty("moveSpeed").floatValue = moveSpeed;
            so.ApplyModifiedPropertiesWithoutUndo();
            return enemy;
        }

        // interval이 0이면 전부 같은 시각에 같은 지점으로 나옴 (뭉친 무리를 만들 때 씀)
        WaveDefinition MakeWave(EnemyDefinition enemy, int count, float interval, float timeLimit)
        {
            var wave = Make<WaveDefinition>();
            var so = new SerializedObject(wave);
            so.FindProperty("waveNumber").intValue = 1;
            so.FindProperty("timeLimit").floatValue = timeLimit;

            var entries = so.FindProperty("entries");
            entries.arraySize = 1;
            var entry = entries.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("count").intValue = count;
            entry.FindPropertyRelative("interval").floatValue = interval;
            entry.FindPropertyRelative("startDelay").floatValue = 0f;

            so.ApplyModifiedPropertiesWithoutUndo();
            return wave;
        }

        // step 간격으로 Tick을 반복함, 전투가 끝나면 멈춤
        static void Run(CombatContext combat, float seconds, float step = 0.05f)
        {
            // 0.05를 여러 번 더하면 float 오차로 합이 seconds에 살짝 못 미칠 수 있음
            // 그래서 한 step 더 돌려 제한시간 판정을 확실히 지나게 함
            int steps = Mathf.CeilToInt(seconds / step) + 1;

            for (int i = 0; i < steps && combat.Outcome == CombatOutcome.InProgress; i++)
            {
                combat.Tick(step);
            }
        }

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
                    new object[] { origin, unit, combat.Enemies[target] });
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
        public void Shotgun은_성급_피해량을_적용한다()
        {
            var combat = ShotgunScene(2f);
            var unit = UnitInstance.Restore(MakeUnit(AttackPattern.Shotgun, 12f, 1f, 2.1f), 2);
            FireAt(combat, unit, combat.Enemies[0].Position - Vector2.up * 0.5f);
            Assert.AreEqual(928f, combat.Enemies[0].Hp);
        }

        [Test]
        public void 스트레이트는_산탄_밸런스를_사용한다()
        {
            var unit = AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Project/Data/Units/Unit_Breacher.asset");
            Assert.AreEqual("straight", unit.Id);
            Assert.AreEqual("스트레이트 브리처", unit.DisplayName);
            Assert.AreEqual(AttackPattern.Shotgun, unit.Pattern);
            Assert.AreEqual(28f, unit.AttackPower);
            Assert.AreEqual(1.5f, unit.AttacksPerSecond);
            Assert.AreEqual(5, unit.PelletCount);
            Assert.AreEqual(3, unit.MaxPelletsPerTarget);
            Assert.Greater(unit.Range, GridBoard.TrackHalfHeight);
        }

        [Test]
        public void 적_타입에_Runner와_Tank가_있다()
        {
            // 에셋이 EnemyType을 정수로 저장하므로 값 순서가 바뀌면 기존 적 에셋의 분류가 바뀜
            // 새 값은 맨 뒤에 붙여야 함
            Assert.AreEqual(0, (int)EnemyType.Normal);
            Assert.AreEqual(1, (int)EnemyType.Swarm);
            Assert.AreEqual(2, (int)EnemyType.Boss);
            Assert.AreEqual(3, (int)EnemyType.Runner);
            Assert.AreEqual(4, (int)EnemyType.Tank);
        }

        // ---------- 에셋 가드 ----------

        [Test]
        public void 유닛_에셋에_패턴_수치가_비어_있지_않다()
        {
            // 기존 에셋에 [SerializeField] 필드를 새로 넣으면 C# 초기값이 아니라 0이 들어감
            string[] guids = AssetDatabase.FindAssets("t:UnitDefinition");

            Assert.AreEqual(17, guids.Length, "족보 유닛 13종과 조합 전용 키커·스플릿 팟·커뮤니티·체크레이즈 4종");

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
