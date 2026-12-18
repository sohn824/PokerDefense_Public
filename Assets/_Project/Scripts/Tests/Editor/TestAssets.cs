using System;
using System.Collections.Generic;
using PokerDefense.Game;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * TestAssets
     *
     * 테스트용 ScriptableObject를 메모리에만 만들고 Dispose에서 한꺼번에 지움
     * ScriptableObject는 new로 못 만들어 SerializedObject로 private 필드를 채움
     * 유닛의 랭크 배수는 ★1 / ★2 / ★3 = 1 / 2 / 4
     */
    public sealed class TestAssets : IDisposable
    {
        readonly List<ScriptableObject> created = new List<ScriptableObject>();

        public T Make<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            created.Add(asset);
            return asset;
        }

        public void Dispose()
        {
            for (int i = 0; i < created.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(created[i]);
            }

            created.Clear();
        }

        public UnitDefinition Unit(
            float attackPower,
            float attacksPerSecond = 1f,
            float range = 2f,
            AttackPattern pattern = AttackPattern.Rapid,
            string id = "test_unit",
            int multiTargets = 2,
            float multiSpread = 100f,
            float splashRadius = 1f,
            float pierceLength = 2f)
        {
            var unit = Make<UnitDefinition>();
            var so = new SerializedObject(unit);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("displayName").stringValue = id;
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

        public EnemyDefinition Enemy(float maxHp, float moveSpeed)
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
        public WaveDefinition Wave(EnemyDefinition enemy, int count, float interval = 0f, float timeLimit = 100f)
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
        // 0.05를 여러 번 더하면 float 오차로 합이 seconds에 살짝 못 미칠 수 있어 한 step 더 돌림
        public static void Run(CombatContext combat, float seconds, float step = 0.05f)
        {
            int steps = Mathf.CeilToInt(seconds / step) + 1;

            for (int i = 0; i < steps && combat.Outcome == CombatOutcome.InProgress; i++)
            {
                combat.Tick(step);
            }
        }
    }
}
