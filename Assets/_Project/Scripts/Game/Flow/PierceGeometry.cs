using UnityEngine;

namespace PokerDefense.Game
{
    // 직선 관통 판정과 탄광이 같은 총구·종점을 쓰게 하는 계산 모음
    public static class PierceGeometry
    {
        public const float HitRadius = 0.28f;

        public static Vector2 Muzzle(UnitDefinition unit, Vector2 origin, AimDirection direction)
        {
            var offsets = unit.MuzzlesFor(direction);
            if (offsets == null || offsets.Length == 0)
                return origin;
            var offset = offsets[0];
            if (direction == AimDirection.Left) offset.x = -offset.x;
            return origin + offset;
        }

        public static Vector2 End(Vector2 muzzle, Vector2 target, float continuation)
        {
            return target + (target - muzzle).normalized * Mathf.Max(0, continuation);
        }

        public static bool Contains(Vector2 muzzle, Vector2 end, Vector2 point)
        {
            var delta = end - muzzle;
            float length = delta.magnitude;
            if (length < 0.0001f)
                return false;
            var direction = delta / length;
            float along = Vector2.Dot(point - muzzle, direction);
            return along >= 0 && along <= length
                && (point - muzzle - direction * along).sqrMagnitude <= HitRadius * HitRadius;
        }
    }
}
