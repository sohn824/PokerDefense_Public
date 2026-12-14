using System;

namespace PokerDefense.Game
{
    /**
     * StageContext
     *
     * 한 Run의 웨이브 진행(WaveIndex)과 라이프·보유 조커 카드 수를 소유함
     * 조커는 웨이브 클리어 보상이나 퇴장 점수로 받고 손패에 넣어 씀 (넣는 동작은 RoundContext)
     * 손패와 교체 상태는 라운드마다 새로 만드는 RoundContext가 소유함
     * 본편(MainWaves)을 깨면 스테이지 클리어이고, 남은 웨이브(계속 도전)는 TotalWaves까지 이어짐
     */
    public sealed class StageContext
    {
        // 조커 1장을 받는 데 필요한 퇴장 점수
        public const int RetirePointsPerJoker = 8;

        readonly StageDefinition definition;

        public StageContext(StageDefinition definition)
        {
            this.definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Life = definition.StartingLife;
        }

        public int Life { get; private set; }
        public int Jokers { get; private set; }

        // 다음 조커까지 모은 퇴장 점수 (0~RetirePointsPerJoker - 1)
        public int RetirePoints { get; private set; }
        public int WaveIndex { get; private set; }
        public int TotalWaves => definition.Waves.Count;

        // 본편 웨이브 수 (계속 도전이 없으면 TotalWaves와 같음)
        public int MainWaves => definition.MainWaves;

        // 라이프 위험 기준 (CombatScreen의 Vignette 기준)
        public int DangerLife => definition.DangerLife;

        // 마지막 전투 결과로 깎인 라이프 (클리어면 0)
        public int LastLifeLost { get; private set; }

        public bool IsGameOver => Life <= 0;
        public bool IsAllWavesCleared => WaveIndex >= TotalWaves;

        // 스테이지 클리어 - 본편 웨이브를 모두 치르고 라이프가 남음 (계속 도전에서 져도 클리어로 남음)
        // 본편 마지막 웨이브에서 라이프가 0이 되면(보스를 놓친 경우 포함) 모든 웨이브를 치렀어도 패배
        public bool IsCleared => WaveIndex > MainWaves || (WaveIndex == MainWaves && IsGameOver == false);
        public WaveDefinition CurrentWave => IsAllWavesCleared ? null : definition.Waves[WaveIndex];

        // 시간 초과면 라이프를 깎고, 클리어면 조커 보상을 줌 (어느 쪽이든 다음 웨이브로 넘어감)
        // 깎는 라이프 - 처치하지 못한 적 수만큼 (상한 없음), 보스가 하나라도 남으면 남은 라이프 전부 (패배)
        public void ApplyResult(CombatOutcome outcome, int unresolvedEnemies, int unresolvedBosses)
        {
            if (outcome == CombatOutcome.InProgress || IsGameOver || IsAllWavesCleared)
            {
                throw new InvalidOperationException("종료된 전투의 결과만 한 번 적용할 수 있습니다");
            }
            if (unresolvedEnemies < 0 || unresolvedBosses < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(unresolvedEnemies));
            }
            if (outcome == CombatOutcome.TimedOut)
            {
                LastLifeLost = unresolvedBosses > 0 ? Life : Math.Min(unresolvedEnemies, Life);
                Life -= LastLifeLost;
            }
            else
            {
                LastLifeLost = 0;
                Jokers += CurrentWave.JokerReward;
            }
            WaveIndex++;
        }

        public bool TryUseJoker()
        {
            if (Jokers <= 0)
                return false;
            Jokers--;
            return true;
        }

        // 퇴장 점수를 더하고, 다 모을 때마다 조커를 1장 받음 (남은 점수는 이월)
        // 받은 조커 수를 반환
        public int AddRetirePoints(int points)
        {
            if (points < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(points), $"퇴장 점수는 0 이상이어야 함: {points}");
            }

            int total = RetirePoints + points;
            int gained = total / RetirePointsPerJoker;
            RetirePoints = total % RetirePointsPerJoker;
            Jokers += gained;
            return gained;
        }

        // 이어하기 - 저장해 둔 라이프·조커·웨이브 번호·퇴장 점수로 되돌림
        // 끝난 Run(라이프 0, 모든 웨이브 클리어)은 저장하지 않으므로 그런 값이 오면 예외
        public void Restore(int life, int jokers, int waveIndex, int retirePoints = 0)
        {
            if (life <= 0 || life > definition.StartingLife)
            {
                throw new ArgumentOutOfRangeException(nameof(life), $"라이프는 1~{definition.StartingLife}이어야 함: {life}");
            }
            if (jokers < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(jokers), $"조커는 0장 이상이어야 함: {jokers}");
            }
            if (waveIndex < 0 || waveIndex >= TotalWaves)
            {
                throw new ArgumentOutOfRangeException(nameof(waveIndex), $"웨이브 번호는 0~{TotalWaves - 1}이어야 함: {waveIndex}");
            }

            if (retirePoints < 0 || retirePoints >= RetirePointsPerJoker)
            {
                throw new ArgumentOutOfRangeException(nameof(retirePoints), $"퇴장 점수는 0~{RetirePointsPerJoker - 1}이어야 함: {retirePoints}");
            }

            Life = life;
            Jokers = jokers;
            RetirePoints = retirePoints;
            WaveIndex = waveIndex;
            LastLifeLost = 0;
        }
    }
}
