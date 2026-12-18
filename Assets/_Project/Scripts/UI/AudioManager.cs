using System;
using System.Collections.Generic;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * AudioManager
     *
     * 게임 진행에 맞춰 BGM·효과음·유닛 대사를 재생하는 클래스
     */
    public sealed class AudioManager : MonoBehaviour
    {
        // Sfx 순서를 바꾸면 안 됨
        // Cue.id는 씬에 int로 저장되므로 순서가 바뀌면 다른 사운드로 연결됨
        // AudioPolishSetup.CueFiles도 같은 순서를 따름
        public enum Sfx
        {
            UiButton, CardDeal, UnitPlace, MergeStar2, MergeStar3,
            FireRapid, ImpactHit, EnemyDeath, HandHigh, LifeLoss, WaveClear,
            CardFlip, CardSelect, Exchange, UnitSummon,
            JokerPromote, FireHeavy, FireMulti, FireSplash, FirePierce,
            ImpactSplash, ImpactPierce, EnemyDeathBig, BossAppear, HandLow,
            HandMid, GameOver, StageClear, FireRoyalRifle, FirePistol, FireTwin, FireTriple,
            FireStraight, FireFlush, FireFullHouse, FireFourKind,
            FireBackStraight, FireMountain, FireStraightFlush,
            FireBackStraightFlush, FireCommunity, FireCheckRaise,
            FireReraise, FireAllIn, FireHighCard, FireKicker, FireSplitPot,
            FireJackpot, FireShowdown, HandRare, HandRoyal, HandFive,
            FireEmpress1, FireEmpress2, FireEmpress3, FireEmpress4, FireEmpress5
        }

        // 사운드 하나를 담당하는 클래스
        // (변형 클립을 여러 개 두고 돌려 써서 반복감을 줄임)
        [Serializable]
        public sealed class Cue
        {
            public Sfx id;
            public AudioClip[] variants;
            [Range(0f, 1f)] public float gain = 0.4f;
            [Min(0f)] public float cooldown = 0.05f;
            [Range(0f, 0.1f)] public float pitchVariation = 0.025f;
        }

        public static AudioManager Instance { get; private set; }

        // 로열 라이플은 연사 한 묶음이 한 클립이라 세 발에 한 번꼴로 나게 쿨타임을 따로 잡음
        public const float RoyalRifleCooldown = 0.35f;

        // 로열 라이플이 이 시간(게임 시간 초) 동안 쏘지 않으면 남은 발사음을 끊음
        const float RoyalRifleStopDelay = 0.2f;

        // 발사음을 끊을 때 잡음이 나지 않게 줄이는 속도 (초당 줄어드는 볼륨, 0.1초 안에 꺼짐)
        const float FireFadeSpeed = 6f;

        // 같은 발사음이 동시에 나는 최대 개수, 넘으면 가장 오래된 소리를 끊음
        const int MaxSameFire = 2;

        // 발사음을 모두 합친 볼륨 상한, 넘으면 새 소리를 막지 않고 큰 한 방이 아닌 발사음을 같은 비율로 줄임
        const float FireCap = 1f;

        // 큰 한 방이 상한을 다 차지해도 나머지 발사음에 남기는 볼륨
        const float FireCapFloor = 0.25f;

        // 줄인 발사음 볼륨이 원래대로 돌아오는 속도 (초당)
        const float FireScaleRecovery = 3f;

        // 볼륨이 이 값 이상인 발사음은 큰 한 방으로 보고 줄이지 않음
        const float BigShotGain = 0.7f;

        // 클릭 대사를 다시 낼 수 있기까지의 시간(초), 모든 유닛이 함께 씀
        const float ClickVoiceCooldown = 2f;

        [SerializeField] AudioSource musicSource;
        [SerializeField] AudioSource sfxSource;
        [SerializeField, Range(0f, 1f)] float musicVolume = 0.4f;
        [SerializeField, Range(0f, 1f)] float sfxVolume = 0.65f;
        [SerializeField, Range(0f, 1f)] float voiceVolume = 0.5f;
        [SerializeField] GameFlowController flow;
        [SerializeField] CombatController combat;
        [SerializeField] AudioClip bgmCombat;
        [SerializeField] AudioClip bgmPlan;
        [SerializeField] AudioClip bgmBoss;
        [SerializeField] Cue[] cues = Array.Empty<Cue>();

        // 앞 13개는 전투 사운드 전용, 나머지는 그 외 사운드
        // 전투 사운드 중 앞 10개는 발사음, 뒤 3개는 착탄·처치음이 씀
        const int FireVoices = 10;
        const int CombatVoices = 13;

        // 전투 사운드가 볼륨 상한을 차지하는 시간(초)
        // 뒤쪽의 작은 울림이 다른 전투 사운드를 막지 않게 큰 소리가 나는 앞부분만 셈
        const double CombatLoudSeconds = 0.3;
        const int TotalVoices = 21;

        readonly Dictionary<Sfx, Cue> lookup = new Dictionary<Sfx, Cue>();
        readonly Dictionary<Sfx, int> lastVariant = new Dictionary<Sfx, int>();
        readonly AudioCueGate gate = new AudioCueGate();
        readonly System.Random random = new System.Random();
        readonly List<Button> buttons = new List<Button>();
        readonly AudioSource[] voices = new AudioSource[TotalVoices];
        readonly float[] voiceGains = new float[TotalVoices];
        readonly double[] busyUntil = new double[TotalVoices];

        // 볼륨 상한 계산에 이 보이스를 넣는 시각의 끝
        readonly double[] loudUntil = new double[TotalVoices];

        // 보이스마다 재생 중인 사운드와 재생을 시작한 시각, 줄여서 끊는 중인지
        readonly Sfx[] voiceIds = new Sfx[TotalVoices];
        readonly double[] startedAt = new double[TotalVoices];
        readonly bool[] fading = new bool[TotalVoices];
        float lastRoyalRifleShotAt;

        // 큰 한 방이 아닌 발사음에 곱하는 볼륨
        float fireScale = 1f;

        AudioSource musicB;
        AudioSource voiceSource;
        float nextClickVoiceAt;
        float blend;
        float targetBlend;
        float duck = 1f;
        float runEndFade = 1f;
        double duckUntil;
        bool bossWave;
        bool bossDeathPlayed;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            if (flow == null)
            {
                flow = FindAnyObjectByType<GameFlowController>();
            }

            if (combat == null)
            {
                combat = FindAnyObjectByType<CombatController>();
            }

            if (musicSource == null)
            {
                musicSource = gameObject.AddComponent<AudioSource>();
            }

            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
            }

            musicB = gameObject.AddComponent<AudioSource>();
            Configure(musicSource, true);
            Configure(musicB, true);

            voiceSource = gameObject.AddComponent<AudioSource>();
            Configure(voiceSource, false);
            voiceSource.priority = 48;

            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = i == 0 ? sfxSource : gameObject.AddComponent<AudioSource>();
                Configure(voices[i], false);
                voices[i].priority = i < CombatVoices ? 160 : 64;

                // 창을 띄워 일시정지해도 버튼 클릭음 같은 알림음은 바로 들리게 함 (전투음은 함께 멈춤)
                voices[i].ignoreListenerPause = i >= CombatVoices;
            }

            foreach (Cue cue in cues)
            {
                if (cue != null)
                {
                    lookup[cue.id] = cue;
                }
            }

            // 각 음원에 카드 소리와 음높이 변화가 들어 있어 연격 순서대로 한 번씩 재생한다.
            foreach (Sfx id in EmpressShots)
            {
                AudioClip clip = Resources.Load<AudioClip>("EmpressFX/" + id);
                if (clip != null)
                {
                    lookup[id] = new Cue { id = id, variants = new[] { clip }, gain = 0.55f,
                        cooldown = 0.025f, pitchVariation = 0f };
                }
            }

            foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
            {
                // 카드에는 자체 클릭음이 있으므로 공용 클릭음을 덧씌우지 않음
                if (button.GetComponentInParent<CardView>() != null)
                {
                    continue;
                }

                buttons.Add(button);
                button.onClick.AddListener(PlayUiButton);
            }

            if (combat != null)
            {
                combat.CombatStarted += OnCombatStarted;
                combat.CombatFinished += OnCombatFinished;
            }
        }

        static void Configure(AudioSource source, bool music)
        {
            source.Stop();
            source.playOnAwake = false;
            source.loop = music;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.pitch = 1f;
            source.volume = 0f;
            source.priority = music ? 32 : 128;
            // 창을 띄워 일시정지(AudioListener.pause)해도 BGM은 끊기지 않고 효과음만 멈춤
            source.ignoreListenerPause = music;
        }

        void Start()
        {
            musicSource.clip = bgmPlan != null ? bgmPlan : bgmCombat;

            if (musicSource.clip != null)
            {
                musicSource.Play();
            }
        }

        void LateUpdate()
        {
            // AudioPreferences 속성은 읽을 때마다 PlayerPrefs를 다시 읽으므로 루프 밖에서 한 번만 읽음
            float effectsGain = AudioPreferences.EffectsGain;

            CutRoyalRifle();
            FadeFireVoices();
            MixFireVoices();

            for (int i = 0; i < voices.Length; i++)
            {
                float scale = i < FireVoices ? FireScaleOf(i) : 1f;
                voices[i].volume = voiceGains[i] * scale * effectsGain;
            }

            voiceSource.volume = voiceVolume * effectsGain;

            // Update에서 바뀐 상태를 LateUpdate에서 읽어 이번 프레임의 BGM을 고름
            // 게임오버·스테이지 클리어 뒤에는 BGM을 서서히 끔 (다시 시작하면 씬을 새로 불러와 처음부터 재생함)
            bool finished = flow != null && flow.IsFinished;

            if (finished == false)
            {
                AudioClip desired = combat != null && combat.IsFighting
                    ? (bossWave && bgmBoss != null ? bgmBoss : bgmCombat)
                    : bgmPlan;

                SelectMusic(desired != null ? desired : bgmCombat);
            }

            blend = Mathf.MoveTowards(blend, targetBlend, Time.unscaledDeltaTime / 0.8f);
            duck = Mathf.MoveTowards(duck, AudioSettings.dspTime < duckUntil ? 0.55f : 1f, Time.unscaledDeltaTime * 3f);
            runEndFade = Mathf.MoveTowards(runEndFade, finished ? 0f : 1f, Time.unscaledDeltaTime / 0.8f);

            if (runEndFade == 0f)
            {
                musicSource.Stop();
                musicB.Stop();
                return;
            }

            float musicGain = AudioPreferences.MusicGain * runEndFade;
            musicSource.volume = musicVolume * (1f - blend) * duck * musicGain;
            musicB.volume = musicVolume * blend * duck * musicGain;

            if (blend == 0f && targetBlend == 0f && musicB.isPlaying)
            {
                musicB.Stop();
            }

            if (blend == 1f && targetBlend == 1f && musicSource.isPlaying)
            {
                musicSource.Stop();
            }
        }

        // 로열 라이플이 사격을 멈추면 재생 중인 발사음을 짧게 줄여 끊음
        // 게임 시간으로 재서 일시정지 중에는 끊지 않음
        void CutRoyalRifle()
        {
            if (Time.time - lastRoyalRifleShotAt <= RoyalRifleStopDelay)
            {
                return;
            }

            for (int i = 0; i < FireVoices; i++)
            {
                if (voiceIds[i] == Sfx.FireRoyalRifle && busyUntil[i] > 0)
                {
                    fading[i] = true;
                }
            }
        }

        // 끊기로 한 발사음을 줄이고, 다 줄면 보이스를 비움
        void FadeFireVoices()
        {
            for (int i = 0; i < FireVoices; i++)
            {
                if (fading[i] == false)
                {
                    continue;
                }

                voiceGains[i] = Mathf.MoveTowards(voiceGains[i], 0f, FireFadeSpeed * Time.unscaledDeltaTime);

                if (voiceGains[i] == 0f)
                {
                    voices[i].Stop();
                    fading[i] = false;
                    busyUntil[i] = 0;
                    loudUntil[i] = 0;
                }
            }
        }

        // 지금 울리는 발사음의 볼륨 합에 맞춰 큰 한 방이 아닌 발사음의 볼륨을 정함
        // 줄일 때는 바로, 돌아올 때는 서서히 바꿈
        void MixFireVoices()
        {
            double now = AudioSettings.dspTime;
            float big = 0f;
            float rest = 0f;

            for (int i = 0; i < FireVoices; i++)
            {
                if (loudUntil[i] <= now)
                {
                    continue;
                }

                if (IsBigShot(i))
                {
                    big += voiceGains[i];
                }
                else
                {
                    rest += voiceGains[i];
                }
            }

            float room = Mathf.Max(FireCap - big, FireCapFloor);
            float target = rest > room ? room / rest : 1f;
            fireScale = target < fireScale ? target
                : Mathf.MoveTowards(fireScale, target, FireScaleRecovery * Time.unscaledDeltaTime);
        }

        bool IsBigShot(int i) => lookup.TryGetValue(voiceIds[i], out Cue cue) && cue.gain >= BigShotGain;

        float FireScaleOf(int i) => IsBigShot(i) ? 1f : fireScale;

        // 발사음을 낼 보이스를 고름 (낼 수 없으면 -1)
        // 빈 보이스가 없으면 여운만 남았거나 새 소리보다 작은 소리 중 가장 작은 것을 끊고 씀
        int PickFireVoice(Sfx id, float gain, double now)
        {
            int free = -1;
            int quietest = -1;
            float lowest = float.MaxValue;
            int same = 0;
            int oldest = -1;

            for (int i = 0; i < FireVoices; i++)
            {
                if (busyUntil[i] <= now)
                {
                    free = free < 0 ? i : free;
                    continue;
                }

                bool tail = loudUntil[i] <= now;
                float weight = tail ? voiceGains[i] - 1f : voiceGains[i];

                if ((tail || voiceGains[i] < gain) && weight < lowest)
                {
                    lowest = weight;
                    quietest = i;
                }

                if (voiceIds[i] == id && fading[i] == false)
                {
                    same++;

                    if (oldest < 0 || startedAt[i] < startedAt[oldest])
                    {
                        oldest = i;
                    }
                }
            }

            if (same >= MaxSameFire)
            {
                fading[oldest] = true;
            }

            return free >= 0 ? free : quietest;
        }

        void SelectMusic(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }

            if (musicSource.clip == clip && musicSource.isPlaying)
            {
                targetBlend = 0;
                return;
            }

            if (musicB.clip == clip && musicB.isPlaying)
            {
                targetBlend = 1;
                return;
            }

            // 안 쓰는 소스에서 새 곡을 재생하고 그쪽으로 크로스페이드
            // 재생 위치는 이전 곡에서 이어받음
            AudioSource outgoing = blend <= 0.5f ? musicSource : musicB;
            AudioSource incoming = blend <= 0.5f ? musicB : musicSource;

            incoming.Stop();
            incoming.clip = clip;
            incoming.timeSamples = outgoing.clip == null ? 0 : outgoing.timeSamples % clip.samples;
            incoming.Play();

            targetBlend = incoming == musicB ? 1f : 0f;
        }

        void OnCombatStarted(CombatContext context)
        {
            bossWave = false;
            bossDeathPlayed = false;

            WaveDefinition wave = combat.Stage.CurrentWave;

            if (wave != null && wave.Entries != null)
            {
                foreach (WaveDefinition.SpawnEntry entry in wave.Entries)
                {
                    if (entry.count > 0 && entry.enemy != null && entry.enemy.Type == EnemyType.Boss)
                    {
                        bossWave = true;
                    }
                }
            }
        }

        void OnCombatFinished(CombatOutcome outcome, int unresolved)
        {
            // 보스가 마지막 적이면 CombatScreen이 처치음을 재생하지 못하므로 여기서 재생
            if (bossWave && bossDeathPlayed == false && outcome == CombatOutcome.Cleared)
            {
                Play(Sfx.EnemyDeathBig);
            }

            if (combat.Stage.IsGameOver)
            {
                Play(Sfx.GameOver);
            }
            else if (combat.Stage.IsAllWavesCleared || combat.Stage.WaveIndex == combat.Stage.MainWaves)
            {
                Play(Sfx.StageClear);
            }
            else
            {
                Play(outcome == CombatOutcome.Cleared ? Sfx.WaveClear : Sfx.LifeLoss);
            }
        }

        void PlayUiButton() => Play(Sfx.UiButton);

        // 전투용 보이스로 재생할 사운드인지 확인
        // 알림음이 전투음에 밀리지 않게 보이스를 나눔
        public static bool IsCombatCue(Sfx id)
        {
            return id == Sfx.FireRapid || id == Sfx.FireHeavy || id == Sfx.FireMulti
                || id == Sfx.FireSplash || id == Sfx.FirePierce || id == Sfx.ImpactHit
                || id == Sfx.ImpactSplash || id == Sfx.ImpactPierce || id == Sfx.EnemyDeath
                || id == Sfx.FireRoyalRifle || id == Sfx.FirePistol
                || id == Sfx.FireTwin || id == Sfx.FireTriple
                || id == Sfx.FireStraight || id == Sfx.FireFlush
                || id == Sfx.FireFullHouse || id == Sfx.FireFourKind
                || id == Sfx.FireBackStraight || id == Sfx.FireMountain
                || id == Sfx.FireStraightFlush || id == Sfx.FireBackStraightFlush
                || id == Sfx.FireCommunity || id == Sfx.FireCheckRaise
                || id == Sfx.FireReraise || id == Sfx.FireAllIn
                || id == Sfx.FireHighCard || id == Sfx.FireKicker
                || id == Sfx.FireSplitPot || id == Sfx.FireJackpot
                || id == Sfx.FireShowdown || (id >= Sfx.FireEmpress1 && id <= Sfx.FireEmpress5);
        }

        // 착탄·처치음인지 확인
        // 발사음을 밀어내지 않게 보이스와 볼륨 상한을 나눔
        static bool IsHitCue(Sfx id)
        {
            return id == Sfx.ImpactHit || id == Sfx.ImpactSplash
                || id == Sfx.ImpactPierce || id == Sfx.EnemyDeath;
        }

        static readonly Sfx[] EmpressShots =
        {
            Sfx.FireEmpress1, Sfx.FireEmpress2, Sfx.FireEmpress3, Sfx.FireEmpress4, Sfx.FireEmpress5
        };

        // 유닛의 발사음을 고름
        // 지정 유닛은 전용 발사음, 나머지는 공격 패턴별 발사음을 씀
        public static Sfx FireCue(UnitDefinition unit, int salvoRound = 0)
        {
            if (unit != null && unit.Pattern == AttackPattern.RoyalSalvo)
            {
                return EmpressShots[Mathf.Clamp(salvoRound - 1, 0, EmpressShots.Length - 1)];
            }

            if (unit != null && unit.Id == "high_card")
            {
                return Sfx.FireHighCard;
            }

            if (unit != null && unit.Id == "one_pair")
            {
                return Sfx.FirePistol;
            }

            if (unit != null && unit.Id == "two_pair")
            {
                return Sfx.FireTwin;
            }

            if (unit != null && unit.Id == "three_of_a_kind")
            {
                return Sfx.FireTriple;
            }

            if (unit != null && unit.Id == "straight")
            {
                return Sfx.FireStraight;
            }

            if (unit != null && unit.Id == "flush")
            {
                return Sfx.FireFlush;
            }

            if (unit != null && unit.Id == "full_house")
            {
                return Sfx.FireFullHouse;
            }

            if (unit != null && unit.Id == "four_of_a_kind")
            {
                return Sfx.FireFourKind;
            }

            if (unit != null && unit.Id == "back_straight")
            {
                return Sfx.FireBackStraight;
            }

            if (unit != null && unit.Id == "mountain")
            {
                return Sfx.FireMountain;
            }

            if (unit != null && unit.Id == "straight_flush")
            {
                return Sfx.FireStraightFlush;
            }

            if (unit != null && unit.Id == "back_straight_flush")
            {
                return Sfx.FireBackStraightFlush;
            }

            if (unit != null && unit.Id == "community")
            {
                return Sfx.FireCommunity;
            }

            if (unit != null && unit.Id == "kicker")
            {
                return Sfx.FireKicker;
            }

            if (unit != null && unit.Id == "split_pot")
            {
                return Sfx.FireSplitPot;
            }

            if (unit != null && unit.Id == "check_raise")
            {
                return Sfx.FireCheckRaise;
            }

            if (unit != null && unit.Id == "reraise")
            {
                return Sfx.FireReraise;
            }

            if (unit != null && unit.Id == "all_in")
            {
                return Sfx.FireAllIn;
            }

            if (unit != null && unit.Id == "jackpot")
            {
                return Sfx.FireJackpot;
            }

            if (unit != null && unit.Id == "showdown")
            {
                return Sfx.FireShowdown;
            }

            if (unit != null && unit.Id == "royal_straight_flush")
            {
                return Sfx.FireRoyalRifle;
            }

            if (unit != null && unit.StraightPierce)
                return Sfx.FireHeavy;
            return FireCue(unit != null ? unit.Pattern : AttackPattern.Rapid);
        }

        public static Sfx FireCue(AttackPattern pattern)
        {
            switch (pattern)
            {
                case AttackPattern.RoyalSalvo:
                    return Sfx.FireEmpress1;
                case AttackPattern.Shotgun:
                case AttackPattern.Heavy:
                    return Sfx.FireHeavy;
                case AttackPattern.Multi:
                    return Sfx.FireMulti;
                case AttackPattern.Splash:
                    return Sfx.FireSplash;
                case AttackPattern.Pierce:
                    return Sfx.FirePierce;
                default:
                    return Sfx.FireRapid;
            }
        }

        // 족보 전용 효과음 파일이 없으면 기존 카드 효과음만 재생함
        public void PlayHandCelebration(HandCategory category)
        {
            var id = category == HandCategory.FiveOfAKind ? Sfx.HandFive
                : category == HandCategory.RoyalStraightFlush ? Sfx.HandRoyal : Sfx.HandRare;
            if (!lookup.ContainsKey(id))
            {
                var clip = Resources.Load<AudioClip>("HandFX/" + id);
                lookup[id] = new Cue { id = id, variants = clip == null ? Array.Empty<AudioClip>() : new[] { clip },
                    pitchVariation = 0, gain = .45f, cooldown = .35f };
            }
            Play(id);
        }

        // 효과음을 재생함
        // 쿨다운 -> 남는 보이스 -> 남은 볼륨 순서로 확인해 하나라도 부족하면 재생하지 않음
        public void Play(Sfx id)
        {
            if (isActiveAndEnabled == false
                || lookup.TryGetValue(id, out Cue cue) == false
                || cue.variants == null || cue.variants.Length == 0)
            {
                return;
            }

            // 쿨타임에 걸려 소리가 나지 않는 발도 쏜 것으로 기록함
            if (id == Sfx.FireRoyalRifle)
            {
                lastRoyalRifleShotAt = Time.time;
            }

            double now = AudioSettings.dspTime;

            if (gate.IsReady((int)id, now) == false)
            {
                return;
            }

            bool combatCue = IsCombatCue(id);
            bool hitCue = IsHitCue(id);
            int first = hitCue ? FireVoices : combatCue ? 0 : CombatVoices;
            int end = hitCue ? CombatVoices : combatCue ? FireVoices : TotalVoices;
            bool fireCue = combatCue && hitCue == false;
            float poolCap = hitCue ? 0.2f : 0.39f;

            // 비어 있는 보이스를 찾음
            // 발사음이 아니면 모두 재생 중일 때 기존 소리를 끊지 않고 새 소리를 재생하지 않음
            int slot = fireCue ? PickFireVoice(id, sfxVolume * cue.gain, now) : -1;

            for (int i = first; i < end && fireCue == false; i++)
            {
                if (busyUntil[i] <= now)
                {
                    slot = i;
                    break;
                }
            }

            if (slot < 0)
            {
                return;
            }

            // 변형 클립을 고르되 직전에 쓴 것과 겹치면 다음 것으로 넘김
            int variant = random.Next(cue.variants.Length);

            if (cue.variants.Length > 1 && lastVariant.TryGetValue(id, out int last) && variant == last)
            {
                variant = (variant + 1) % cue.variants.Length;
            }

            AudioClip clip = cue.variants[variant];

            if (clip == null)
            {
                return;
            }

            // 같은 풀에서 이미 울리고 있는 볼륨을 합쳐, 남은 볼륨 안으로만 재생함
            float usedGain = 0f;

            for (int i = first; i < end; i++)
            {
                if (loudUntil[i] > now)
                {
                    usedGain += voiceGains[i];
                }
            }

            // 발사음은 여기서 막지 않고 MixFireVoices가 함께 줄임
            // 런 결과음은 직전 보스 처치음이 남은 볼륨을 차지해도 묻히지 않도록 상한을 받지 않음
            bool runEndCue = id == Sfx.StageClear || id == Sfx.GameOver;
            float gain = fireCue || runEndCue ? sfxVolume * cue.gain
                : Mathf.Min(sfxVolume * cue.gain, poolCap - usedGain);

            if (gain < 0.01f)
            {
                return;
            }

            lastVariant[id] = variant;

            AudioSource source = voices[slot];
            source.clip = clip;
            source.pitch = 1f + (float)(random.NextDouble() * 2 - 1) * cue.pitchVariation;
            voiceGains[slot] = gain;
            voiceIds[slot] = id;
            startedAt[slot] = now;
            fading[slot] = false;
            source.volume = gain * (fireCue ? FireScaleOf(slot) : 1f) * AudioPreferences.EffectsGain;
            source.Play();

            if (id == Sfx.EnemyDeathBig)
            {
                bossDeathPlayed = true;
            }

            busyUntil[slot] = now + clip.length / source.pitch;
            // 로열 라이플은 다음 발과 볼륨이 겹쳐 잡히지 않게 해 다른 발사음의 자리를 남김
            double loudSeconds = id == Sfx.FireRoyalRifle ? RoyalRifleCooldown : CombatLoudSeconds;
            loudUntil[slot] = combatCue ? Math.Min(busyUntil[slot], now + loudSeconds) : busyUntil[slot];
            gate.MarkPlayed((int)id, now, cue.cooldown);

            // 중요한 효과음이 잘 들리도록 BGM 볼륨을 잠깐 줄임 (최대 1.5초)
            if (id == Sfx.HandHigh || id == Sfx.HandRoyal || id == Sfx.HandFive || id == Sfx.BossAppear || id == Sfx.GameOver
                || id == Sfx.StageClear || id == Sfx.MergeStar3 || id == Sfx.JokerPromote)
            {
                duckUntil = Math.Max(duckUntil, now + Math.Min(clip.length, 1.5));
            }
        }

        // 유닛 대사 중 하나를 골라 재생함 (직전 대사와 겹치면 다음 것으로 넘김)
        // 효과음 볼륨 상한을 받지 않고, 재생 중인 대사가 있으면 끊고 새로 재생함
        public void PlayVoice(AudioClip[] lines)
        {
            if (isActiveAndEnabled == false || lines == null || lines.Length == 0)
            {
                return;
            }

            int pick = random.Next(lines.Length);

            if (lines.Length > 1 && lines[pick] == voiceSource.clip)
            {
                pick = (pick + 1) % lines.Length;
            }

            Speak(lines[pick]);
        }

        // 유닛을 골랐을 때의 대사
        // 쿨타임이 남았거나 다른 대사가 나오는 중이면 재생하지 않음
        public void PlayClickVoice(AudioClip[] lines)
        {
            if (lines == null || lines.Length == 0 || voiceSource.isPlaying || Time.unscaledTime < nextClickVoiceAt)
            {
                return;
            }

            nextClickVoiceAt = Time.unscaledTime + ClickVoiceCooldown;
            PlayVoice(lines);
        }

        // 승급한 랭크에 맞는 대사 (★2는 첫 번째, ★3은 두 번째)
        public void PlayPromoteVoice(AudioClip[] lines, int star)
        {
            int index = star - 2;

            if (isActiveAndEnabled && lines != null && index >= 0 && index < lines.Length)
            {
                Speak(lines[index]);
            }
        }

        // 재생 중인 대사를 끊고 새 대사를 재생함
        // 옵션에서 음성을 껐으면 재생하지 않음
        void Speak(AudioClip clip)
        {
            if (clip == null || VoicePreferences.Enabled == false)
            {
                return;
            }

            voiceSource.Stop();
            voiceSource.clip = clip;
            voiceSource.volume = voiceVolume * AudioPreferences.EffectsGain;
            voiceSource.Play();
            duckUntil = Math.Max(duckUntil, AudioSettings.dspTime + clip.length);
        }

        // 옵션에서 음성을 끄면 말하던 대사도 멈춤
        public void StopVoice()
        {
            voiceSource.Stop();
        }

        void OnDisable()
        {
            if (Instance != this)
            {
                return;
            }

            foreach (AudioSource source in voices)
            {
                if (source != null)
                {
                    source.Stop();
                }
            }

            if (musicSource != null)
            {
                musicSource.Stop();
            }

            if (musicB != null)
            {
                musicB.Stop();
            }

            if (voiceSource != null)
            {
                voiceSource.Stop();
            }

            Array.Clear(busyUntil, 0, busyUntil.Length);
            Array.Clear(loudUntil, 0, loudUntil.Length);
            Array.Clear(fading, 0, fading.Length);
            gate.Clear();
        }

        void OnDestroy()
        {
            foreach (Button button in buttons)
            {
                if (button != null)
                {
                    button.onClick.RemoveListener(PlayUiButton);
                }
            }

            if (combat != null)
            {
                combat.CombatStarted -= OnCombatStarted;
                combat.CombatFinished -= OnCombatFinished;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }
    }

    /**
     * AudioCueGate
     *
     * 사운드별 쿨타임만 따지는 클래스
     * 프레임 레이트나 timeScale과 무관하도록 오디오 시스템 시간으로 잼
     */
    public sealed class AudioCueGate
    {
        readonly Dictionary<int, double> next = new Dictionary<int, double>();

        public bool IsReady(int id, double now) => next.TryGetValue(id, out double at) == false || now >= at;

        public void MarkPlayed(int id, double now, double cooldown) => next[id] = now + Math.Max(0, cooldown);

        public void Clear() => next.Clear();
    }
}
