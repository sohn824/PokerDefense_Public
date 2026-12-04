using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.UI;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    public class StraightPierceTests
    {
        UnitDefinition Unit => AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Project/Data/Units/Unit_CheckRaise.asset");

        [Test]
        public void ForwardLineIncludesAlignedTargetsAndExcludesRearSideAndBeyondEnd()
        {
            var end = PierceGeometry.End(Vector2.zero, new Vector2(2, 0), 5.5f);
            Assert.AreEqual(new Vector2(7.5f, 0), end);
            Assert.IsTrue(PierceGeometry.Contains(Vector2.zero, end, new Vector2(1, 0)));
            Assert.IsTrue(PierceGeometry.Contains(Vector2.zero, end, new Vector2(5, 0.2f)));
            Assert.IsFalse(PierceGeometry.Contains(Vector2.zero, end, new Vector2(5, 1)));
            Assert.IsFalse(PierceGeometry.Contains(Vector2.zero, end, new Vector2(-1, 0)));
            Assert.IsFalse(PierceGeometry.Contains(Vector2.zero, end, new Vector2(8, 0)));
        }

        [Test]
        public void CheckRaisePiercesNearbyAlignedEnemiesButNotAroundTrackCorner()
        {
            Assert.IsTrue(Unit.StraightPierce);
            using (var assets = new TestAssets())
            {
                var enemy = assets.Enemy(10000, 1);
                var board = new GridBoard();
                var combat = new CombatContext(board, assets.Wave(enemy, 3));
                combat.Tick(0.01f);
                combat.Enemies[0].Move(8);
                combat.Enemies[1].Move(7.85f);
                combat.Enemies[2].Move(4);
                int closest = 0;
                for (int i = 1; i < GridBoard.SlotCount; i++)
                    if (Vector2.Distance(GridBoard.SlotToLocalPosition(i), combat.Enemies[0].Position)
                        < Vector2.Distance(GridBoard.SlotToLocalPosition(closest), combat.Enemies[0].Position)) closest = i;
                board.TryPlace(closest, new UnitInstance(Unit));
                combat.Tick(0.01f);
                Assert.AreEqual(10000 - Unit.AttackPower, combat.Enemies[0].Hp);
                Assert.AreEqual(10000 - Unit.AttackPower, combat.Enemies[1].Hp);
                Assert.AreEqual(10000, combat.Enemies[2].Hp, "트랙상 관통 길이 안이어도 직선 밖이면 빗나감");
                Assert.AreEqual(1, combat.RecentPierces.Count);
                combat.Tick(1);
                Assert.AreEqual(10000 - Unit.AttackPower, combat.Enemies[0].Hp);
            }
        }

        [Test]
        public void SniperEffectsHaveNoCurvedLineAndClearAllFragments()
        {
            var root = new GameObject("SniperEffectsTest");
            try
            {
                var effects = new ShotEffects(root.transform, null);
                effects.SpawnBeam(Unit, Vector2.zero, AimDirection.Right, new Vector2(2, 0));
                effects.SpawnSniperImpact(new Vector2(2, 0));
                Assert.IsEmpty(root.GetComponentsInChildren<LineRenderer>());
                bool hasImpact = false;
                foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>())
                    if (sr.enabled && sr.name == "SniperImpactSpark") hasImpact = true;
                Assert.IsTrue(hasImpact);
                effects.Clear(); effects.Tick();
                foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>()) Assert.IsFalse(sr.enabled);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
