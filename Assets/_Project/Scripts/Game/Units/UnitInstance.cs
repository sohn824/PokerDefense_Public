using System;

namespace PokerDefense.Game
{
    /**
     * UnitInstance
     *
     * 보드 위 유닛 1기의 종류(Definition)와 랭크(Star)를 담는 불변 객체
     * 승급해도 이 객체는 그대로 두고, Promoted로 만든 새 객체(랭크 + 1)를 GridBoard가 슬롯에 넣음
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
        // 새 유닛은 ★1로 시작함 (랭크 없는 유닛은 0, definition이 null이면 예외)
        public UnitInstance(UnitDefinition definition)
            : this(definition, definition != null && definition.HasStars == false ? NoStar : 1)
        {
        }

        // 랭크 없는 유닛(조합 전용·특수)의 Star 값
        public const int NoStar = 0;

        // 이어하기 - 저장해 둔 종류·랭크로 유닛을 다시 만듦
        // 랭크 있는 유닛은 1~MaxStar 밖이면 예외
        // 랭크 없는 유닛은 0~MaxStar 밖이면 예외이고, 값은 버리고 NoStar로 만듦
        // (예전 저장의 조합 전용 1, 특수 족보 1~3도 이어서 씀)
        public static UnitInstance Restore(UnitDefinition definition, int star)
        {
            bool hasStars = definition == null || definition.HasStars;
            int min = hasStars ? 1 : NoStar;

            if (star < min || star > UnitDefinition.MaxStar)
            {
                throw new ArgumentOutOfRangeException(nameof(star), $"랭크는 {min}~{UnitDefinition.MaxStar}이어야 함: {star}");
            }

            return new UnitInstance(definition, hasStars ? star : NoStar);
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

        // 랭크 1~3 (랭크 없는 유닛은 NoStar)
        public int Star { get; }

        // 랭크가 있는 족보 유닛인지 (조합 전용·특수는 false)
        public bool HasStars => Definition.HasStars;

        // 머지로 랭크를 올릴 수 있는지 (랭크 없는 유닛과 ★3은 false)
        public bool CanPromote => HasStars && Star < UnitDefinition.MaxStar;

        // 화면·로그용 랭크 표기 (조합 전용·특수는 별 대신 전용 문구를 씀)
        public string GradeLabel => Definition.CombinationOnly ? Loc.T("unit.grade_combination_only") : Definition.Special ? Loc.T("unit.grade_special") : new string('★', Star);
        public string DisplayLabel => Definition.DisplayName + " " + GradeLabel;

        // 공격력과 초당 공격 횟수에 둘 다 랭크 배수를 곱하므로 DPS는 배수의 제곱만큼 오름
        // 예) ★3 배수가 2.25면 DPS는 2.25 × 2.25 ≈ 5.06배
        // 랭크 없는 유닛은 배수 없이 정의된 고정 스탯을 씀
        public float AttackPower => Definition.AttackPower * (HasStars ? Definition.MultiplierFor(Star) : 1f);
        public float AttacksPerSecond => Definition.AttacksPerSecond * (HasStars ? Definition.MultiplierFor(Star) : 1f);

        // 사거리는 랭크와 무관
        public float Range => Definition.Range;

        // 퇴장할 때 받는 퇴장 점수 (★1 1점, ★2 2점, ★3 4점, 랭크 없는 유닛은 ★3과 같음)
        public int RetirePoints => HasStars ? 1 << (Star - 1) : 4;

        // other와 종류·랭크가 같고 더 올릴 수 있으면 true (other가 null이면 false)
        public bool CanMergeWith(UnitInstance other)
            => other != null
               && other.Definition == Definition
               && other.Star == Star
               && CanPromote;

        // 랭크가 1 높은 새 객체를 돌려줌 (이 객체는 그대로, 올릴 수 없으면 예외)
        public UnitInstance Promoted()
        {
            if (CanPromote == false) throw new InvalidOperationException("더 승급할 수 없는 유닛");
            return new UnitInstance(Definition, Star + 1);
        }

        // 로그용 표기 (예: 원페어 건슬링어 ★★, 키커 조합 전용; BalanceSimRunner가 씀)
        public override string ToString() => DisplayLabel;
    }
}
