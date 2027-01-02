using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * CombatOutcome
     *
     * 전투 결과 (CombatController.CombatFinished로 전달)
     */
    public enum CombatOutcome
    {
        // 진행 중
        InProgress,

        // 제한시간 안에 모든 적을 처치함
        Cleared,

        // 제한시간이 끝났는데 적이 남음
        TimedOut,
    }

    /**
     * CombatContext
     *
     * 웨이브 하나의 전투를 진행하는 객체 (웨이브마다 CombatController가 새로 만듦)
     * Tick 한 번에 스폰 -> 적 이동 -> 유닛 공격 -> 죽은 적 제거 -> 결과 판정 순서로 진행
     */
    public sealed class CombatContext
    {
        // Time초에 Enemy 1기가 나온다는 예약
        struct ScheduledSpawn
        {
            public float Time;
            public EnemyDefinition Enemy;
            public float HpMultiplier;
        }

        // 한 무리 안에서 앞뒤 적이 나오는 간격(초) (완전히 겹쳐 한 마리처럼 보이지 않게 함)
        const float PackSpacing = 0.15f;

        // 유닛 1기의 조준 상태 (화면 연출용)
        struct AimState
        {
            public AimDirection Direction;
            public float LastShotTime;

            // 지금까지 쏜 횟수 (총구가 여럿인 유닛이 이번에 어느 총구로 쏠지 고를 때 씀)
            public int ShotCount;
        }

        /**
         * 한 발이 적 1기를 맞힌 기록 (CombatScreen이 타격 이펙트를 그림)
         */
        public struct HitEvent
        {
            public int SalvoRound;
            // 맞은 적의 위치
            public Vector2 Position;
            public float Time;

            // 맞은 적 (CombatScreen이 마지막으로 때린 유닛을 찾음)
            public EnemyInstance Target;

            // 때린 유닛 종류 (유닛마다 이펙트가 다를 수 있음)
            public UnitDefinition Source;

            // 리버로 강해진 공격인지 (타격 이펙트를 크게 그림)
            public bool IsRiver;

            // 쏜 유닛이 선 칸의 중심과 겨눈 방향 (CombatScreen이 총구에서 적까지 Tracer를 그림)
            public Vector2 Origin;
            public AimDirection Direction;
        }

        /**
         * Splash 한 발의 폭발 기록 (맞은 적 수와 상관없이 한 발에 1건)
         * 화면에 그리는 폭발이 실제 피해 범위와 같도록 그때의 SplashRadius를 함께 남김
         */
        public struct SplashEvent
        {
            public Vector2 Position;
            public float Radius;
            public float Time;
            public UnitDefinition Source;

            // 쏜 유닛이 선 칸의 중심과 겨눈 방향 (CombatScreen이 총구에서 착탄 지점까지 Tracer를 그림)
            public Vector2 Origin;
            public AimDirection Direction;
        }

        /**
         * Pierce 한 발의 관통 기록 (CombatScreen이 유닛에서 타겟까지 궤적을 그림)
         */
        public struct PierceEvent
        {
            // 유닛이 선 칸의 중심과 겨눈 적의 위치
            public Vector2 Origin;
            public Vector2 Target;

            // 유닛이 겨눈 방향 (궤적이 시작할 총구 위치와 그리기 순서를 고르는 데 씀)
            public AimDirection Direction;

            public float Time;
            public UnitDefinition Source;

            // 타겟 뒤로 관통하는 거리 (하우스 룰 적용, 산탄은 0)
            public float Length;
        }

        /**
         * 처치하지 못한 적 한 종류(Type)의 수 (CollectUnresolved가 만들고, 결과 화면이 "남은 적"으로 보여줌)
         * Live - 트랙에 살아 있는 수
         * Pending - 제한시간 안에 나오지 못한 수
         * Total - 둘을 합친 수
         */
        public struct UnresolvedCount
        {
            public EnemyType Type;
            public int Live;
            public int Pending;

            public int Total => Live + Pending;
        }

        /**
         * 같은 유닛·같은 랭크인 보드 유닛들이 이번 전투에서 넣은 피해 합 (CollectDamage가 만들고, 딜미터가 보여줌)
         * Unit - 묶인 유닛 중 가장 앞 칸의 유닛 (이름·랭크·희귀도 표시용)
         * Amount - 실제로 깎은 HP 합 (적의 남은 HP보다 큰 피해는 남은 HP만큼만 셈)
         * Count - 묶인 유닛 수
         */
        public struct UnitDamage
        {
            public UnitInstance Unit;
            public float Amount;
            public int Count;
        }

        // 이펙트 기록을 들고 있는 시간 (화면의 타격 이펙트 수명보다 길어야 함)
        const float EffectMemorySeconds = 0.5f;

        // progress가 큰 적(트랙을 많이 간 적)부터 정렬 (Multi 패턴이 때릴 적을 고를 때 씀)
        static readonly Comparison<EnemyInstance> ByProgressDescending
            = (a, b) => b.Progress.CompareTo(a.Progress);

        readonly GridBoard board;

        // 적이 나올 시각표 (시각순 정렬)
        readonly List<ScheduledSpawn> waveSchedule = new List<ScheduledSpawn>();

        // 트랙에 살아 있는 적
        readonly List<EnemyInstance> enemies = new List<EnemyInstance>();

        // 공격 한 번이 때릴 적 목록 (발사할 때마다 비우고 다시 채움)
        readonly List<EnemyInstance> shotTargets = new List<EnemyInstance>();

        // 유닛별 남은 공격 쿨타임
        readonly Dictionary<UnitInstance, float> cooldowns = new Dictionary<UnitInstance, float>();

        // 유닛별 마지막으로 겨눈 방향·쏜 시각·쏜 횟수 (화면 연출용)
        readonly Dictionary<UnitInstance, AimState> aims = new Dictionary<UnitInstance, AimState>();

        // 유닛별로 이번 전투에서 실제로 깎은 HP 합 (딜미터용)
        public float? DamageShareOf(UnitInstance unit)
        {
            if (unit == null || !damageDealt.TryGetValue(unit, out float damage))
                return null;
            float total = TotalDamage;
            return total > 0f ? damage / total : 0f;
        }

        // 전투 도중 퇴장하거나 합쳐진 유닛의 피해도 포함함
        public void RecordRunDamage(RunStats stats)
        {
            foreach (var entry in damageDealt)
            {
                stats.RecordDamage(entry.Key.Definition, entry.Value);
            }
        }

        public float TotalDamage => damageDealt.Values.Sum();

        public float DamageOf(UnitInstance unit)
        {
            return damageDealt.TryGetValue(unit, out float damage) ? damage : 0f;
        }

        // 전투가 끝날 때까지 나오지 않은 적과 웨이브의 체력 배율을 곱한 체력
        public IEnumerable<(EnemyDefinition enemy, float hp)> PendingEnemies()
        {
            for (int i = nextSpawnIndex; i < waveSchedule.Count; i++)
            {
                ScheduledSpawn spawn = waveSchedule[i];
                yield return (spawn.Enemy, spawn.Enemy.MaxHp * spawn.HpMultiplier);
            }
        }

        readonly Dictionary<UnitInstance, float> damageDealt = new Dictionary<UnitInstance, float>();

        // 최근 피격 기록 (EffectMemorySeconds보다 오래된 것은 Tick마다 버림)
        readonly List<HitEvent> hits = new List<HitEvent>();

        // 최근 관통 기록 (EffectMemorySeconds보다 오래된 것은 Tick마다 버림)
        readonly List<PierceEvent> pierces = new List<PierceEvent>();
        readonly List<PierceEvent> pellets = new List<PierceEvent>();
        readonly Dictionary<EnemyInstance, int> pelletHits = new Dictionary<EnemyInstance, int>();

        // 최근 Splash 폭발 기록 (EffectMemorySeconds보다 오래된 것은 Tick마다 버림)
        readonly List<SplashEvent> splashes = new List<SplashEvent>();

        // 시각표에서 다음에 나올 적의 인덱스
        int nextSpawnIndex;

        // 트랙이 비어서 남은 시각표를 앞당긴 시간(초)
        float scheduleShift;

        // rule - 하우스 룰 모드에서 고른 카드의 합산 값 (클래식이거나 고른 카드가 없으면 null)
        // moment - 이번 웨이브의 하우스 룰 조건
        public CombatContext(GridBoard board, WaveDefinition wave, CombatContext previousCombat = null, HouseRule rule = null, HouseMoment moment = default)
        {
            if (board == null)
            {
                throw new ArgumentNullException(nameof(board));
            }

            if (wave == null)
            {
                throw new ArgumentNullException(nameof(wave));
            }

            this.board = board;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                UnitInstance unit = board[i];
                if (unit == null)
                {
                    continue;
                }

                damageDealt[unit] = 0f;
                // 자리를 옮겨도 같은 유닛이면 방향만 이어받고 발사 횟수와 반동은 초기화함
                if (previousCombat != null && previousCombat.aims.TryGetValue(unit, out AimState last))
                {
                    aims[unit] = new AimState { Direction = last.Direction };
                }
            }
            Wave = wave;
            Rule = rule;
            Moment = moment;

            // 웨이브 데이터로 적이 나올 시각표를 미리 만들어 둠
            BuildSchedule(wave);
        }

        public WaveDefinition Wave { get; }

        // 고른 하우스 룰 카드의 합산 값 (없으면 null)
        public HouseRule Rule { get; }

        // 전투를 시작할 때 정한 하우스 룰 조건
        public HouseMoment Moment { get; }

        // 클리어했을 때 받는 조커 (웨이브 보상 + 하우스 룰 효과)
        public int JokerReward => Wave.JokerReward + (Rule == null ? 0 : Rule.ClearJokersOf(Wave));

        // 시간 초과로 끝났을 때 받는 조커 (하우스 룰 효과)
        public int LossJokers => Rule == null ? 0 : Rule.LossJokers;

        // 결과에 따라 하우스 룰로 더 받는 조커 (전투가 끝난 뒤에만 의미 있음)
        public int BonusJokers => Outcome == CombatOutcome.TimedOut ? LossJokers : JokerReward - Wave.JokerReward;

        // 하우스 룰을 적용한 제한 시간
        public float TimeLimit => HouseRule.TimeLimitOf(Wave, Rule);

        // 하우스 룰을 적용한 유닛의 사거리·초당 공격 횟수·폭발 반경·관통 길이 (룰이 없으면 유닛 값 그대로)
        float RangeOf(UnitInstance unit) => HouseRule.RangeOf(unit, Rule);
        public float RateOf(UnitInstance unit, int slot)
            => HouseRule.RateOf(unit, Rule, Moment, Rule == null ? 0f : Rule.BoardRateOf(board.Slots, slot) + Rule.ClockRateOf(ElapsedTime));
        float SplashRadiusOf(UnitInstance unit) => unit.Definition.SplashRadius * (Rule == null ? 1f : Rule.AreaScale);
        float PierceLengthOf(UnitInstance unit) => unit.Definition.PierceLength * (Rule == null ? 1f : Rule.AreaScale);

        public CombatOutcome Outcome { get; private set; } = CombatOutcome.InProgress;

        // 전투 시작 후 지난 시간
        public float ElapsedTime { get; private set; }

        // 지금까지 계산한 횟수 (보드 조작을 어느 시점에 했는지 적는 데 씀)
        public int Ticks { get; private set; }

        // 트랙에 살아 있는 적 목록
        public IReadOnlyList<EnemyInstance> Enemies => enemies;

        // 트랙에 살아 있는 적 수 (아직 안 나온 적 제외)
        public int RemainingEnemies => enemies.Count;

        // 처치하지 못한 적 수 (살아 있는 적 + 아직 안 나온 적)
        public int UnresolvedEnemies => enemies.Count + (waveSchedule.Count - nextSpawnIndex);

        // 이번 웨이브에 나오는 적 전체 수 (하우스 룰이 바꾼 수)
        public int TotalEnemies => waveSchedule.Count;

        // 시간 초과 시 깎을 라이프 (남은 적마다 남은 체력 비율을 더해 올림, 아직 안 나온 적은 1)
        // 처치하지 못한 적이 있으면 최소 1
        public int LifeDamage
        {
            get
            {
                if (UnresolvedEnemies == 0)
                {
                    return 0;
                }

                float ratio = waveSchedule.Count - nextSpawnIndex;

                for (int i = 0; i < enemies.Count; i++)
                {
                    ratio += enemies[i].Hp / enemies[i].MaxHp;
                }

                // 부동소수 오차로 3.0001이 4가 되지 않게 소수 셋째 자리에서 반올림
                int damage = Mathf.Max(1, Mathf.CeilToInt((float)Math.Round(ratio, 3)));
                return Rule == null ? damage : Mathf.CeilToInt(damage * Rule.LifeDamage);
            }
        }

        // 다음 적이 나오기까지 남은 시간 (더 나올 적이 없으면 -1)
        public float SecondsToNextSpawn
            => nextSpawnIndex >= waveSchedule.Count
                ? -1f
                : Mathf.Max(0f, waveSchedule[nextSpawnIndex].Time - scheduleShift - ElapsedTime);

        // 처치하지 못한 적 중 보스 수
        public int UnresolvedBosses => UnresolvedOf(EnemyType.Boss);

        // 처치하지 못한 적 중 type 종류의 수 (살아 있는 적 + 아직 안 나온 적)
        public int UnresolvedOf(EnemyType type)
        {
            int count = 0;

            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].Definition.Type == type)
                {
                    count++;
                }
            }

            for (int i = nextSpawnIndex; i < waveSchedule.Count; i++)
            {
                if (waveSchedule[i].Enemy.Type == type)
                {
                    count++;
                }
            }

            return count;
        }

        // 처치하지 못한 적을 종류별로 셈
        // 전투가 끝난 뒤 GameFlowController가 결과 화면용 기록을 만들 때 사용
        public List<UnresolvedCount> CollectUnresolved()
        {
            EnemyType[] all = (EnemyType[])Enum.GetValues(typeof(EnemyType));
            int[] live = new int[all.Length];
            int[] pending = new int[all.Length];

            for (int i = 0; i < enemies.Count; i++)
            {
                live[(int)enemies[i].Definition.Type]++;
            }

            for (int i = nextSpawnIndex; i < waveSchedule.Count; i++)
            {
                pending[(int)waveSchedule[i].Enemy.Type]++;
            }

            List<UnresolvedCount> result = new List<UnresolvedCount>();

            for (int i = 0; i < all.Length; i++)
            {
                if (live[i] > 0 || pending[i] > 0)
                {
                    result.Add(new UnresolvedCount { Type = all[i], Live = live[i], Pending = pending[i] });
                }
            }

            return result;
        }

        // 지금 보드에 있는 유닛이 이번 전투에서 넣은 피해를 같은 유닛·같은 랭크끼리 합쳐 큰 순서로 정렬함 (같으면 칸 번호 순)
        // 전투 중 퇴장한 유닛은 빠지고, 한 발도 못 쏜 유닛은 0으로 들어감
        // 전투가 끝난 뒤 GameFlowController가 결과 화면용 기록을 만들 때 사용
        public List<UnitDamage> CollectDamage()
        {
            List<UnitDamage> result = new List<UnitDamage>();

            for (int slot = 0; slot < GridBoard.SlotCount; slot++)
            {
                UnitInstance unit = board[slot];

                if (unit != null)
                {
                    float amount;
                    damageDealt.TryGetValue(unit, out amount);

                    int index = result.FindIndex(d => d.Unit.Definition == unit.Definition && d.Unit.Star == unit.Star);
                    if (index < 0)
                    {
                        result.Add(new UnitDamage { Unit = unit, Amount = amount, Count = 1 });
                    }
                    else
                    {
                        UnitDamage merged = result[index];
                        merged.Amount += amount;
                        merged.Count++;
                        result[index] = merged;
                    }
                }
            }

            // OrderByDescending은 안정 정렬이라 같은 피해는 칸 번호 순서가 유지됨 (List.Sort는 안정 정렬이 아님)
            return result.OrderByDescending(d => d.Amount).ToList();
        }

        // deltaTime(초)만큼 전투를 한 단계 진행
        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaTime), "deltaTime은 음수가 될 수 없음");
            }

            if (Outcome != CombatOutcome.InProgress)
            {
                return;
            }

            ElapsedTime += deltaTime;
            Ticks++;

            // 0.5초(EffectMemorySeconds)가 지난 이펙트 기록(피격·관통·폭발)을 버림
            RemoveOldEffectRecords();

            // 시각표에서 나올 때가 된 적을 내보냄
            Spawn();
            // 적을 트랙을 따라 이동
            Move(deltaTime);
            // 쿨타임이 끝난 유닛이 공격
            Attack(deltaTime);
            // HP가 0이 된 적을 뺌
            RemoveDead();
            // Cleared·TimedOut 판정
            UpdateOutcome();
        }

        // 웨이브 엔트리로 적이 나올 시각표를 만들고 시각순으로 정렬 (enemy가 빈 엔트리는 건너뜀)
        // 예) startDelay 2, interval 0.5, count 3이면 2초·2.5초·3초에 1기씩
        // 무리 크기가 2 이상이면 무리 안은 PackSpacing초 간격, 무리 사이는 interval초 간격
        // 예) startDelay 0, interval 2, count 5, packSize 3이면 0·0.15·0.3초, 2·2.15초
        void BuildSchedule(WaveDefinition wave)
        {
            IReadOnlyList<WaveDefinition.SpawnEntry> entries = wave.Entries;

            for (int i = 0; i < entries.Count; i++)
            {
                WaveDefinition.SpawnEntry entry = entries[i];

                if (entry.enemy == null)
                {
                    continue;
                }

                int pack = entry.PackSize;

                // 하우스 룰이 보스가 아닌 적의 수를 바꾸면 같은 시간에 걸쳐 나오도록 간격을 맞춤
                bool scaled = Rule != null && entry.enemy.Type != EnemyType.Boss;
                int count = HouseRule.CountOf(entry, Rule);
                float interval = scaled ? entry.interval / Rule.EnemyCount : entry.interval;
                float hp = Rule == null ? entry.HpMultiplier : entry.HpMultiplier * Rule.EnemyHpOf(entry.enemy.Type);

                for (int n = 0; n < count; n++)
                {
                    waveSchedule.Add(new ScheduledSpawn
                    {
                        Time = entry.startDelay + interval * (n / pack) + PackSpacing * (n % pack),
                        Enemy = entry.enemy,
                        HpMultiplier = hp,
                    });
                }
            }

            waveSchedule.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        // 예정 시각이 지난 적을 모두 트랙 시작점에 내보냄
        void Spawn()
        {
            // 나온 적을 모두 잡아 트랙이 비면 남은 시각표를 앞당겨 다음 적을 바로 내보냄
            // 첫 적이 나오기 전의 대기는 그대로 둠
            if (enemies.Count == 0 && nextSpawnIndex > 0 && nextSpawnIndex < waveSchedule.Count)
            {
                scheduleShift = Mathf.Max(scheduleShift, waveSchedule[nextSpawnIndex].Time - ElapsedTime);
            }

            while (nextSpawnIndex < waveSchedule.Count && waveSchedule[nextSpawnIndex].Time - scheduleShift <= ElapsedTime)
            {
                ScheduledSpawn spawn = waveSchedule[nextSpawnIndex];
                enemies.Add(new EnemyInstance(spawn.Enemy, spawn.HpMultiplier));
                nextSpawnIndex++;
            }
        }

        // 살아 있는 적을 모두 deltaTime만큼 트랙을 따라 이동
        void Move(float deltaTime)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                enemies[i].Move(deltaTime);
            }
        }

        public const int SalvoSize = 5;
        sealed class Salvo
        {
            public readonly List<EnemyInstance> Targets = new List<EnemyInstance>(SalvoSize);
            public int Fired;
            public int Cursor;
        }

        readonly Dictionary<UnitInstance, Salvo> salvos = new Dictionary<UnitInstance, Salvo>();

        // 첫 발에 트랙을 가장 많이 간 다섯 기를 고르고, 죽거나 사거리를 벗어난 적은 다음 발부터 뺌
        EnemyInstance NextSalvoTarget(Vector2 origin, UnitInstance unit, Salvo salvo)
        {
            if (salvo.Fired == 0)
            {
                salvo.Targets.Clear();
                salvo.Cursor = 0;
                while (salvo.Targets.Count < SalvoSize)
                {
                    var next = FindTarget(origin, unit, salvo.Targets);
                    if (next == null) break;
                    salvo.Targets.Add(next);
                }
            }

            while (salvo.Targets.Count != 0)
            {
                salvo.Cursor %= salvo.Targets.Count;
                var next = salvo.Targets[salvo.Cursor];
                if (next.IsAlive && Vector2.Distance(origin, next.Position) <= RangeOf(unit))
                {
                    salvo.Cursor++;
                    return next;
                }
                salvo.Targets.RemoveAt(salvo.Cursor);
            }
            return FindTarget(origin, unit);
        }

        // 보드 15칸을 돌며 쿨타임이 끝난 유닛마다 한 발씩 쏨 (한 Tick에 유닛당 최대 한 발)
        // 1. 쿨타임을 deltaTime만큼 줄임 (처음 보는 유닛은 0에서 시작해 바로 쏨)
        // 2. 사거리에서 타겟을 찾음 (없으면 쿨타임을 0으로 두고 다음 유닛으로)
        // 3. 조준 상태를 기록하고 Fire로 공격한 뒤, 다음 쿨타임을 채움 (늦게 쏜 만큼은 빼서 평균 간격을 맞춤)
        void Attack(float deltaTime)
        {
            for (int slot = 0; slot < GridBoard.SlotCount; slot++)
            {
                UnitInstance unit = board[slot];

                if (unit == null)
                {
                    continue;
                }

                float cooldown;

                if (cooldowns.TryGetValue(unit, out cooldown) == false)
                {
                    // cooldowns에 아직 없는 유닛(새로 놓였거나 승급해 새 객체가 됨)은 쿨타임 0에서 시작함 -> 사거리에 적이 있으면 바로 쏨
                    cooldown = 0f;
                }

                cooldown -= deltaTime;

                if (cooldown > 0f)
                {
                    cooldowns[unit] = cooldown;
                    continue;
                }

                Vector2 slotPosition = GridBoard.SlotToLocalPosition(slot);
                Salvo salvo = null;
                if (unit.Definition.Pattern == AttackPattern.RoyalSalvo && !salvos.TryGetValue(unit, out salvo))
                    salvos.Add(unit, salvo = new Salvo());
                EnemyInstance target = salvo == null ? FindTarget(slotPosition, unit)
                    : NextSalvoTarget(slotPosition, unit, salvo);

                if (target == null)
                {
                    // 쿨타임은 끝났는데 사거리에 적이 없는 경우
                    // 적이 다음 Tick에 사거리에 들어오면 바로 쏘도록 쿨타임을 0으로 초기화
                    cooldowns[unit] = 0f;
                    continue;
                }

                AimState previous;
                aims.TryGetValue(unit, out previous);

                aims[unit] = new AimState
                {
                    Direction = GetAimDirection(slotPosition, target.Position),
                    LastShotTime = ElapsedTime,
                    ShotCount = previous.ShotCount + 1,
                };

                float interval = 1f / RateOf(unit, slot);
                if (salvo != null)
                {
                    // 다섯 발은 최대 0.09초 간격으로 쏘고, 남은 쿨타임은 마지막 발 뒤에 몰아서 기다림
                    float gap = Mathf.Min(0.09f, interval / SalvoSize);
                    salvo.Fired++;
                    interval = salvo.Fired == SalvoSize ? interval - gap * (SalvoSize - 1) : gap;
                }
                Fire(slot, slotPosition, unit, target);

                // 더블 탭 - 첫 발에 죽었으면 다음 적을 쏨 (발사 횟수에는 넣지 않음)
                if (Rule != null && Rule.IsDoubleTap(aims[unit].ShotCount))
                {
                    EnemyInstance again = target.IsAlive ? target : FindTarget(slotPosition, unit);
                    if (again != null)
                    {
                        Fire(slot, slotPosition, unit, again);
                    }
                }

                if (salvo?.Fired == SalvoSize) salvo.Fired = 0;
                // 여기까지 온 cooldown은 0 이하이고, 0보다 작은 만큼이 늦게 쏜 시간임 (예: -0.01이면 0.01초 늦음)
                // 다음 쿨타임을 그만큼 짧게 채우면 늦어진 시간이 상쇄되어 평균 발사 간격이 정확히 맞음
                // 단, 프레임이 너무 크게 끊겨 한 간격보다 더 늦었으면 0으로 둠
                // 밀린 발을 몰아 쏘지 않고 다음 Tick에 한 발만 쏘기 위함
                cooldowns[unit] = Mathf.Max(0f, cooldown + interval);
            }
        }

        // 최근 0.5초(EffectMemorySeconds) 안의 피격·관통·폭발 기록
        public IReadOnlyList<HitEvent> RecentHits => hits;

        public IReadOnlyList<PierceEvent> RecentPierces => pierces;
        public IReadOnlyList<PierceEvent> RecentPellets => pellets;

        public IReadOnlyList<SplashEvent> RecentSplashes => splashes;

        // 유닛이 마지막으로 겨눈 방향 (이전 전투에서도 쏜 적이 없으면 Down)
        public AimDirection AimOf(UnitInstance unit)
        {
            AimState state;
            return aims.TryGetValue(unit, out state) ? state.Direction : AimDirection.Down;
        }

        // 마지막 발사 후 지난 시간 (아직 안 쐈으면 -1)
        public float SecondsSinceShot(UnitInstance unit)
        {
            AimState state;
            return aims.TryGetValue(unit, out state) && state.ShotCount > 0 ? ElapsedTime - state.LastShotTime : -1f;
        }

        // 지금까지 쏜 횟수 (총구가 여럿인 유닛이 어느 총구로 쏠지 고를 때 씀, 아직 안 쐈으면 0)
        public int ShotCountOf(UnitInstance unit)
        {
            AimState state;
            return aims.TryGetValue(unit, out state) ? state.ShotCount : 0;
        }

        // 다음 발사까지 남은 시간과 그때 겨눌 방향 (발사 전 예열 연출용, 계산에는 영향 없음)
        // 아직 쏜 적이 없거나 사거리에 적이 없으면 -1
        public float SecondsToShot(UnitInstance unit, int slot, out AimDirection direction)
        {
            direction = AimOf(unit);

            if (cooldowns.TryGetValue(unit, out float cooldown) == false)
            {
                return -1f;
            }

            Vector2 slotPosition = GridBoard.SlotToLocalPosition(slot);
            EnemyInstance target = FindTarget(slotPosition, unit);

            if (target == null)
            {
                return -1f;
            }

            direction = GetAimDirection(slotPosition, target.Position);
            return cooldown;
        }

        // 유닛(from)이 타겟(to)을 겨누는 방향을 상하좌우 중 하나로 고름 (유닛 아트·총구 위치 선택용)
        // from과 to의 가로 거리(|to.x - from.x|)가 세로 거리(|to.y - from.y|)보다 크거나 같으면 Left·Right, 작으면 Up·Down
        // to가 from보다 오른쪽이면 Right, 위쪽이면 Up
        static AimDirection GetAimDirection(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;

            if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.y))
            {
                return delta.x >= 0f ? AimDirection.Right : AimDirection.Left;
            }

            return delta.y >= 0f ? AimDirection.Up : AimDirection.Down;
        }

        // 사거리 안에서 progress가 가장 큰 적(트랙을 가장 많이 간 적)을 찾음 (없으면 null)
        // TargetHighestHp 유닛은 남은 체력이 가장 많은 적을 찾음
        // 이번 Tick에 먼저 쏜 유닛이 처치한 적은 RemoveDead 전까지 목록에 남아 있으므로 건너뜀
        EnemyInstance FindTarget(Vector2 slotPosition, UnitInstance unit, List<EnemyInstance> excluded = null)
        {
            EnemyInstance best = null;
            float range = RangeOf(unit);

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyInstance enemy = enemies[i];

                if (enemy.IsAlive == false || Vector2.Distance(slotPosition, enemy.Position) > range || (excluded != null && excluded.Contains(enemy)))
                {
                    continue;
                }

                // 체력 우선 유닛은 남은 체력이 같으면 트랙을 더 간 적을 고름
                bool better = best == null
                    || (unit.Definition.TargetHighestHp
                        ? enemy.Hp > best.Hp || (enemy.Hp == best.Hp && enemy.Progress > best.Progress)
                        : enemy.Progress > best.Progress);
                if (better)
                {
                    best = enemy;
                }
            }

            return best;
        }

        // 유닛 1기의 공격 1회 처리
        // 패턴에 따라 때릴 적을 shotTargets에 모으고, 모두에게 같은 피해를 줌
        void Fire(int slot, Vector2 slotPosition, UnitInstance unit, EnemyInstance target)
        {
            int salvoRound = unit.Definition.Pattern == AttackPattern.RoyalSalvo ? salvos[unit].Fired : 0;
            AimDirection aim = GetAimDirection(slotPosition, target.Position);

            switch (unit.Definition.Pattern)
            {
                case AttackPattern.Shotgun:
                    CollectShotgun(slotPosition, unit, target, aim);
                    break;

                case AttackPattern.Multi:
                    CollectMulti(slotPosition, unit, target);
                    break;

                case AttackPattern.Splash:
                    CollectSplash(unit, target);

                    // 폭발 기록 추가 (맞은 적 수와 상관없이 한 발에 1건)
                    splashes.Add(new SplashEvent
                    {
                        Position = target.Position,
                        Radius = SplashRadiusOf(unit),
                        Time = ElapsedTime,
                        Source = unit.Definition,
                        Origin = slotPosition,
                        Direction = aim,
                    });
                    break;

                case AttackPattern.Pierce:
                    CollectPierce(slotPosition, aim, unit, target);

                    // 관통 기록 추가
                    pierces.Add(new PierceEvent
                    {
                        Origin = slotPosition,
                        Target = target.Position,
                        Direction = aim,
                        Time = ElapsedTime,
                        Source = unit.Definition,
                        Length = PierceLengthOf(unit),
                    });
                    break;

                default:
                    // Rapid·Heavy - 타겟 1기만
                    shotTargets.Clear();
                    shotTargets.Add(target);
                    break;
            }

            float dealt = 0f;
            float situation = Rule == null ? 0f : Rule.SituationBonusOf(unit.Definition, board.Slots, slot, Moment)
                + Rule.ClockPowerOf(ElapsedTime, TimeLimit - ElapsedTime);
            float finalScale = Rule == null ? 1f : Rule.CoreScaleOf(unit.Definition, board.Slots, slot) * Rule.MomentScaleOf(Moment) * (board.IsSummoned(unit) ? Rule.HeroScale : 1f);
            int unresolved = UnresolvedEnemies;
            bool marks = Rule != null && Rule.LeavesMark(unit.Definition);
            bool river = Rule != null && Rule.IsRiver(aims[unit].ShotCount);

            for (int i = 0; i < shotTargets.Count; i++)
            {
                float power = HouseRule.PowerOf(unit, Rule, Rule == null ? 0f : situation + Rule.HitBonusOf(shotTargets[i], aims[unit].ShotCount, unresolved)) * finalScale;
                float hitPower = unit.Definition.Pattern == AttackPattern.Shotgun
                    ? power * pelletHits[shotTargets[i]] : power;
                EnemyInstance enemy = shotTargets[i];

                // 오버킬이 있으면 처치하고 남은 피해가 없어질 때까지 뒤의 적에게 이어 줌
                while (enemy != null)
                {
                    // HP는 0 아래로 내려가지 않으므로 줄어든 HP만큼이 실제로 넣은 피해임
                    float before = enemy.Hp;
                    float taken = enemy.IsMarked(ElapsedTime) ? Rule.MarkScale : 1f;
                    enemy.TakeDamage(hitPower * taken);
                    if (marks)
                    {
                        enemy.Mark(ElapsedTime + HouseRule.MonotoneSeconds);
                    }

                    if (Rule != null && Rule.IsFolded(enemy))
                    {
                        enemy.TakeDamage(enemy.Hp);
                    }

                    dealt += before - enemy.Hp;
                    hits.Add(new HitEvent
                    {
                        Position = enemy.Position,
                        SalvoRound = salvoRound,
                        Time = ElapsedTime,
                        Target = enemy,
                        Source = unit.Definition,
                        IsRiver = river,
                        Origin = slotPosition,
                        Direction = aim,
                    });

                    // 표식으로 커진 몫은 그 적에게만 적용되므로 빼고 넘김
                    hitPower -= before / taken;
                    enemy = hitPower > 0f && Rule != null && Rule.HasOverkill ? NextBehind(enemy) : null;
                }
            }

            float total;
            damageDealt.TryGetValue(unit, out total);
            damageDealt[unit] = total + dealt;
        }

        // 살아 있는 적 중 enemy 바로 뒤를 따라오는 적 (없으면 null, 나란히 있는 적도 뒤로 봄)
        EnemyInstance NextBehind(EnemyInstance enemy)
        {
            EnemyInstance next = null;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyInstance other = enemies[i];
                if (other.IsAlive && other != enemy && other.Progress <= enemy.Progress && (next == null || other.Progress > next.Progress))
                {
                    next = other;
                }
            }

            return next;
        }

        // 0.5초(EffectMemorySeconds)보다 오래된 이펙트 기록(피격·관통·폭발)을 지움
        // 목록마다 남길 기록을 앞쪽으로 모은 뒤, 뒤쪽에 남은 오래된 기록을 RemoveRange로 한 번에 지움
        // RemoveAt으로 하나씩 지우면 지울 때마다 뒤 요소를 앞으로 당겨야 하기 때문
        void RemoveOldEffectRecords()
        {
            // 이 시각 이후에 생긴 기록만 남김
            float minKeepTime = ElapsedTime - EffectMemorySeconds;
            int keepIndex = 0;
            for (int i = 0; i < hits.Count; i++)
            {
                // 남길 기록은 앞쪽(keepIndex 자리)으로 옮김
                if (hits[i].Time >= minKeepTime)
                {
                    hits[keepIndex] = hits[i];
                    keepIndex++;
                }
            }

            // 남길 기록을 옮길 때마다 keepIndex를 늘렸으므로, keepIndex부터 끝까지는 모두 지울 기록임
            hits.RemoveRange(keepIndex, hits.Count - keepIndex);

            keepIndex = 0;

            for (int i = 0; i < pierces.Count; i++)
            {
                if (pierces[i].Time >= minKeepTime)
                {
                    pierces[keepIndex] = pierces[i];
                    keepIndex++;
                }
            }

            pierces.RemoveRange(keepIndex, pierces.Count - keepIndex);

            keepIndex = 0;
            for (int i = 0; i < pellets.Count; i++)
            {
                if (pellets[i].Time >= minKeepTime)
                    pellets[keepIndex++] = pellets[i];
            }
            pellets.RemoveRange(keepIndex, pellets.Count - keepIndex);

            keepIndex = 0;

            for (int i = 0; i < splashes.Count; i++)
            {
                if (splashes[i].Time >= minKeepTime)
                {
                    splashes[keepIndex] = splashes[i];
                    keepIndex++;
                }
            }

            splashes.RemoveRange(keepIndex, splashes.Count - keepIndex);
        }

        // 산탄 한 발은 부채꼴 안에서 가장 먼저 닿는 적에게 소모됨
        // 그 적이 이미 최대 탄 수만큼 맞았어도 뒤로 관통하지 않음
        void CollectShotgun(Vector2 origin, UnitInstance unit, EnemyInstance target, AimDirection aim)
        {
            shotTargets.Clear();
            pelletHits.Clear();
            UnitDefinition definition = unit.Definition;
            Vector2 forward = (target.Position - origin).normalized;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector2.up;
            float radius = definition.PelletHitRadius;
            float range = RangeOf(unit);
            int pelletCount = Mathf.Max(1, definition.PelletCount + (Rule == null ? 0 : Rule.SpreadBonus));
            for (int p = 0; p < pelletCount; p++)
            {
                float angle = pelletCount == 1 ? 0f
                    : Mathf.Lerp(-definition.ConeAngle * 0.5f, definition.ConeAngle * 0.5f,
                        p / (float)(pelletCount - 1));
                float radians = angle * Mathf.Deg2Rad;
                Vector2 ray = new Vector2(forward.x * Mathf.Cos(radians) - forward.y * Mathf.Sin(radians),
                    forward.x * Mathf.Sin(radians) + forward.y * Mathf.Cos(radians));
                EnemyInstance nearest = null;
                float nearestDistance = range;
                foreach (EnemyInstance enemy in enemies)
                {
                    if (!enemy.IsAlive) continue;
                    Vector2 delta = enemy.Position - origin;
                    if (delta.magnitude > range || Vector2.Angle(forward, delta) > definition.ConeAngle * 0.5f + 0.001f)
                        continue;
                    float along = Vector2.Dot(delta, ray);
                    float perpendicularSquared = Mathf.Max(0f, delta.sqrMagnitude - along * along);
                    if (along < 0f || perpendicularSquared > radius * radius) continue;
                    float entry = Mathf.Max(0f, along - Mathf.Sqrt(radius * radius - perpendicularSquared));
                    if (entry < nearestDistance)
                    {
                        nearest = enemy;
                        nearestDistance = entry;
                    }
                }
                pellets.Add(new PierceEvent { Origin = origin, Target = origin + ray * nearestDistance,
                    Direction = aim, Time = ElapsedTime, Source = definition });
                if (nearest == null) continue;
                pelletHits.TryGetValue(nearest, out int count);
                if (count >= definition.MaxPelletsPerTarget) continue;
                if (count == 0) shotTargets.Add(nearest);
                pelletHits[nearest] = count + 1;
            }
        }

        // Multi - 사거리 안이면서 첫 타겟 근처(MultiSpread 안)에 있는 적을, 트랙을 많이 간 적부터 최대 MultiTargets기 수집
        void CollectMulti(Vector2 slotPosition, UnitInstance unit, EnemyInstance target)
        {
            shotTargets.Clear();

            float spread = unit.Definition.MultiSpread;
            float range = RangeOf(unit);

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyInstance enemy = enemies[i];

                if (enemy.IsAlive == false || Vector2.Distance(slotPosition, enemy.Position) > range)
                {
                    continue;
                }

                if (Vector2.Distance(target.Position, enemy.Position) > spread)
                {
                    continue;
                }

                shotTargets.Add(enemy);
            }

            shotTargets.Sort(ByProgressDescending);

            int limit = Mathf.Max(1, unit.Definition.MultiTargets + (Rule == null ? 0 : Rule.SpreadBonus));

            if (shotTargets.Count > limit)
            {
                shotTargets.RemoveRange(limit, shotTargets.Count - limit);
            }
        }

        // Splash - 타겟 위치에서 SplashRadius 안의 적을 모두 수집 (사거리 밖이어도 포함)
        void CollectSplash(UnitInstance unit, EnemyInstance target)
        {
            shotTargets.Clear();

            float radius = SplashRadiusOf(unit);

            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].IsAlive && Vector2.Distance(target.Position, enemies[i].Position) <= radius)
                {
                    shotTargets.Add(enemies[i]);
                }
            }
        }

        // Pierce - 타겟과, 그 뒤로 PierceLength 거리 안에서 따라오는 적을 모두 수집
        void CollectPierce(Vector2 origin, AimDirection direction, UnitInstance unit, EnemyInstance target)
        {
            shotTargets.Clear();

            if (unit.Definition.StraightPierce)
            {
                Vector2 muzzle = PierceGeometry.Muzzle(unit.Definition, origin, direction);
                Vector2 end = PierceGeometry.End(muzzle, target.Position, PierceLengthOf(unit));
                foreach (var enemy in enemies)
                    if (enemy.IsAlive && PierceGeometry.Contains(muzzle, end, enemy.Position)) shotTargets.Add(enemy);
                return;
            }

            float length = PierceLengthOf(unit);

            for (int i = 0; i < enemies.Count; i++)
            {
                float behind = (target.Progress - enemies[i].Progress) * GridBoard.TrackLength;

                if (enemies[i].IsAlive && behind >= 0f && behind <= length)
                {
                    shotTargets.Add(enemies[i]);
                }
            }
        }

        // HP가 0이 된 적을 목록에서 뺌
        void RemoveDead()
        {
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                if (enemies[i].IsAlive == false)
                {
                    enemies.RemoveAt(i);
                }
            }
        }

        // 결과 판정 - 다 나왔고 다 처치했으면 Cleared, 아니면 제한시간이 지났을 때 TimedOut
        void UpdateOutcome()
        {
            bool spawnedEverything = nextSpawnIndex >= waveSchedule.Count;

            // Cleared를 먼저 보므로 마지막 적이 제한시간과 같은 Tick에 죽어도 Cleared
            if (spawnedEverything && enemies.Count == 0)
            {
                Outcome = CombatOutcome.Cleared;
                return;
            }

            if (ElapsedTime >= TimeLimit)
            {
                Outcome = CombatOutcome.TimedOut;
            }
        }
    }
}
