using System;

namespace PokerDefense.Game
{
    /**
     * UnitInstance
     *
     * 보드 위 유닛 1기의 종류(Definition)와 성급(Star)을 담는 불변 객체
     * 승급해도 이 객체는 그대로 두고, Promoted로 만든 새 객체(성급 + 1)를 GridBoard가 슬롯에 넣음
     * 예) 3번 칸의 A(★1)에 같은 유닛 B(★1)를 놓으면 A.Promoted()로 C(★2)를 만들어 3번 칸에 넣음
     * A·B는 ★1 그대로 보드에서 빠짐
     *
     * 불변으로 둔 이유 - 여러 곳이 이 객체를 참조로 들고 있음
     * 값을 직접 고치면 들고 있는 모든 곳의 값이 한꺼번에 바뀜
     * 그래서 값은 고칠 수 없게 하고, 바뀌어야 하면 새 객체를 만듦
     * -> 기존 참조는 예전 값을 그대로 보고, 새 객체와는 참조가 달라 ==로 바뀐 것을 바로 알 수 있음
     */
    public sealed class UnitInstance
    {
        // 새 유닛의 내부 Star는 1로 시작함 (조합 전용에는 성급 의미가 없고, definition이 null이면 예외)
        public UnitInstance(UnitDefinition definition) : this(definition, 1)
        {
        }

        // 이어하기 - 저장해 둔 종류·성급으로 유닛을 다시 만듦
        // 성급이 1~MaxStar 밖이거나 조합 전용의 저장값이 1이 아니면 예외
        public static UnitInstance Restore(UnitDefinition definition, int star)
        {
            if (star < 1 || star > UnitDefinition.MaxStar || (definition != null && definition.CombinationOnly && star != 1))
            {
                throw new ArgumentOutOfRangeException(nameof(star), $"성급은 1~{UnitDefinition.MaxStar}이어야 함: {star}");
            }

            return new UnitInstance(definition, star);
        }

        // 내부 Star를 지정하는 생성자 (기본 생성자·Promoted·Restore가 씀)
        UnitInstance(UnitDefinition definition, int star)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            Definition = definition;
            Star = star;
        }

        // 유닛 종류 (에셋)
        public UnitDefinition Definition { get; }

        // 성급 1~3 (조합 전용은 저장 호환용으로 1을 쓰며 화면 표시·스탯 배수에 쓰지 않음)
        public int Star { get; }

        // ★3 또는 조합 전용이면 true (더 머지하거나 승급권을 쓸 수 없음)
        public bool IsMaxStar => Definition.CombinationOnly || Star >= UnitDefinition.MaxStar;

        // 화면·로그용 등급 (조합 전용은 별 대신 전용 표기를 씀)
        public string GradeLabel => Definition.CombinationOnly ? "조합 전용" : new string('★', Star);
        public string DisplayLabel => Definition.DisplayName + " " + GradeLabel;

        // 공격력과 초당 공격 횟수에 둘 다 성급 배수를 곱하므로 DPS는 배수의 제곱만큼 오름
        // 예) ★3 배수가 2.25면 DPS는 2.25 × 2.25 ≈ 5.06배
        // 조합 전용은 성급 배수를 무시하고 정의된 고정 스탯을 씀
        public float AttackPower => Definition.AttackPower * (Definition.CombinationOnly ? 1f : Definition.MultiplierFor(Star));
        public float AttacksPerSecond => Definition.AttacksPerSecond * (Definition.CombinationOnly ? 1f : Definition.MultiplierFor(Star));

        // 사거리는 성급과 무관
        public float Range => Definition.Range;

        // other와 종류·성급이 같고, ★3이나 조합 전용이 아니면 true (other가 null이면 false)
        public bool CanMergeWith(UnitInstance other)
            => other != null
               && other.Definition == Definition
               && other.Star == Star
               && IsMaxStar == false;

        // 성급이 1 높은 새 객체를 돌려줌 (이 객체는 그대로, ★3·조합 전용이면 예외)
        public UnitInstance Promoted()
        {
            if (IsMaxStar) throw new InvalidOperationException("더 승급할 수 없는 유닛");
            return new UnitInstance(Definition, Star + 1);
        }

        // 로그용 표기 (예: 원페어 건슬링어 ★★, 키커 조합 전용; BalanceSimRunner가 씀)
        public override string ToString() => DisplayLabel;
    }
}
