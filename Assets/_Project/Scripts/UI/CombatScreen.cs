using System.Collections;
using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * CombatScreen
     *
     * 전투 상황을 화면과 소리로 나타내는 클래스
     * CombatController.LatestCombatContext를 매 프레임 읽어 보여주는 역할
     *
     * 보여주는 것
     * 적 - 적 목록에 맞춰 몸통·체력 바·보스 Aura를 만들고 지움
     * 이펙트 - 타격·관통 궤적·Splash 폭발을 Pool에서 꺼내 그림
     * 효과음 - 발사·착탄·처치음
     * 라벨 - 라이프·조커·라운드·남은 시간·적 수·전투 결과
     * 연출 - 라이프 깎이는 연출, 적 경로 Flow 연출
     */
    public sealed class CombatScreen : MonoBehaviour
    {
        /**
         * 적 하나의 표현 (몸통·체력 바·보스 Aura 등)
         */
        sealed class EnemyView
        {
            public Transform Root;
            public SpriteRenderer Body;
            public SpriteRenderer BarBack;
            public SpriteRenderer BarFill;

            // 보스 체력 바에만 있는 금색 테두리와 왼쪽 보석 표식 (일반 적은 null)
            public SpriteRenderer BarFrame;
            public SpriteRenderer BarGem;

            // 모노톤의 표식이 남은 동안 바 오른쪽 끝에 켜는 다이아 모양 (처음 걸릴 때 만듦)
            public SpriteRenderer Mark;

            // 체력 바 폭과 적 위치에서 바까지의 높이 (발밑이라 음수, 보스는 폭이 넓음)
            public float BarWidth;
            public float BarHeight;
            public float BarOffset;
            public bool IsBoss;

            // 보스 발밑 Aura를 그릴 렌더러 (실제로 Aura를 그리는건 머티리얼에 붙은 shader고 sprite는 도화지 역할)
            public SpriteRenderer Aura;

            // 몸통 기본 크기 (피격 때 커졌다가 이 크기로 돌아옴)
            public float BaseScale;

            // 지난 프레임 체력 (이보다 줄었으면 맞은 것으로 봄)
            public float LastHp;

            // 마지막으로 맞은 시각
            public float HitAt = float.NegativeInfinity;

            // 죽어서 Dissolve 연출을 시작한 시각 (RemoveView가 기록)
            // SyncDying이 이 시각부터 DissolveSeconds(0.35초) 동안 진행도를 0 -> 1로 올림
            // 히트스톱이 있으면 그만큼 뒤로 미룬 시각
            public float DyingAt;

            // 죽은 순간의 위치 (히트스톱 동안 이 자리에서 떪)
            public Vector3 DiedPosition;
        }

        internal const float BodyScale = 0.5f;

        // 피격 연출 - 0.1초 동안 하얗게 번쩍이며 1.12배로 커졌다가 돌아옴
        const float FlashSeconds = 0.1f;
        const float FlashPopScale = 1.12f;

        // 처치 연출 - 0.35초 동안 가장자리가 타들어 가며 사라짐
        const float DissolveSeconds = 0.35f;

        // 히트스톱 - 보스와 올인에 죽은 적은 맞은 모습으로 잠깐 멈춰 떨다가 사라짐
        // 그림만 멈추고 전투 계산과 timeScale은 그대로 둠
        const float HitStopSeconds = 0.12f;
        const float HitStopFlash = 0.75f;
        const float HitStopJitter = 0.035f;
        const float HitStopJitterSpeed = 110f;

        // EnemySprite 셰이더 속성 ID (매번 이름으로 찾지 않도록 미리 ID를 캐시)
        static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
        static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        // 타격 이펙트 풀 크기 (다 차면 가장 오래된 것부터 다시 씀)
        const int HitPoolSize = 24;

        const float HitSeconds = 0.12f;

        // 타격 이펙트 크기 (공격 방식별, 같은 그림이 겹쳐 보이지 않게 맞을 때마다 각도·위치를 조금씩 바꿈)
        const float HitScaleRapid = 0.42f;
        const float HitScaleHeavy = 0.7f;
        const float HitScaleSplash = 0.32f;
        const float HitScalePierce = 0.5f;
        const float HitJitter = 0.08f;

        // 화면 흔들림 세기(월드 단위)와 시간 - 한 판에 몇 번뿐인 순간에만 약하게 흔듦
        const float ShakeBossAppear = 0.07f;
        const float ShakeBossAppearSeconds = 0.4f;
        const float ShakeBossDeath = 0.11f;
        const float ShakeBossDeathSeconds = 0.4f;
        const float ShakeLifeLoss = 0.1f;
        const float ShakeLifeLossSeconds = 0.35f;

        // 직선 관통 발사 때 흔들림 세기·시간과 최소 간격 (빠른 연사에도 쉬지 않고 흔들리지 않게 함)
        const float ShakePierce = 0.035f;
        const float ShakePierceSeconds = 0.10f;
        const float ShakePierceMinGap = 0.3f;

        // Splash 폭발 풀 크기 (커뮤니티는 한 발에 여섯 번 터지므로 넉넉히 둠)
        const int SplashPoolSize = 24;

        // Splash 이펙트 연출 상수 (커지는 구간 비율, 시작 크기, 살짝 넘쳤다 돌아오는 크기)
        const float SplashGrowRatio = 0.2f;
        const float SplashStartScale = 0.55f;
        const float SplashOvershoot = 1.08f;

        // 폭발 그림 지름을 공격 지름보다 조금 작게 그림 (정확한 범위는 충격파 링이 보여줌)
        const float SplashFireballRatio = 0.9f;

        // 반경이 이보다 큰 폭발은 화면을 약하게 흔듦 (빠른 연사에도 쉬지 않고 흔들리지 않게 최소 간격을 둠)
        const float BigSplashRadius = 2f;
        const float ShakeBigSplash = 0.05f;
        const float ShakeBigSplashSeconds = 0.18f;
        const float ShakeBigSplashMinGap = 0.3f;

        internal const float BarWidth = 0.5f;
        internal const float BarHeight = 0.07f;
        internal const float BarBorder = 0.04f;
        // 적 그림을 가리지 않고 위쪽 길에서 상단 HUD에도 가려지지 않게 발밑에서 이만큼 띄워 그림
        internal const float BarGap = 0.04f;

        internal static readonly Color BarBackColor = new Color(0.06f, 0.06f, 0.08f, 0.9f);
        internal static readonly Color BarFillColor = new Color(0.40f, 0.85f, 0.35f);

        // 보스 체력 바 - 일반 적보다 넓고 두꺼우며 늘 보임, 금색 테두리와 빨간 체력, 왼쪽에 금색 보석 표식
        internal const float BossBarWidth = 1.1f;
        internal const float BossBarGap = 0.08f;
        internal const float BossBarHeight = 0.12f;
        const float BossBarFrame = 0.035f;
        const float BossGemSize = 0.16f;
        static readonly Color BossBarFrameColor = new Color(1f, 0.78f, 0.35f, 1f);
        // 모노톤의 표식 크기와 색
        const float MarkSize = 0.15f;
        const float BossMarkSize = 0.2f;
        static readonly Color MarkColor = new Color(0.45f, 0.85f, 1f, 1f);
        internal static readonly Color BossBarFillColor = new Color(0.88f, 0.26f, 0.18f, 1f);

        // 보스 바 바탕은 불투명 (반투명이면 뒤의 금색 테두리가 비쳐 갈색으로 보임)
        internal static readonly Color BossBarBackColor = new Color(0.06f, 0.06f, 0.08f, 1f);

        // 시간 초과로 라이프가 깎일 때 연출
        const float FailFlashSeconds = 0.45f;
        const float FailFlashPeakAlpha = 0.4f;
        const float LifePopSeconds = 0.35f;
        const float LifePopScale = 1.4f;

        // 같은 전투음의 재생 최소 간격
        const float CombatSfxMinGap = 0.05f;

        // 적 경로 Flow 연출용 상수
        const int FlowSegments = 160;
        const float FlowWidth = 0.34f;
        static readonly Color FlowColor = new Color(0.9f, 0.78f, 0.58f, 0.26f);

        // 보스 Aura 연출용 상수
        // AuraWidth - 몸통 크기에 곱하는 가로 배수
        // AuraFlatten - 바닥에 누운 원으로 보이게 세로를 줄이는 비율
        const float AuraWidth = 1.4f;
        const float AuraFlatten = 0.5f;
        const float AuraAlpha = 0.7f;

        // 보스 등장 Warning 연출용 상수
        const float WarningSeconds = 1.2f;

        // BossWarning 셰이더 속성 ID
        static readonly int WarningProgressId = Shader.PropertyToID("_Progress");
        static readonly int WarningCenterId = Shader.PropertyToID("_Center");
        static readonly int WarningAspectId = Shader.PropertyToID("_Aspect");

        // LifeVignette 셰이더 속성 ID
        static readonly int VignetteIntensityId = Shader.PropertyToID("_Intensity");

        [SerializeField] CombatController controller;
        [SerializeField] Transform boardRoot;
        [SerializeField] Sprite enemySprite;

        [Tooltip("적 몸통에 쓸 머티리얼 (EnemySprite.mat)\nEnemySprite 셰이더용")]
        [SerializeField] Material enemyMaterial;

        [Tooltip("적 경로 표시선에 쓸 머티리얼 (TrackFlow.mat)\nTrackFlow 셰이더용")]
        [SerializeField] Material trackFlowMaterial;

        [Tooltip("보스 발밑 표시에 쓸 머티리얼 (BossAura.mat)\nBossAura 셰이더용")]
        [SerializeField] Material bossAuraMaterial;

        [Tooltip("보스 등장 화면 연출에 쓸 머티리얼 (BossWarning.mat)\nBossWarning 셰이더용")]
        [SerializeField] Material bossWarningMaterial;

        [Tooltip("라이프 위험 화면 연출에 쓸 머티리얼 (LifeVignette.mat)\nLifeVignette 셰이더용")]
        [SerializeField] Material lifeVignetteMaterial;

        [Tooltip("타격 이펙트")]
        [SerializeField] Sprite hitSprite;

        [Tooltip("Splash 공용 폭발 이펙트")]
        [SerializeField] Sprite splashSprite;

        [Tooltip("빛 이펙트(Tracer·Beam·총구 Flash·타격)를 빛 겹침으로 그리는 머티리얼 (AdditiveSprite.mat)\n비우면 기본 반투명으로 그림")]
        [SerializeField] Material additiveMaterial;

        [Tooltip("시간 초과로 라이프가 깎일 때 붉게 번쩍이는 전체 화면 이미지")]
        [SerializeField] Image failFlash;
        [SerializeField] TMP_Text lifeLabel;
        [SerializeField] TMP_Text jokerLabel;

        [Tooltip("상단 바 조커 카드 그림의 바탕과 문양")]
        [SerializeField] Sprite jokerCardFront;
        [SerializeField] Sprite jokerEmblem;
        [SerializeField] TMP_Text waveLabel;
        [SerializeField] TMP_Text combatLabel;
        [SerializeField] Button startButton;
        [SerializeField] TMP_Text startLabel;

        // 튜토리얼이 전투 시작 버튼을 가리킬 때 씀
        public Button StartButton => startButton;

        readonly Dictionary<EnemyInstance, EnemyView> views = new Dictionary<EnemyInstance, EnemyView>();
        readonly List<EnemyInstance> gone = new List<EnemyInstance>();

        // Dissolve 연출 중인 죽은 적
        // 전투가 끝나 views가 지워져도 연출이 끝까지 재생되도록 따로 둠
        readonly List<EnemyView> dying = new List<EnemyView>();

        // 적마다 다른 Flash, Dissolve 값을 넣기 위한 블록
        // (머티리얼 자체는 모든 적이 하나를 같이 쓰고, 적마다 복제하지 않음)
        MaterialPropertyBlock enemyBlock;

        // 적 경로 표시선
        LineRenderer trackFlow;

        SpriteRenderer[] hitPool;
        float[] hitBornAt;
        float[] hitScale;
        int hitCursor;

        // 총구에서 적까지 이어지는 Tracer·Beam 연출
        ShotEffects shotEffects;

        // 보스 등장·보스 처치·라이프 감소 때 카메라 흔들림
        ScreenShake shake;

        SpriteRenderer[] splashPool;
        float[] splashBornAt;

        // Splash 이펙트의 최대 scale과 지속 시간
        float[] splashFullScale;
        float[] splashSeconds;
        bool[] splashShowdown;
        int splashCursor;

        float lastHitSeen;
        float lastPierceSeen;
        float lastPelletSeen;
        float lastSplashSeen;

        string lastOutcome = string.Empty;

        // 상단 바의 조커 수·퇴장 점수 표시
        JokerHud jokerHud;

        Coroutine failFlashRoutine;
        Coroutine lifePopRoutine;

        // 보스 등장 Warning 연출을 그리는 전체 화면 이미지 (머티리얼이 없으면 null)
        Image bossWarning;
        Coroutine bossWarningRoutine;
        // 이번 전투에서 보스 등장 효과음·Warning 연출을 이미 틀었는지 (첫 보스 등장 때 한 번만 틂)
        bool bossWarned;

        // 라이프 위험 Vignette 연출을 그리는 전체 화면 이미지 (머티리얼이 없으면 null)
        Image lifeVignette;

        // 마지막으로 Vignette 세기를 넣은 라이프 (같으면 다시 넣지 않음)
        int shownVignetteLife = -1;

        // 마지막으로 착탄음 / 처치음을 낸 시각 (CombatSfxMinGap 간격 확인용)
        float lastImpactSfxAt = -1f;
        float lastDeathSfxAt = -1f;

        // 마지막으로 직선 관통 흔들림을 준 시각 (ShakePierceMinGap 간격 확인용)
        float lastPierceShakeAt = -1f;

        // 마지막으로 큰 폭발 흔들림을 준 시각 (ShakeBigSplashMinGap 간격 확인용)
        float lastBigSplashShakeAt = -1f;

        // 템페스트 연쇄 번개 - 지금 잇고 있는 발의 시각·쏜 칸, 마지막으로 닿은 적 위치, 지금까지 이은 적 수
        const string TempestId = "back_straight_flush";
        float chainTime = -1f;
        Vector2 chainOrigin;
        Vector2 chainFrom;
        int chainLinks;

        // 소버린 탄 - 지금 보고 있는 발의 시각·쏜 칸 (한 발에 총구 화염을 한 번만 띄우기 위함)
        const string SovereignId = "royal_straight_flush";
        const float RoyalImpactSize = 0.6f;
        const float RoyalImpactSeconds = 0.12f;
        float royalTime = -1f;
        Vector2 royalOrigin;

        // 올인 착탄 섬광 크기·시간
        const float AllInImpactSize = 1.6f;
        const float AllInImpactSeconds = 0.32f;

        // 커뮤니티 연쇄 폭발 - 착탄 뒤 반경 안 다섯 곳이 플랍(세 곳)·턴·리버 차례로 작게 터짐
        // 다섯 곳은 오각형 꼭짓점이고, 터지는 순서는 서로 떨어진 세 곳 다음 남은 두 곳
        const string CommunityId = "community";
        const float CommunityPointRatio = 0.55f;
        const float CommunityBlastRatio = 0.4f;
        static readonly int[] CommunityOrder = { 0, 2, 4, 1, 3 };
        static readonly float[] CommunityDelays = { 0.06f, 0.06f, 0.06f, 0.15f, 0.24f };

        void Awake()
        {
            startButton.onClick.AddListener(OnStart);
            controller.CombatStarted += OnCombatStarted;
            controller.CombatFinished += OnCombatFinished;
            BuildHitPool();
            shotEffects = new ShotEffects(boardRoot, additiveMaterial);
            shake = new ScreenShake(Camera.main != null ? Camera.main.transform : null);
            BuildSplashPool();
            BuildTrackFlow();
            BuildBossWarning();
            BuildLifeVignette();
            enemyBlock = new MaterialPropertyBlock();
        }

        // 대전에서는 준비 완료만 보내고, 전투는 두 사람이 모두 준비하면 서버가 시작함
        void OnStart()
        {
            if (GameSession.IsMatch)
            {
                MatchSession.Client.SendReady();
                return;
            }

            controller.StartCombat();
        }

        // 보스 등장 Warning 연출용 이미지를 만들어 둠
        // 머티리얼이 없으면 만들지 않음 (Warning 연출 없음)
        void BuildBossWarning()
        {
            if (bossWarningMaterial != null)
            {
                bossWarning = BuildScreenOverlay("BossWarning", bossWarningMaterial);
            }
        }

        // 라이프 위험 Vignette 연출용 이미지를 만들어 둠
        // 머티리얼이 없으면 만들지 않음 (Vignette 연출 없음)
        void BuildLifeVignette()
        {
            if (lifeVignetteMaterial != null)
            {
                lifeVignette = BuildScreenOverlay("LifeVignette", lifeVignetteMaterial);
            }
        }

        // failFlash와 같은 자리에 화면 전체를 덮는 꺼진 이미지를 만듦
        // 실행 중 값을 바꾸므로 머티리얼 에셋 대신 복제본을 씀
        Image BuildScreenOverlay(string name, Material source)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(failFlash.transform.parent, false);
            rect.SetSiblingIndex(failFlash.transform.GetSiblingIndex());
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = go.AddComponent<Image>();
            image.raycastTarget = false;
            image.enabled = false;
            image.material = new Material(source);
            return image;
        }

        // 라이프가 위험 기준(DangerLife) 이하면 Vignette를 켬
        // 라이프가 낮을수록 진해지고, 0(게임 오버)이면 끔
        void SyncLifeVignette()
        {
            if (lifeVignette == null)
            {
                return;
            }

            int life = controller.Stage.Life;
            int danger = controller.Stage.DangerLife;
            bool show = life > 0 && life <= danger;

            // 값이 바뀔 때만 넣어 매 프레임 Canvas를 다시 그리지 않게 함
            if (lifeVignette.enabled != show)
            {
                lifeVignette.enabled = show;
            }

            // 세기 = (danger + 1 - life) / danger (기준 라이프에서 1 / danger, 라이프 1에서 1)
            if (show && life != shownVignetteLife)
            {
                lifeVignette.material.SetFloat(VignetteIntensityId, (danger + 1 - life) / (float)danger);
                shownVignetteLife = life;
            }
        }

        // 트랙을 한 바퀴 도는 선을 만들어 둠 (무늬와 움직임은 TrackFlow 셰이더가 그림)
        void BuildTrackFlow()
        {
            // 머티리얼이 없으면 만들지 않음 (Flow 연출 없음)
            if (trackFlowMaterial == null)
            {
                return;
            }

            GameObject go = new GameObject("TrackFlow");
            go.transform.SetParent(boardRoot, false);

            trackFlow = go.AddComponent<LineRenderer>();
            trackFlow.useWorldSpace = false;
            trackFlow.loop = true;
            trackFlow.alignment = LineAlignment.View;
            trackFlow.textureMode = LineTextureMode.Stretch;
            trackFlow.sharedMaterial = trackFlowMaterial;
            trackFlow.widthMultiplier = FlowWidth;
            trackFlow.startColor = FlowColor;
            trackFlow.endColor = FlowColor;

            // 트랙 그림(-10)보다 위, 유닛·적보다 아래
            trackFlow.sortingOrder = -5;
            trackFlow.positionCount = FlowSegments;

            for (int i = 0; i < FlowSegments; i++)
            {
                trackFlow.SetPosition(i, GridBoard.TrackPosition(i / (float)FlowSegments));
            }
        }

        // 전투 중이 아닐 때만 적 경로를 보여줌 (전투 중에는 적과 이펙트를 가림)
        void SyncTrackFlow()
        {
            if (trackFlow != null)
            {
                trackFlow.enabled = controller.IsFighting == false;
            }
        }

        void BuildSplashPool()
        {
            splashPool = new SpriteRenderer[SplashPoolSize];
            splashBornAt = new float[SplashPoolSize];
            splashFullScale = new float[SplashPoolSize];
            splashSeconds = new float[SplashPoolSize];
            splashShowdown = new bool[SplashPoolSize];

            for (int i = 0; i < SplashPoolSize; i++)
            {
                GameObject gameObject = new GameObject("SplashEffect");
                gameObject.transform.SetParent(boardRoot, false);

                SpriteRenderer spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
                spriteRenderer.sortingOrder = 9;
                spriteRenderer.enabled = false;
                if (additiveMaterial != null)
                {
                    spriteRenderer.sharedMaterial = additiveMaterial;
                }

                splashPool[i] = spriteRenderer;
                splashBornAt[i] = float.NegativeInfinity;
            }
        }

        void BuildHitPool()
        {
            hitPool = new SpriteRenderer[HitPoolSize];
            hitBornAt = new float[HitPoolSize];
            hitScale = new float[HitPoolSize];

            for (int i = 0; i < HitPoolSize; i++)
            {
                GameObject go = new GameObject("HitEffect");
                go.transform.SetParent(boardRoot, false);

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = hitSprite;
                sr.sortingOrder = 9;
                sr.enabled = false;
                if (additiveMaterial != null)
                {
                    sr.sharedMaterial = additiveMaterial;
                }

                hitPool[i] = sr;
                hitBornAt[i] = float.NegativeInfinity;
            }
        }

        void OnCombatStarted(CombatContext combat)
        {
            lastOutcome = string.Empty;

            // 새 전투는 ElapsedTime이 0부터 다시 흐르므로 마지막으로 본 기록 시각을 되돌림
            lastHitSeen = -1f;
            lastPierceSeen = -1f;
            lastPelletSeen = -1f;
            lastSplashSeen = -1f;
            chainLinks = 0;
            royalTime = -1f;

            for (int i = 0; i < hitPool.Length; i++)
            {
                hitPool[i].enabled = false;
            }

            shotEffects.Clear();

            for (int i = 0; i < splashPool.Length; i++)
            {
                splashPool[i].enabled = false;
            }

            bossWarned = false;

            // 난이도가 급격히 오르는 첫 웨이브는 보스 등장과 같은 경고 연출로 알림
            if (combat.Wave.WaveNumber == controller.Stage.SurgeWave)
            {
                AudioManager.Instance?.Play(AudioManager.Sfx.BossAppear);
                shake.Add(ShakeBossAppear, ShakeBossAppearSeconds);

                if (bossWarning != null)
                {
                    RestartCoroutine(ref bossWarningRoutine, PlayBossWarning());
                }
            }
        }

        // 보스 등장 Warning 연출용 코루틴
        IEnumerator PlayBossWarning()
        {
            Material material = bossWarning.material;
            RectTransform rect = bossWarning.rectTransform;

            // 고리 중심 - 적이 나오는 트랙 시작점을 이미지 안의 0~1 좌표로 바꿈
            Vector3 spawn = boardRoot.TransformPoint(GridBoard.TrackPosition(0f));
            Vector2 screen = Camera.main.WorldToScreenPoint(spawn);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen, null, out Vector2 local);

            material.SetVector(WarningCenterId, Rect.PointToNormalized(rect.rect, local));
            material.SetFloat(WarningAspectId, rect.rect.width / rect.rect.height);
            bossWarning.enabled = true;

            for (float t = 0f; t < WarningSeconds; t += Time.deltaTime)
            {
                material.SetFloat(WarningProgressId, t / WarningSeconds);
                yield return null;
            }

            bossWarning.enabled = false;
        }

        void OnCombatFinished(CombatOutcome outcome, int unresolved)
        {
            if (outcome == CombatOutcome.Cleared)
            {
                lastOutcome = controller.LatestCombatContext.Wave.JokerReward > 0
                    ? Loc.T("combat.cleared_joker")
                    : Loc.T("combat.cleared");
            }
            else
            {
                int damage = controller.Stage.LastLifeLost;
                lastOutcome = controller.LatestCombatContext.UnresolvedBosses > 0
                    ? Loc.T("combat.timeout_boss")
                    : Loc.F("combat.timeout", unresolved, damage);

                if (damage > 0)
                {
                    shake.Add(ShakeLifeLoss, ShakeLifeLossSeconds);
                    RestartCoroutine(ref failFlashRoutine, PlayFailFlash());
                    RestartCoroutine(ref lifePopRoutine, PlayLifePop());
                }
            }

            ClearViews();
        }

        void RestartCoroutine(ref Coroutine routine, IEnumerator body)
        {
            if (routine != null)
            {
                StopCoroutine(routine);
            }

            routine = StartCoroutine(body);
        }

        // 시간 초과 실패 빨간색 화면 연출용 코루틴
        IEnumerator PlayFailFlash()
        {
            Color color = failFlash.color;

            for (float t = 0f; t < FailFlashSeconds; t += Time.deltaTime)
            {
                color.a = (1f - t / FailFlashSeconds) * FailFlashPeakAlpha;
                failFlash.color = color;
                yield return null;
            }

            color.a = 0f;
            failFlash.color = color;
        }

        // 라이프 감소 연출용 코루틴
        IEnumerator PlayLifePop()
        {
            Transform label = lifeLabel.transform;

            for (float t = 0f; t < LifePopSeconds; t += Time.deltaTime)
            {
                float ratio = t / LifePopSeconds;
                float scale = 1f + (LifePopScale - 1f) * Mathf.Sin(ratio * Mathf.PI);
                label.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }

            label.localScale = Vector3.one;
        }

        void Update()
        {
            SyncEnemies();
            SyncDying();
            SyncShotEffects();
            SyncHitEffects();
            SyncSplashEffects();
            shake.Tick();
            SyncTrackFlow();
            SyncLifeVignette();
            UpdateLabels();
        }

        void SyncHitEffects()
        {
            CombatContext combat = controller.LatestCombatContext;

            if (combat != null)
            {
                IReadOnlyList<CombatContext.HitEvent> recent = combat.RecentHits;
                bool anyNewHit = false;

                for (int i = 0; i < recent.Count; i++)
                {
                    if (recent[i].Time <= lastHitSeen)
                    {
                        continue;
                    }

                    bool tempest = recent[i].Source != null && recent[i].Source.Id == TempestId;
                    float hitDelay = tempest ? SpawnTempestChain(recent[i]) : 0f;

                    // 체크레이즈는 탄이 그 적에 닿을 때 맞은 것으로 보이게 늦추고 칩을 내려앉힘
                    if (recent[i].Source != null && recent[i].Source.Id == ShotEffects.CheckRaiseId)
                    {
                        hitDelay = ShotEffects.RaiseHitDelay(recent[i].Source, recent[i].Origin, recent[i].Direction, recent[i].Position);
                        shotEffects.SpawnChip(recent[i].Position, hitDelay);
                    }

                    // 잭팟은 탄이 닿을 때 반짝임
                    if (recent[i].Source != null && recent[i].Source.Id == ShotEffects.JackpotId)
                    {
                        hitDelay = ShotEffects.GoldHitDelay;
                        shotEffects.SpawnGlint(recent[i].Position, hitDelay);
                    }
                    bool salvo = recent[i].SalvoRound > 0;
                    if (salvo)
                    {
                        var hit = recent[i];
                        hitDelay = ShotEffects.GoldHitDelay;
                        shotEffects.SpawnGoldShot(hit.Source, hit.Origin, hit.Direction, hit.Position);
                        shotEffects.SpawnGlint(hit.Position, hitDelay, hit.Source.SalvoIcon(hit.SalvoRound - 1),
                            hit.SalvoRound == CombatContext.SalvoSize);
                    }
                    bool sovereign = recent[i].Source != null && recent[i].Source.Id == SovereignId;
                    if (sovereign)
                    {
                        SpawnRoyalShot(recent[i]);
                    }

                    // 올인은 전용 관통탄을 쏘고, 탄이 닿을 때 맞은 것으로 보이게 늦춰 큰 착탄 섬광을 띄움
                    bool allIn = recent[i].Source != null && recent[i].Source.Id == ShotEffects.AllInId;
                    if (allIn)
                    {
                        hitDelay = ShotEffects.AllInHitDelay(recent[i].Source, recent[i].Origin, recent[i].Direction, recent[i].Position);
                        shotEffects.SpawnAllInShot(recent[i].Source, recent[i].Origin, recent[i].Direction, recent[i].Position);
                        shotEffects.SpawnSniperImpact(recent[i].Position, AllInImpactSize, delay: hitDelay, seconds: AllInImpactSeconds);
                    }

                    Spawn(recent[i].Position, recent[i].Source, hitDelay, recent[i].IsRiver ? RiverHitScale : 1f);
                    if (recent[i].Source != null && recent[i].Source.StraightPierce)
                        shotEffects.SpawnSniperImpact(recent[i].Position, delay: hitDelay);
                    anyNewHit = true;

                    // 범위 공격은 맞은 적마다가 아니라 한 발에 한 번 착탄 지점으로 Tracer를 그림 (SpawnSplash)
                    // 템페스트는 Tracer 대신 연쇄 번개를, 소버린·올인은 전용 탄을 그림
                    if (!salvo && tempest == false && sovereign == false && allIn == false && recent[i].Source != null && recent[i].Source.Pattern != AttackPattern.Splash
                        && recent[i].Source.Pattern != AttackPattern.Shotgun)
                    {
                        shotEffects.SpawnTracer(recent[i].Source, recent[i].Origin, recent[i].Direction, recent[i].Position);
                    }

                    // 발사음과 Splash·Pierce 착탄음은 피격마다 요청 (최소 간격은 AudioManager가 cooldown으로 확인)
                    if (recent[i].Source != null)
                    {
                        AudioManager.Instance?.Play(AudioManager.FireCue(recent[i].Source, recent[i].SalvoRound));

                        AttackPattern pattern = recent[i].Source.Pattern;

                        if (pattern == AttackPattern.Splash)
                        {
                            AudioManager.Instance?.Play(AudioManager.Sfx.ImpactSplash);
                        }
                        else if (pattern == AttackPattern.Pierce)
                        {
                            AudioManager.Instance?.Play(AudioManager.Sfx.ImpactPierce);
                        }
                    }
                }

                if (anyNewHit && Time.time - lastImpactSfxAt >= CombatSfxMinGap)
                {
                    AudioManager.Instance?.Play(AudioManager.Sfx.ImpactHit);
                    lastImpactSfxAt = Time.time;
                }

                lastHitSeen = combat.ElapsedTime;
            }

            // 풀에서 수명이 지난 타격 이펙트는 끄고
            // 살아 있는 것은 시간에 따라 크기가 커지며 사라지게 함
            for (int i = 0; i < hitPool.Length; i++)
            {
                if (hitPool[i].enabled == false)
                {
                    continue;
                }

                float age = Time.time - hitBornAt[i];

                // 범위 공격 타격은 포탄이 닿을 때까지 크기 0으로 기다림
                if (age < 0f)
                {
                    continue;
                }

                if (age >= HitSeconds)
                {
                    hitPool[i].enabled = false;
                    continue;
                }

                float t = age / HitSeconds;
                float scale = hitScale[i] * (0.6f + 0.7f * t);
                hitPool[i].transform.localScale = new Vector3(scale, scale, 1f);

                Color c = hitPool[i].color;
                c.a = 1f - t * t;
                hitPool[i].color = DisplayPreferences.EffectColor(c);
            }
        }

        // 새 관통 기록마다 Beam을 그리고, 살아 있는 Tracer·Beam을 갱신
        void SyncShotEffects()
        {
            CombatContext combat = controller.LatestCombatContext;

            if (combat != null)
            {
                IReadOnlyList<CombatContext.PierceEvent> recent = combat.RecentPierces;

                for (int i = 0; i < recent.Count; i++)
                {
                    if (recent[i].Time <= lastPierceSeen)
                    {
                        continue;
                    }

                    shotEffects.SpawnBeam(recent[i].Source, recent[i].Origin, recent[i].Direction, recent[i].Target, recent[i].Length);
                    if (recent[i].Source.StraightPierce && Time.time - lastPierceShakeAt >= ShakePierceMinGap)
                    {
                        shake.Add(ShakePierce, ShakePierceSeconds, true);
                        lastPierceShakeAt = Time.time;
                    }
                }

                lastPierceSeen = combat.ElapsedTime;
                foreach (var pellet in combat.RecentPellets)
                {
                    if (pellet.Time <= lastPelletSeen) continue;
                    if (pellet.Source.Id == ShotEffects.JackpotId)
                        shotEffects.SpawnGoldShot(pellet.Source, pellet.Origin, pellet.Direction, pellet.Target);
                    else
                        shotEffects.SpawnTracer(pellet.Source, pellet.Origin, pellet.Direction, pellet.Target);
                    AudioManager.Instance?.Play(AudioManager.FireCue(pellet.Source));
                }
                lastPelletSeen = combat.ElapsedTime;
            }

            shotEffects.Tick();
        }

        void SyncSplashEffects()
        {
            CombatContext combat = controller.LatestCombatContext;

            if (combat != null)
            {
                IReadOnlyList<CombatContext.SplashEvent> recent = combat.RecentSplashes;

                for (int i = 0; i < recent.Count; i++)
                {
                    if (recent[i].Time <= lastSplashSeen)
                    {
                        continue;
                    }

                    SpawnSplash(recent[i]);
                }

                lastSplashSeen = combat.ElapsedTime;
            }

            // Splash 이펙트는 처음 SplashGrowRatio 구간에서 조금 넘치게 커졌다가 원래 크기로 돌아오고
            // 흰빛에서 주황, 어두운 빨강으로 식으며 옅어짐
            for (int i = 0; i < splashPool.Length; i++)
            {
                if (splashPool[i].enabled == false)
                {
                    continue;
                }

                float age = Time.time - splashBornAt[i];

                // 포탄이 닿을 때까지 투명하게 기다림
                if (age < 0f)
                {
                    continue;
                }

                if (age >= splashSeconds[i])
                {
                    splashPool[i].enabled = false;
                    continue;
                }

                float t = age / splashSeconds[i];
                float ratio;
                if (t < SplashGrowRatio)
                {
                    float grow = 1f - (1f - t / SplashGrowRatio) * (1f - t / SplashGrowRatio);
                    ratio = Mathf.Lerp(SplashStartScale, SplashOvershoot, grow);
                }
                else
                {
                    ratio = Mathf.Lerp(SplashOvershoot, 1f, Mathf.Min(1f, (t - SplashGrowRatio) / 0.25f));
                }
                float scale = splashFullScale[i] * ratio;

                splashPool[i].transform.localScale = new Vector3(scale, scale, 1f);

                Color c = t < 0.4f
                    ? Color.Lerp(new Color(1f, 1f, 0.85f), new Color(1f, 0.6f, 0.3f), t / 0.4f)
                    : Color.Lerp(new Color(1f, 0.6f, 0.3f), new Color(0.75f, 0.22f, 0.12f), (t - 0.4f) / 0.6f);

                // 뒤쪽은 충격파 링·파편이 맡으므로 폭발 그림은 빨리 사라지게 함
                c.a = (1f - t) * (1f - t);
                if (splashShowdown[i])
                {
                    c = Color.Lerp(new Color(1f, 0.95f, 0.8f), new Color(0.8f, 0.3f, 0.65f), t);
                    c.a = Mathf.Pow(1f - t, 1.4f);
                }
                splashPool[i].color = DisplayPreferences.EffectColor(c);
            }
        }

        // 폭발 연출 시간 (반경이 클수록 길게 남김)
        static float SplashSecondsFor(float radius)
        {
            return Mathf.Clamp(0.16f + 0.08f * radius, 0.2f, 0.36f);
        }

        // 착탄 지점에 splashRadius 크기의 폭발이 나타나도록 함
        // (폭발 이펙트는 splashPool에서 꺼내옴)
        void SpawnSplash(CombatContext.SplashEvent splash)
        {
            // 폭발 이펙트가 없어도 포탄 Tracer는 그림
            shotEffects.SpawnTracer(splash.Source, splash.Origin, splash.Direction, splash.Position);

            // 포탄이 닿는 순간에 섬광·충격파 링·파편이 터지도록 늦춤
            float delay = ShotEffects.ShellTravelSeconds;
            bool showdown = splash.Source != null && splash.Source.Id == "showdown";
            float seconds = showdown ? 0.6f : SplashSecondsFor(splash.Radius);
            shotEffects.SpawnBlast(splash.Position, splash.Radius, delay, seconds, showdown);

            Sprite sprite = splash.Source != null && splash.Source.SplashEffect != null
                ? splash.Source.SplashEffect
                : splashSprite;

            if (splash.Radius >= BigSplashRadius && Time.time - lastBigSplashShakeAt >= ShakeBigSplashMinGap)
            {
                shake.Add(ShakeBigSplash, ShakeBigSplashSeconds, true);
                lastBigSplashShakeAt = Time.time;
            }

            SpawnFireball(sprite, splash.Position, splash.Radius, seconds, showdown, delay);

            if (splash.Source != null && splash.Source.Id == CommunityId)
            {
                SpawnCommunityChain(sprite, splash.Position, splash.Radius, delay);
            }
        }

        // 착탄 중심 둘레 다섯 곳에서 작은 폭발을 플랍·턴·리버 차례로 터뜨림 (보이는 연출만, 피해는 그대로)
        void SpawnCommunityChain(Sprite sprite, Vector2 center, float radius, float delay)
        {
            float baseAngle = Random.Range(0f, 360f);
            float small = radius * CommunityBlastRatio;
            float seconds = SplashSecondsFor(small);
            for (int k = 0; k < CommunityOrder.Length; k++)
            {
                float radians = (baseAngle + CommunityOrder[k] * 72f) * Mathf.Deg2Rad;
                Vector2 position = center + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius * CommunityPointRatio;
                float at = delay + CommunityDelays[k];
                shotEffects.SpawnBlast(position, small, at, seconds, false, false);
                SpawnFireball(sprite, position, small, seconds, false, at);
            }
        }

        // 폭발 그림 하나를 풀에서 꺼내 delay초 뒤 position에 radius 크기로 터뜨림
        void SpawnFireball(Sprite sprite, Vector2 position, float radius, float seconds, bool showdown, float delay)
        {
            if (sprite == null)
            {
                return;
            }

            int index = splashCursor;
            splashCursor = (splashCursor + 1) % splashPool.Length;

            SpriteRenderer sr = splashPool[index];
            sr.sprite = sprite;
            sr.transform.localPosition = new Vector3(position.x, position.y, 0f);

            // 같은 그림이 같은 모양으로 반복되지 않게 매번 돌리고 뒤집음
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            sr.flipX = Random.value < 0.5f;

            Vector2 spriteSize = sprite.bounds.size;
            float fullScale = radius * 2f * SplashFireballRatio / spriteSize.x;
            splashFullScale[index] = fullScale;
            splashSeconds[index] = seconds;
            splashShowdown[index] = showdown;
            sr.transform.localScale = new Vector3(fullScale * SplashStartScale, fullScale * SplashStartScale, 1f);

            sr.color = Color.clear;
            sr.enabled = true;
            splashBornAt[index] = Time.time + delay;
        }

        // 공격 방식별 타격 이펙트 크기
        static float HitScaleOf(UnitDefinition source)
        {
            if (source != null && source.StraightPierce)
                return 0.9f;
            switch (source != null ? source.Pattern : AttackPattern.Rapid)
            {
                case AttackPattern.Heavy:
                    return HitScaleHeavy;
                case AttackPattern.Splash:
                    return HitScaleSplash;
                case AttackPattern.Pierce:
                    return HitScalePierce;
                default:
                    return HitScaleRapid;
            }
        }

        // 템페스트 타격 하나를 연쇄 번개로 이음 (돌려주는 값은 그 적에 번개가 닿기까지의 시간)
        // 한 발에 맞은 적은 같은 시각·같은 칸으로 첫 적부터 차례로 기록되므로 앞 적에서 다음 적으로 이음
        float SpawnTempestChain(CombatContext.HitEvent hit)
        {
            bool sameShot = chainLinks > 0 && hit.Time == chainTime && hit.Origin == chainOrigin;
            float delay = 0f;
            if (sameShot)
            {
                shotEffects.SpawnLightningLink(chainFrom, hit.Position, chainLinks);
                delay = chainLinks * ShotEffects.BoltChainDelay;
                chainLinks++;
            }
            else
            {
                shotEffects.SpawnLightningShot(hit.Source, hit.Origin, hit.Direction, hit.Position);
                chainTime = hit.Time;
                chainOrigin = hit.Origin;
                chainLinks = 1;
            }

            chainFrom = hit.Position;
            return delay;
        }

        // 소버린 타격 하나에 전용 탄과 금빛 파편 충격을 그리고, 한 발의 첫 타격에만 총구 화염을 띄움
        // 한 발에 맞은 적은 같은 시각·같은 칸으로 연달아 기록되므로 둘 중 하나가 바뀌면 새 발로 봄
        void SpawnRoyalShot(CombatContext.HitEvent hit)
        {
            shotEffects.SpawnRoyalShot(hit.Source, hit.Origin, hit.Direction, hit.Position);
            shotEffects.SpawnSniperImpact(hit.Position, RoyalImpactSize, seconds: RoyalImpactSeconds);
            if (hit.Time == royalTime && hit.Origin == royalOrigin)
            {
                return;
            }

            royalTime = hit.Time;
            royalOrigin = hit.Origin;
            shotEffects.SpawnRoyalMuzzle(hit.Source, hit.Origin, hit.Direction, hit.Position);
        }

        // 리버로 강해진 공격의 타격 이펙트를 키우는 배율
        const float RiverHitScale = 1.7f;

        // 타격 이펙트 하나를 풀에서 꺼내 맞은 위치에 띄움 (delay초 뒤에 나타남, scale은 크기 배율)
        void Spawn(Vector2 position, UnitDefinition source, float delay = 0f, float scale = 1f)
        {
            int index = hitCursor;
            hitCursor = (hitCursor + 1) % hitPool.Length;

            SpriteRenderer sr = hitPool[index];

            sr.sprite = source != null && source.HitEffect != null ? source.HitEffect : hitSprite;

            Vector2 jitter = Random.insideUnitCircle * HitJitter;
            sr.transform.localPosition = new Vector3(position.x + jitter.x, position.y + jitter.y, 0f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            sr.transform.localScale = Vector3.zero;
            hitScale[index] = HitScaleOf(source) * scale;
            sr.color = DisplayPreferences.EffectColor(Color.white);
            sr.enabled = true;

            // 범위 공격은 포탄이 착탄 지점에 닿는 순간 맞은 것으로 보이게 늦춤
            bool shell = source != null && source.Pattern == AttackPattern.Splash;
            hitBornAt[index] = Time.time + delay + (shell ? ShotEffects.ShellTravelSeconds : 0f);
        }

        void SyncEnemies()
        {
            CombatContext combat = controller.LatestCombatContext;

            if (combat == null || controller.IsFighting == false)
            {
                return;
            }

            IReadOnlyList<EnemyInstance> enemies = combat.Enemies;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyInstance enemy = enemies[i];

                if (views.TryGetValue(enemy, out EnemyView view) == false)
                {
                    view = CreateView(enemy);
                    views.Add(enemy, view);

                    if (bossWarned == false && enemy.Definition.Type == EnemyType.Boss)
                    {
                        bossWarned = true;
                        AudioManager.Instance?.Play(AudioManager.Sfx.BossAppear);
                        shake.Add(ShakeBossAppear, ShakeBossAppearSeconds);

                        if (bossWarning != null)
                        {
                            RestartCoroutine(ref bossWarningRoutine, PlayBossWarning());
                        }
                    }
                }

                float progress = enemy.ProgressAfter(controller.SecondsSinceTick);
                Vector2 local = GridBoard.TrackPosition(progress);
                view.Root.localPosition = new Vector3(local.x, local.y, 0f);

                if (enemy.Definition.HasArt)
                {
                    view.Body.sprite = enemy.Definition.WalkArt(progress);
                }

                float ratio = Mathf.Clamp01(enemy.Hp / enemy.MaxHp);
                SetBar(view, ratio);
                SyncHitFlash(view, enemy.Hp);
                SyncMark(view, enemy.IsMarked(combat.ElapsedTime));
            }

            // 죽어서 목록에서 빠진 적의 표시를 지움
            gone.Clear();

            foreach (KeyValuePair<EnemyInstance, EnemyView> pair in views)
            {
                if (pair.Key.IsAlive == false || Contains(enemies, pair.Key) == false)
                {
                    gone.Add(pair.Key);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                if (gone[i].IsAlive == false && gone[i].Definition.Type == EnemyType.Boss)
                {
                    AudioManager.Instance?.Play(AudioManager.Sfx.EnemyDeathBig);
                }

                RemoveView(gone[i]);
            }

            // 이번 프레임에 죽은 적이 있으면 일반 처치음을 한 번만 냄
            if (gone.Count > 0 && Time.time - lastDeathSfxAt >= CombatSfxMinGap)
            {
                AudioManager.Instance?.Play(AudioManager.Sfx.EnemyDeath);
                lastDeathSfxAt = Time.time;
            }
        }

        void SyncMark(EnemyView view, bool marked)
        {
            if (marked && view.Mark == null)
            {
                float size = view.IsBoss ? BossMarkSize : MarkSize;
                int order = view.BarFill.sortingOrder + 2;
                view.Mark = BarPiece("Mark", view.Root, BossBarBackColor, order);
                view.Mark.transform.localScale = new Vector3(size, size, 1f);
                view.Mark.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                view.Mark.transform.localPosition = new Vector3((view.BarWidth + BarBorder) * 0.5f, view.BarOffset, 0f);

                // 어두운 바탕 위에 조금 작게 얹어 밝은 바닥에서도 보이게 함
                BarPiece("MarkFill", view.Mark.transform, MarkColor, order + 1).transform.localScale = new Vector3(0.66f, 0.66f, 1f);
            }

            if (view.Mark != null && view.Mark.gameObject.activeSelf != marked)
            {
                view.Mark.gameObject.SetActive(marked);
            }
        }

        // 체력이 줄었으면 맞은 것으로 보고 Flash 연출을 다시 시작함
        // Flash 세기는 맞은 순간 1 -> FlashSeconds 뒤 0, 몸통 크기도 같은 비율로 돌아옴
        void SyncHitFlash(EnemyView view, float hp)
        {
            if (hp < view.LastHp)
            {
                view.HitAt = Time.time;
            }
            view.LastHp = hp;

            float flash = 1f - Mathf.Clamp01((Time.time - view.HitAt) / FlashSeconds);
            float scale = view.BaseScale * (1f + (FlashPopScale - 1f) * flash);
            view.Body.transform.localScale = new Vector3(scale, scale, 1f);
            SetEnemyBlock(view.Body, flash, 0f);
        }

        // 적 표시를 views에서 뺌
        // 죽은 적은 체력 바·Aura를 숨기고 Dissolve 목록으로 넘김
        // 트랙 끝으로 빠져나간 적은 바로 지움
        void RemoveView(EnemyInstance enemy)
        {
            EnemyView view = views[enemy];
            views.Remove(enemy);

            if (enemy.IsAlive)
            {
                Destroy(view.Root.gameObject);
                return;
            }

            // 보스가 마지막 적이면 전투가 바로 끝나 ClearViews로 들어오므로 흔들림을 여기서 시작함
            // (그때의 처치음은 AudioManager가 재생)
            if (view.IsBoss)
            {
                shake.Add(ShakeBossDeath, ShakeBossDeathSeconds);
            }

            view.BarBack.enabled = false;
            view.BarFill.enabled = false;
            SyncMark(view, false);

            if (view.IsBoss)
            {
                view.BarFrame.enabled = false;
                view.BarGem.enabled = false;
            }

            if (view.Aura != null)
            {
                view.Aura.enabled = false;
            }

            view.DiedPosition = view.Root.localPosition;
            view.DyingAt = Time.time + (view.IsBoss || IsKilledByAllIn(enemy) ? HitStopSeconds : 0f);
            dying.Add(view);
        }

        // 마지막으로 때린 유닛이 올인인지 (피격 기록을 최근 것부터 봄)
        bool IsKilledByAllIn(EnemyInstance enemy)
        {
            IReadOnlyList<CombatContext.HitEvent> hits = controller.LatestCombatContext.RecentHits;

            for (int i = hits.Count - 1; i >= 0; i--)
            {
                if (hits[i].Target == enemy)
                {
                    return hits[i].Source != null && hits[i].Source.Id == ShotEffects.AllInId;
                }
            }

            return false;
        }

        // Dissolve 진행도를 0 -> 1로 올리고, 다 사라진 적은 지움
        void SyncDying()
        {
            for (int i = dying.Count - 1; i >= 0; i--)
            {
                EnemyView view = dying[i];
                float t = (Time.time - view.DyingAt) / DissolveSeconds;

                if (t < 0f)
                {
                    HoldDying(view);
                    continue;
                }

                view.Root.localPosition = view.DiedPosition;
                view.Body.transform.localScale = new Vector3(view.BaseScale, view.BaseScale, 1f);

                if (t >= 1f)
                {
                    Destroy(view.Root.gameObject);
                    dying.RemoveAt(i);
                    continue;
                }

                SetEnemyBlock(view.Body, 0f, t);
            }
        }

        // 히트스톱 동안 맞은 모습(밝게, 조금 크게)을 유지하며 좌우로 작게 떪 (화면 흔들림을 끄면 떨지 않음)
        void HoldDying(EnemyView view)
        {
            float jitter = DisplayPreferences.ShakeEnabled ? Mathf.Sin(Time.time * HitStopJitterSpeed) * HitStopJitter : 0f;
            view.Root.localPosition = view.DiedPosition + new Vector3(jitter, 0f, 0f);

            float scale = view.BaseScale * FlashPopScale;
            view.Body.transform.localScale = new Vector3(scale, scale, 1f);
            SetEnemyBlock(view.Body, HitStopFlash, 0f);
        }

        // 적 몸통에 Flash·Dissolve 값을 넣음
        void SetEnemyBlock(SpriteRenderer body, float flash, float dissolve)
        {
            // 둘 다 0이면 블록을 비워 머티리얼 기본값(0)으로 그림
            // 블록이 없는 적끼리는 SRP Batcher로 묶여 SetPass가 줄어듦
            if (flash <= 0f && dissolve <= 0f)
            {
                if (body.HasPropertyBlock())
                {
                    body.SetPropertyBlock(null);
                }

                return;
            }

            // SetPropertyBlock은 렌더러의 블록을 통째로 바꾸므로
            // 이 렌더러에만 따로 넣어 둔 셰이더 값을 먼저 읽어 와 Flash·Dissolve 값만 바꿔 다시 넣음
            body.GetPropertyBlock(enemyBlock);
            enemyBlock.SetFloat(FlashAmountId, flash);
            enemyBlock.SetFloat(DissolveId, dissolve);
            body.SetPropertyBlock(enemyBlock);
        }

        static bool Contains(IReadOnlyList<EnemyInstance> list, EnemyInstance target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                {
                    return true;
                }
            }

            return false;
        }

        // 체력 바 갱신 (체력이 100%면 숨김)
        // 일반 적은 맞은 뒤에만 보이고, 보스는 처음부터 늘 보임
        static void SetBar(EnemyView view, float ratio)
        {
            bool shown = ratio < 1f || view.IsBoss;

            view.BarBack.enabled = shown;
            view.BarFill.enabled = shown;

            if (shown == false)
            {
                return;
            }

            // Square 스프라이트는 pivot이 가운데라 왼쪽 끝을 고정하려면 위치를 함께 밀어야 함
            view.BarFill.transform.localScale = new Vector3(view.BarWidth * ratio, view.BarHeight, 1f);
            view.BarFill.transform.localPosition = new Vector3(-view.BarWidth * (1f - ratio) * 0.5f, view.BarOffset, 0f);
        }

        // 적 하나의 몸통·체력 바 생성
        // 체력 바 높이 - 4방향 그림 중 가장 낮은 그림의 맨 아래보다 gap만큼 아래 (바 두께 절반도 더함)
        // 방향을 바꿔도 바가 오르내리지 않게 가장 낮은 그림에 맞춤
        internal static float FeetBarOffset(EnemyDefinition definition, float scale, Sprite fallback, float gap, float barHeight)
        {
            float bottom = fallback != null ? fallback.bounds.min.y : 0f;
            if (definition.HasArt)
            {
                bottom = Mathf.Min(
                    Mathf.Min(definition.ArtFor(AimDirection.Down).bounds.min.y, definition.ArtFor(AimDirection.Up).bounds.min.y),
                    Mathf.Min(definition.ArtFor(AimDirection.Left).bounds.min.y, definition.ArtFor(AimDirection.Right).bounds.min.y));
            }

            return bottom * scale - gap - barHeight * 0.5f;
        }

        // 체력 바 조각 하나 (Square 스프라이트를 색칠해 씀)
        SpriteRenderer BarPiece(string name, Transform parent, Color color, int order)
        {
            SpriteRenderer piece = new GameObject(name).AddComponent<SpriteRenderer>();
            piece.transform.SetParent(parent, false);
            piece.sprite = enemySprite;
            piece.color = color;
            piece.sortingOrder = order;
            return piece;
        }

        EnemyView CreateView(EnemyInstance enemy)
        {
            GameObject root = new GameObject("Enemy_" + enemy.Definition.Id);
            root.transform.SetParent(boardRoot, false);

            bool hasArt = enemy.Definition.HasArt;
            float scale = BodyScale * enemy.Definition.VisualScale;

            SpriteRenderer body = new GameObject("Body").AddComponent<SpriteRenderer>();
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(scale, scale, 1f);
            body.sprite = hasArt ? enemy.Definition.ArtFor(GridBoard.TrackDirection(enemy.Progress)) : enemySprite;
            body.color = hasArt ? Color.white : enemy.Definition.PlaceholderColor;
            body.sortingOrder = 5;
            // 머티리얼이 없으면 기본 스프라이트로 그림 (Flash·Dissolve 연출 없음)
            if (enemyMaterial != null)
            {
                body.sharedMaterial = enemyMaterial;
            }

            bool boss = enemy.Definition.Type == EnemyType.Boss;
            float barWidth = boss ? BossBarWidth : BarWidth;
            float barHeight = boss ? BossBarHeight : BarHeight;
            float barOffset = FeetBarOffset(enemy.Definition, scale, body.sprite, boss ? BossBarGap : BarGap, barHeight);
            // 바 순서 기준 (바탕 +1, 체력 +2) - 일반 적은 몸(5) 바로 위, 보스는 타격·Tracer(8~9)보다 위
            int barOrder = boss ? 10 : 5;

            SpriteRenderer back = BarPiece("BarBack", root.transform, boss ? BossBarBackColor : BarBackColor, barOrder + 1);
            back.transform.localScale = new Vector3(barWidth + BarBorder, barHeight + BarBorder, 1f);
            back.transform.localPosition = new Vector3(0f, barOffset, 0f);

            SpriteRenderer fill = BarPiece("BarFill", root.transform, boss ? BossBarFillColor : BarFillColor, barOrder + 2);

            EnemyView view = new EnemyView
            {
                Root = root.transform, Body = body, BarBack = back, BarFill = fill,
                BarWidth = barWidth, BarHeight = barHeight, BarOffset = barOffset, IsBoss = boss,
                BaseScale = scale, LastHp = enemy.Hp, Aura = CreateAura(enemy, root.transform, scale)
            };

            if (boss)
            {
                // 바 뒤 금색 테두리
                view.BarFrame = BarPiece("BarFrame", root.transform, BossBarFrameColor, barOrder);
                view.BarFrame.transform.localScale = new Vector3(barWidth + BarBorder + BossBarFrame * 2f, barHeight + BarBorder + BossBarFrame * 2f, 1f);
                view.BarFrame.transform.localPosition = new Vector3(0f, barOffset, 0f);

                // 바 왼쪽 끝의 금색 보석 (45도 돌린 사각형)
                view.BarGem = BarPiece("BarGem", root.transform, BossBarFrameColor, barOrder + 3);
                view.BarGem.transform.localScale = new Vector3(BossGemSize, BossGemSize, 1f);
                view.BarGem.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                view.BarGem.transform.localPosition = new Vector3(-(barWidth + BarBorder) * 0.5f, barOffset, 0f);
            }

            SetBar(view, 1f);
            return view;
        }

        // 보스 발밑 Aura 생성
        // 보스가 아니거나 머티리얼이 없으면 Aura를 만들지 않음
        SpriteRenderer CreateAura(EnemyInstance enemy, Transform root, float bodyScale)
        {
            if (enemy.Definition.Type != EnemyType.Boss || bossAuraMaterial == null)
            {
                return null;
            }

            SpriteRenderer aura = new GameObject("Aura").AddComponent<SpriteRenderer>();
            aura.transform.SetParent(root, false);
            aura.transform.localScale = new Vector3(bodyScale * AuraWidth, bodyScale * AuraWidth * AuraFlatten, 1f);
            aura.sprite = enemySprite;
            aura.sharedMaterial = bossAuraMaterial;

            Color color = enemy.Definition.PlaceholderColor;
            color.a = AuraAlpha;
            aura.color = color;

            // 적 경로 표시선(-5)보다 위, 유닛·적보다 아래
            aura.sortingOrder = -4;
            return aura;
        }

        // 전투가 끝나면 남은 적 표시를 지움
        // 마지막 적은 이 프레임에 막 죽었을 수 있어 바로 지우지 않고 RemoveView를 호출해 Dissolve 연출을 남김
        void ClearViews()
        {
            gone.Clear();
            gone.AddRange(views.Keys);

            for (int i = 0; i < gone.Count; i++)
            {
                RemoveView(gone[i]);
            }
        }

        void UpdateLabels()
        {
            StageContext stage = controller.Stage;
            // 하우스 룰로 최대 라이프가 줄었으면 최대값만 경고색
            string maxColor = stage.MaxLife < stage.StartingLife ? UiStyle.WarningHex : UiStyle.MutedHex;
            lifeLabel.text = $"<color=#FF6B6E>♥</color> {stage.Life}<size=70%><color={maxColor}>/{stage.MaxLife}</color></size>";

            // 퇴장할지 바로 정할 수 있게 0이어도 늘 보여줌
            jokerHud ??= new JokerHud(jokerLabel, jokerCardFront, jokerEmblem);
            jokerHud.Show(stage.Jokers, stage.RetirePoints, stage.RetireGoal);

            if (stage.IsGameOver)
            {
                waveLabel.text = Loc.T("combat.game_over");
            }
            else if (stage.IsAllWavesCleared)
            {
                waveLabel.text = Loc.T("combat.stage_clear");
            }
            else
            {
                string wave = Loc.F("combat.round", stage.CurrentWave.WaveNumber, stage.TotalWaves);
                HouseRule rule = controller.CurrentRule;
                // 하우스 룰은 카드를 고를 때마다 적 체력이 오르므로 웨이브 아래에 늘 보여줌
                waveLabel.text = rule == null ? wave
                    : $"{wave}\n<size=65%><color={UiStyle.MutedHex}>{Loc.F("house.enemy_hp", HouseCardText.Percent(rule.EnemyHpBonus))}</color></size>";
            }

            bool waiting = GameSession.IsMatch && MatchSession.Client.IsReady;
            startButton.interactable = controller.CanStart && waiting == false;
            startLabel.text = Loc.T(controller.IsFighting ? "combat.fighting"
                : waiting ? "match.waiting"
                : GameSession.IsMatch ? "match.ready" : "combat.start");

            if (controller.IsFighting)
            {
                CombatContext combat = controller.LatestCombatContext;
                float left = Mathf.Max(0f, combat.TimeLimit - combat.ElapsedTime);
                string status = Loc.F("combat.time_left", left, DescribeEnemies(combat));
                combatLabel.text = PhaseInfoPanel.IsTimeLow(combat) ? $"<color={UiStyle.WarningHex}>{status}</color>" : status;
                return;
            }

            combatLabel.text = lastOutcome;
        }

        // 전투 중 적 수 표기 (트랙 위 적, 아직 나오지 않은 적)
        static string DescribeEnemies(CombatContext combat)
        {
            int alive = combat.RemainingEnemies;
            int pending = combat.UnresolvedEnemies - alive;

            if (pending <= 0)
            {
                return Loc.F("combat.enemies", alive);
            }

            if (alive == 0)
            {
                return Loc.F("combat.next_spawn", combat.SecondsToNextSpawn, pending);
            }

            return Loc.F("combat.enemies_pending", alive, pending);
        }
    }
}
