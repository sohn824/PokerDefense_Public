namespace PokerDefense.Game
{
    /**
     * CombatClock - 프레임마다 길이가 다른 시간을 1/60초씩 나눠 전투를 계산함
     *
     * 계산 간격이 프레임 속도에 따라 달라지면 공격 시점과 적 위치가 조금씩 어긋나, 같은 보드라도 결과가 달라짐
     * 그래서 항상 같은 간격으로 계산하고, 1/60초가 안 되는 나머지는 다음 프레임으로 넘김
     * (프레임이 짧으면 한 번도 계산하지 않는 프레임이 있고, 배속이거나 프레임이 길면 여러 번 계산함)
     */
    public sealed class CombatClock
    {
        // Tick 한 번에 넘기는 시간(초), 이어하기의 즉시 계산과 시뮬레이터도 같은 값을 씀
        public const float Step = 1f / 60f;

        // 아직 계산하지 않은 시간(초), 항상 Step보다 작음
        public float Leftover { get; private set; }

        // 새 전투를 시작할 때 앞 전투의 나머지를 버림
        public void Reset()
        {
            Leftover = 0f;
        }

        // 전투가 끝나면 남은 시간은 버림
        public void Advance(CombatContext combat, float deltaTime)
        {
            Leftover += deltaTime;
            while (Leftover >= Step && combat.Outcome == CombatOutcome.InProgress)
            {
                combat.Tick(Step);
                Leftover -= Step;
            }

            if (combat.Outcome != CombatOutcome.InProgress)
            {
                Leftover = 0f;
            }
        }
    }
}
