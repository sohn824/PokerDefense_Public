using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * ShotEffects
     *
     * 총구에서 적까지 이어지는 발사 연출을 그리는 클래스 (CombatScreen이 만들고 매 프레임 Tick 호출)
     * Tracer - 연사·강타·다중·범위 공격의 탄이 총구에서 적까지 빠르게 날아가는 빛 줄기
     * Beam - 관통 공격이 총구에서 뻗어 나가 적을 지나 관통 길이만큼 이어지는 광선
     * Flash - 광선이 시작되는 총구에 잠깐 뜨는 빛 덩어리
     * Blast - 범위 공격 착탄 지점의 섬광·충격파 링·파편 (폭발 그림은 CombatScreen이 따로 그림)
     * Bolt - 템페스트가 총구에서 첫 적, 다음 적으로 차례로 튀게 그리는 연쇄 번개
     * Wheel - 템페스트 번개가 처음 닿은 적에 잠깐 도는 눈금 다섯 개짜리 고리 (A-2-3-4-5 바퀴)
     * Royal - 소버린 탄 (진홍 번짐 위의 금백색 심과 빛나는 탄두), 한 발마다 총구에서 쏘는 방향으로 뻗는 금빛 화염
     * Raise - 체크레이즈 대구경 탄 (탄두가 짧은 빛 꼬리를 끌고 끝까지 날아가고 지나간 자리에 옅은 궤적이 남음)
     * Chip - 체크레이즈 탄이 관통한 적마다 내려앉는 칩 모양 고리
     * Gold - 잭팟 산탄 (금빛 번짐·심을 끌고 후광에 싸여 날아가는 금색 탄두), 맞은 적의 십자 반짝임
     * AllIn - 올인 관통탄 (총구 섬광·충격 링, 긴 꼬리를 끄는 굵은 탄두, 적을 뚫고 조금 더 날아가며 뒤로 튀는 파편)
     *
     * 유닛 스프라이트가 4방향뿐이라 총과 탄의 각도가 최대 45도 어긋남
     * 탄이 날아가는 움직임과 총구 Flash로 시선을 끌어 어긋남이 덜 보이게 함
     * 빛 텍스처는 그림 없이 코드로 만듦 (흰색으로 만들고 SpriteRenderer.color로 색을 입힘)
     */
    public sealed class ShotEffects
    {
        // 공격 방식별 Tracer 모양 (굵기는 월드 단위, 시간은 초)
        struct TracerStyle
        {
            public float Thickness;
            public float Seconds;
            public Color Color;

            public TracerStyle(float thickness, float seconds, Color color)
            {
                Thickness = thickness;
                Seconds = seconds;
                Color = color;
            }
        }

        static readonly TracerStyle RapidTracer = new TracerStyle(0.08f, 0.08f, new Color(1f, 0.92f, 0.6f, 1f));
        static readonly TracerStyle HeavyTracer = new TracerStyle(0.14f, 0.12f, new Color(1f, 0.65f, 0.3f, 1f));
        static readonly TracerStyle MultiTracer = new TracerStyle(0.06f, 0.08f, new Color(1f, 0.85f, 0.55f, 1f));
        static readonly TracerStyle ShellTracer = new TracerStyle(0.16f, 0.14f, new Color(1f, 0.5f, 0.22f, 1f));

        // Tracer 머리가 적에 닿기까지 걸리는 비율 (나머지 시간은 꼬리가 따라와 사라짐)
        const float TracerTravelRatio = 0.4f;

        // 범위 공격 포탄 머리가 착탄 지점에 닿기까지 걸리는 시간 (폭발을 이만큼 늦게 터뜨림)
        public static float ShellTravelSeconds => ShellTracer.Seconds * TracerTravelRatio;

        // 범위 폭발 충격파 링이 텍스처 반 폭에서 차지하는 반지름 비율
        const float BlastRingRadius = 0.86f;
        const int BlastPoolSize = 24;
        const int BlastSparkCount = 8;

        // 연쇄 번개 - 한 줄기를 꺾인 마디 BoltSegments개로 그리고 마디마다 넓은 번짐과 가는 심을 겹침
        const int BoltPoolSize = 16;
        const int BoltSegments = 6;
        const float BoltSeconds = 0.18f;

        // 다음 적으로 튀는 번개가 앞 번개보다 늦게 뜨는 시간
        public const float BoltChainDelay = 0.035f;

        // 꺾인 모양을 다시 뽑는 간격 (번개가 지직거리게 함)
        const float BoltFlickerSeconds = 0.035f;
        static readonly Color BoltGlowColor = new Color(0.45f, 0.75f, 1f, 0.6f);
        static readonly Color BoltCoreColor = new Color(0.92f, 0.97f, 1f, 1f);

        // 첫 적에 뜨는 회전 고리 크기(월드 단위)와 시간
        const int WheelPoolSize = 8;
        const float WheelSeconds = 0.24f;
        const float WheelSize = 0.85f;

        // 소버린 탄 - 번짐·심 굵기, 탄두 크기, 시간 (탄두가 적에 닿기까지 RoyalTravelRatio)
        const int RoyalPoolSize = 32;
        const float RoyalSeconds = 0.06f;
        const float RoyalTravelRatio = 0.35f;
        const float RoyalGlowThickness = 0.26f;
        const float RoyalCoreThickness = 0.075f;
        const float RoyalHeadSize = 0.36f;
        static readonly Color RoyalGlowColor = new Color(1f, 0.22f, 0.3f, 0.6f);
        static readonly Color RoyalCoreColor = new Color(1f, 0.9f, 0.6f, 1f);

        // 소버린 총구 화염 - 뻗는 길이·굵기, 둥근 번짐 크기, 시간
        const int RoyalMuzzlePoolSize = 8;
        const float RoyalMuzzleSeconds = 0.05f;
        const float RoyalFlameLength = 0.55f;
        const float RoyalFlameThickness = 0.22f;
        const float RoyalMuzzleGlowSize = 0.45f;

        // 체크레이즈 탄 - 날아가는 속도(초당 월드 단위), 꼬리 길이·심·번짐 굵기, 탄두 길이·굵기, 탄두 둘레 빛 크기
        public const string CheckRaiseId = "check_raise";
        const int RaisePoolSize = 8;
        const float RaiseSpeed = 70f;
        const float RaiseTailLength = 1.5f;
        const float RaiseCoreThickness = 0.1f;
        const float RaiseGlowThickness = 0.28f;
        const float RaiseBulletLength = 0.34f;
        const float RaiseBulletThickness = 0.13f;
        const float RaiseHaloSize = 0.38f;
        static readonly Color RaiseCoreColor = new Color(1f, 0.93f, 0.72f, 1f);
        static readonly Color RaiseGlowColor = new Color(1f, 0.42f, 0.16f, 0.6f);
        static readonly Color RaiseBulletColor = new Color(1f, 0.82f, 0.5f, 1f);
        static readonly Color RaiseHaloColor = new Color(1f, 0.75f, 0.4f, 0.8f);

        // 탄이 지나간 자리에 남는 옅은 궤적 - 탄이 끝에 닿은 뒤 사라지기까지의 시간, 굵기
        const float RaiseTrailSeconds = 0.14f;
        const float RaiseTrailThickness = 0.07f;
        static readonly Color RaiseTrailColor = new Color(1f, 0.8f, 0.6f, 0.22f);

        // 체크레이즈 칩 - 크기, 시간, 원근으로 납작하게 누르는 세로 비율
        const int ChipPoolSize = 16;
        const float ChipSeconds = 0.26f;
        const float ChipSize = 0.5f;
        const float ChipSquash = 0.7f;

        // 잭팟 금빛 산탄 - 시간, 탄두가 적에 닿기까지의 비율, 탄두 길이·굵기, 꼬리 길이·심·번짐 굵기, 발마다 흩어 늦추는 최대 시간
        public const string JackpotId = "jackpot";
        const int GoldShotPoolSize = 64;
        const float GoldShotSeconds = 0.14f;
        const float GoldTravelRatio = 0.5f;
        const float BulletLength = 0.2f;
        const float BulletThickness = 0.075f;
        const float GoldTrailLength = 0.7f;
        const float GoldCoreThickness = 0.05f;
        const float GoldGlowThickness = 0.17f;
        const float GoldStagger = 0.025f;
        static readonly Color BulletColor = new Color(1f, 0.8f, 0.36f, 1f);
        static readonly Color GoldGlowColor = new Color(1f, 0.62f, 0.15f, 0.55f);
        static readonly Color GoldCoreColor = new Color(1f, 0.95f, 0.7f, 1f);

        // 탄두 둘레의 금빛 후광 크기·색
        const float GoldHaloSize = 0.3f;
        static readonly Color GoldHaloColor = new Color(1f, 0.78f, 0.3f, 0.75f);

        // 맞은 적의 타격을 탄두가 닿을 때까지 늦추는 시간
        public const float GoldHitDelay = GoldShotSeconds * GoldTravelRatio;

        // 올인 관통탄 - 속도(초당 월드 단위), 적 너머로 더 날아가는 거리, 꼬리 길이·번짐·심 굵기, 탄두 길이·굵기, 탄두 빛 크기
        public const string AllInId = "all_in";
        const int AllInPoolSize = 4;
        const float AllInSpeed = 60f;
        const float AllInOvershoot = 0.5f;
        const float AllInTailLength = 2.2f;
        const float AllInGlowThickness = 0.42f;
        const float AllInCoreThickness = 0.14f;
        const float AllInBulletLength = 0.46f;
        const float AllInBulletThickness = 0.18f;
        const float AllInHaloSize = 0.55f;
        static readonly Color AllInGlowColor = new Color(1f, 0.25f, 0.15f, 0.65f);
        static readonly Color AllInCoreColor = new Color(1f, 0.9f, 0.65f, 1f);
        static readonly Color AllInBulletColor = new Color(1f, 0.75f, 0.4f, 1f);
        static readonly Color AllInHaloColor = new Color(1f, 0.45f, 0.25f, 0.85f);

        // 탄이 사라진 뒤 지나간 자리에 남는 궤적 - 옅어지는 시간, 굵기
        const float AllInTrailSeconds = 0.35f;
        const float AllInTrailThickness = 0.12f;
        static readonly Color AllInTrailColor = new Color(1f, 0.55f, 0.35f, 0.32f);

        // 총구 섬광·충격 링 - 시간, 크기
        const float AllInMuzzleSeconds = 0.18f;
        const float AllInFlashSize = 1.1f;
        const float AllInRingSize = 1.2f;

        // 적 뒤로 튀는 파편 - 개수, 퍼지는 각도(한쪽), 시간, 날아가는 거리
        const int AllInExitSparks = 7;
        const float AllInExitSpread = 35f;
        const float AllInExitSeconds = 0.3f;
        const float AllInExitDistance = 0.9f;

        // 십자 반짝임 크기·시간
        const int GlintPoolSize = 16;
        const float GlintSeconds = 0.2f;
        const float GlintSize = 0.55f;

        // Beam - 뻗어 나가는 시간과 전체 시간
        const float BeamExtendSeconds = 0.05f;
        const float BeamSeconds = 0.22f;

        // Beam 심(유닛의 궤적 스프라이트)·Glow·꼬리 굵기
        const float BeamCoreThickness = 0.84f;
        const float BeamGlowThickness = 0.62f;
        const float BeamTailThickness = 0.2f;
        static readonly Color BeamGlowColor = new Color(1f, 0.55f, 0.25f, 0.7f);
        static readonly Color BeamTailColor = new Color(1f, 0.55f, 0.3f, 0.85f);

        // Beam이 겨눈 적 너머로 더 뻗는 최소 길이
        const float MinBeamOvershoot = 0.3f;

        // 총구 Flash 크기와 시간
        const float FlashSeconds = 0.15f;
        const float FlashStartSize = 0.5f;
        const float FlashEndSize = 0.95f;
        static readonly Color FlashColor = new Color(1f, 0.9f, 0.7f, 1f);

        const int TracerPoolSize = 48;
        const int BeamPoolSize = 8;

        // 몸 앞에 그릴 때의 순서 (등 뒤로 쏘면 몸에 가려지도록 BackOrderOffset만큼 내림)
        const int FrontOrder = 8;
        const int BackOrderOffset = 6;

        // 등 뒤로 쏠 때 넘으면 안 되는 순서 (유닛 아트가 3이므로 총구 섬광도 그 아래에 둠)
        const int BackOrderMax = 2;

        readonly Sprite glowSprite;
        readonly Sprite streakSprite;
        readonly Sprite dotSprite;
        readonly Sprite impactSprite;
        readonly Sprite ringSprite;
        readonly Sprite segmentSprite;
        readonly Sprite wheelSprite;
        readonly Sprite chipSprite;
        readonly Sprite bulletSprite;

        readonly Tracer[] tracers = new Tracer[TracerPoolSize];
        int tracerCursor;

        readonly Beam[] beams = new Beam[BeamPoolSize];
        int beamCursor;
        readonly Impact[] impacts = new Impact[32];
        int impactCursor;
        static readonly TracerStyle SniperTracer = new TracerStyle(0.10f, 0.09f, new Color(1f, 0.93f, 0.76f, 1f));
        readonly Blast[] blasts = new Blast[BlastPoolSize];
        int blastCursor;
        readonly Bolt[] bolts = new Bolt[BoltPoolSize];
        int boltCursor;
        readonly Wheel[] wheels = new Wheel[WheelPoolSize];
        int wheelCursor;
        readonly RoyalShot[] royalShots = new RoyalShot[RoyalPoolSize];
        int royalShotCursor;
        readonly RoyalMuzzle[] royalMuzzles = new RoyalMuzzle[RoyalMuzzlePoolSize];
        int royalMuzzleCursor;
        readonly Raise[] raises = new Raise[RaisePoolSize];
        int raiseCursor;
        readonly Chip[] chips = new Chip[ChipPoolSize];
        int chipCursor;
        readonly GoldShot[] goldShots = new GoldShot[GoldShotPoolSize];
        int goldShotCursor;
        readonly Glint[] glints = new Glint[GlintPoolSize];
        int glintCursor;
        readonly AllInShot[] allInShots = new AllInShot[AllInPoolSize];
        int allInShotCursor;

        // 올인 관통탄 1발 (궤적·번짐·심·탄두·탄두 빛, 총구 섬광·충격 링, 관통 빛·파편)
        sealed class AllInShot
        {
            public SpriteRenderer Trail;
            public SpriteRenderer Glow;
            public SpriteRenderer Core;
            public SpriteRenderer Bullet;
            public SpriteRenderer Halo;
            public SpriteRenderer Flash;
            public SpriteRenderer Ring;
            public SpriteRenderer ExitGlow;
            public SpriteRenderer[] Sparks;
            public Vector2 From;
            public Vector2 Target;
            public Vector2 End;
            public float BornAt = float.NegativeInfinity;
        }

        // 잭팟 금빛 산탄 1발 (번짐·심·탄두·후광 네 장)
        sealed class GoldShot
        {
            public SpriteRenderer Glow;
            public SpriteRenderer Core;
            public SpriteRenderer Bullet;
            public SpriteRenderer Halo;
            public Vector2 From;
            public Vector2 To;
            public float Scale;
            public float BornAt = float.NegativeInfinity;
        }

        // 맞은 적에 뜨는 십자 반짝임 1개 (가로·세로 두 장)
        sealed class Glint
        {
            public SpriteRenderer Emblem;
            public SpriteRenderer Shard;
            public bool Joker;
            public SpriteRenderer Horizontal;
            public SpriteRenderer Vertical;
            public Vector2 Position;
            public float BornAt = float.NegativeInfinity;
        }

        // 체크레이즈 탄 1개 (궤적·번짐·심·탄두·탄두 빛 다섯 장)
        sealed class Raise
        {
            public SpriteRenderer Trail;
            public SpriteRenderer Glow;
            public SpriteRenderer Core;
            public SpriteRenderer Bullet;
            public SpriteRenderer Halo;
            public Vector2 From;
            public Vector2 End;
            public float BornAt = float.NegativeInfinity;
        }

        // 관통한 적에 내려앉는 칩 1개
        sealed class Chip
        {
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public float BornAt = float.NegativeInfinity;
        }

        // 소버린 탄 1개 (번짐·심·탄두 세 장)
        sealed class RoyalShot
        {
            public SpriteRenderer Glow;
            public SpriteRenderer Core;
            public SpriteRenderer Head;
            public Vector2 From;
            public Vector2 To;
            public float BornAt = float.NegativeInfinity;
        }

        // 소버린 총구 화염 1개 (총구 둘레의 둥근 번짐과 쏘는 방향으로 뻗는 불꽃)
        sealed class RoyalMuzzle
        {
            public SpriteRenderer Glow;
            public SpriteRenderer Flame;
            public Vector2 Position;
            public Vector2 Direction;
            public float BornAt = float.NegativeInfinity;
        }

        // 번개 한 줄기 (마디마다 번짐 하나와 심 하나)
        sealed class Bolt
        {
            public SpriteRenderer[] Glows;
            public SpriteRenderer[] Cores;
            public Vector2 From;
            public Vector2 To;
            public int Seed;
            public float BornAt = float.NegativeInfinity;
        }

        // 첫 적에 뜨는 회전 고리 1개
        sealed class Wheel
        {
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public float Angle;
            public float BornAt = float.NegativeInfinity;
        }

        // 범위 폭발 한 번의 빛 레이어 (중심 섬광·충격파 링·흩어지는 파편)
        sealed class Blast
        {
            public bool Showdown;
            public bool NoRing;
            public SpriteRenderer Echo;
            public SpriteRenderer Cross;
            public SpriteRenderer CrossVertical;
            public SpriteRenderer Core;
            public SpriteRenderer Ring;
            public SpriteRenderer[] Sparks;
            public Vector2 Position;
            public float Radius;
            public float Seconds;
            public float Angle;
            public float BornAt = float.NegativeInfinity;
        }

        sealed class Impact
        {
            public SpriteRenderer Core;
            public SpriteRenderer[] Sparks;
            public Vector2 Position;
            public float BornAt = float.NegativeInfinity;
            public float Size;
            public float Seconds;
        }

        // 총구에서 적까지 날아가는 Tracer 1개
        sealed class Tracer
        {
            public SpriteRenderer Renderer;
            public Vector2 From;
            public Vector2 To;
            public TracerStyle Style;
            public float BornAt;
        }

        // Beam 1개 (심·Glow·꼬리·총구 Flash 네 장으로 그림)
        sealed class Beam
        {
            public bool RailGunner;
            public SpriteRenderer Core;
            public SpriteRenderer Glow;
            public SpriteRenderer Tail;
            public SpriteRenderer Flash;
            public Vector2 From;
            public Vector2 Target;
            public Vector2 End;
            public float BornAt;
        }

        // additive가 있으면 모든 연출을 빛 겹침으로 그림 (없으면 기본 반투명)
        public ShotEffects(Transform parent, Material additive)
        {
            glowSprite = MakeSprite(64, 32, (x, y) => Across(y) * Ends(x));
            streakSprite = MakeSprite(64, 32, (x, y) => Across(y) * x * x * Ends(x));
            dotSprite = MakeSprite(32, 32, (x, y) =>
            {
                float r = Mathf.Clamp01(new Vector2(x - 0.5f, y - 0.5f).magnitude * 2f);
                return (1f - r) * (1f - r);
            });

            impactSprite = MakeSprite(128, 128, (x, y) =>
            {
                float dx = (x - 0.5f) * 2f, dy = (y - 0.5f) * 2f;
                float angle = Mathf.Atan2(dy, dx);
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                float edge = 0.12f + 0.7f * Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 3f + 0.35f)), 18f)
                    + 0.13f * Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 5f)), 8f);
                return Mathf.Clamp01((edge - radius) * 35f);
            });

            ringSprite = MakeSprite(128, 128, (x, y) =>
            {
                float radius = new Vector2(x - 0.5f, y - 0.5f).magnitude * 2f;
                float d = (radius - BlastRingRadius) / 0.07f;
                return Mathf.Exp(-d * d);
            });

            // 번개 마디는 길이 방향으로 끝을 흐리지 않아야 이어 붙였을 때 마디 사이가 끊겨 보이지 않음
            segmentSprite = MakeSprite(8, 32, (x, y) => Across(y));

            // 가는 고리에 72도 간격의 바깥 눈금 다섯 개
            wheelSprite = MakeSprite(128, 128, (x, y) =>
            {
                float dx = (x - 0.5f) * 2f, dy = (y - 0.5f) * 2f;
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                float d = (radius - 0.62f) / 0.05f;
                float ring = Mathf.Exp(-d * d);
                float angle = Mathf.Repeat(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, 72f) - 36f;
                float tick = radius > 0.62f && radius < 0.95f ? Mathf.Exp(-(angle * angle) / 18f) : 0f;
                return Mathf.Max(ring, tick);
            });

            // 탄두 - +x가 앞인 끝이 둥글게 뾰족한 탄, 위쪽 하이라이트와 아래쪽 그늘, 앞쪽이 조금 밝음 (일반 합성으로 그림)
            bulletSprite = MakeSprite(64, 24, (x, y) =>
            {
                float half = x < 0.6f ? 0.85f : 0.85f * Mathf.Sqrt(Mathf.Max(0f, 1f - ((x - 0.6f) / 0.4f) * ((x - 0.6f) / 0.4f)));
                float across = Mathf.Abs(y - 0.5f) * 2f;
                return Mathf.Clamp01((half - across) * 12f) * Mathf.Clamp01(x * 25f);
            }, (x, y) =>
            {
                float highlight = Mathf.Exp(-((y - 0.66f) / 0.09f) * ((y - 0.66f) / 0.09f));
                float body = Mathf.Lerp(0.55f, 0.85f, y);
                return Mathf.Clamp01(Mathf.Max(body + 0.15f * x, highlight));
            });

            // 위에서 본 칩 - 45도마다 밝기가 바뀌는 바깥 띠와 안쪽 가는 고리
            chipSprite = MakeSprite(128, 128, (x, y) =>
            {
                float dx = (x - 0.5f) * 2f, dy = (y - 0.5f) * 2f;
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                float outer = Mathf.Clamp01((0.95f - radius) * 30f);
                float angle = Mathf.Repeat(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg + 22.5f, 45f);
                float band = Mathf.Clamp01((radius - 0.66f) * 30f) * (angle < 22.5f ? 1f : 0.35f);
                float d = (radius - 0.48f) / 0.05f;
                return outer * Mathf.Max(band, Mathf.Exp(-d * d));
            });

            for (int i = 0; i < tracers.Length; i++)
            {
                tracers[i] = new Tracer { Renderer = MakeRenderer("Tracer", parent, streakSprite, additive) };
            }

            for (int i = 0; i < beams.Length; i++)
            {
                beams[i] = new Beam
                {
                    Core = MakeRenderer("BeamCore", parent, null, additive),
                    Glow = MakeRenderer("BeamGlow", parent, glowSprite, additive),
                    Tail = MakeRenderer("BeamTail", parent, streakSprite, additive),
                    Flash = MakeRenderer("BeamFlash", parent, dotSprite, additive),
                    BornAt = float.NegativeInfinity,
                };

                // 꼬리는 적 쪽이 밝고 끝으로 갈수록 투명해야 하므로 Streak을 뒤집어 씀
                beams[i].Tail.flipX = true;
            }
            for (int i = 0; i < impacts.Length; i++)
            {
                var impact = new Impact { Core = MakeRenderer("SniperImpactCore", parent, impactSprite, additive), Sparks = new SpriteRenderer[6] };
                for (int j = 0; j < impact.Sparks.Length; j++) impact.Sparks[j] = MakeRenderer("SniperImpactSpark", parent, streakSprite, additive);
                impacts[i] = impact;
            }
            for (int i = 0; i < blasts.Length; i++)
            {
                var blast = new Blast
                {
                    Core = MakeRenderer("BlastCore", parent, dotSprite, additive),
                    Ring = MakeRenderer("BlastRing", parent, ringSprite, additive),
                    Echo = MakeRenderer("BlastEcho", parent, ringSprite, additive),
                    Cross = MakeRenderer("BlastCross", parent, glowSprite, additive),
                    CrossVertical = MakeRenderer("BlastCrossVertical", parent, glowSprite, additive),
                    Sparks = new SpriteRenderer[BlastSparkCount],
                };
                blast.Core.sortingOrder = FrontOrder + 2;
                blast.Ring.sortingOrder = FrontOrder + 1;
                blast.Echo.sortingOrder = FrontOrder + 1;
                blast.Cross.sortingOrder = blast.CrossVertical.sortingOrder = FrontOrder + 2;
                for (int j = 0; j < blast.Sparks.Length; j++)
                {
                    blast.Sparks[j] = MakeRenderer("BlastSpark", parent, streakSprite, additive);
                    blast.Sparks[j].sortingOrder = FrontOrder + 1;
                }
                blasts[i] = blast;
            }
            for (int i = 0; i < bolts.Length; i++)
            {
                var bolt = new Bolt { Glows = new SpriteRenderer[BoltSegments], Cores = new SpriteRenderer[BoltSegments] };
                for (int j = 0; j < BoltSegments; j++)
                {
                    bolt.Glows[j] = MakeRenderer("BoltGlow", parent, segmentSprite, additive);
                    bolt.Cores[j] = MakeRenderer("BoltCore", parent, segmentSprite, additive);
                }
                bolts[i] = bolt;
            }
            for (int i = 0; i < wheels.Length; i++)
            {
                wheels[i] = new Wheel { Renderer = MakeRenderer("TempestWheel", parent, wheelSprite, additive) };
                wheels[i].Renderer.sortingOrder = FrontOrder + 1;
            }
            for (int i = 0; i < royalShots.Length; i++)
            {
                royalShots[i] = new RoyalShot
                {
                    Glow = MakeRenderer("RoyalGlow", parent, glowSprite, additive),
                    Core = MakeRenderer("RoyalCore", parent, streakSprite, additive),
                    Head = MakeRenderer("RoyalHead", parent, dotSprite, additive),
                };
            }
            for (int i = 0; i < royalMuzzles.Length; i++)
            {
                royalMuzzles[i] = new RoyalMuzzle
                {
                    Glow = MakeRenderer("RoyalMuzzleGlow", parent, dotSprite, additive),
                    Flame = MakeRenderer("RoyalMuzzleFlame", parent, streakSprite, additive),
                };
            }
            for (int i = 0; i < raises.Length; i++)
            {
                raises[i] = new Raise
                {
                    Trail = MakeRenderer("RaiseTrail", parent, streakSprite, additive),
                    Glow = MakeRenderer("RaiseGlow", parent, streakSprite, additive),
                    Core = MakeRenderer("RaiseCore", parent, streakSprite, additive),
                    Bullet = MakeRenderer("RaiseBullet", parent, bulletSprite, null),
                    Halo = MakeRenderer("RaiseHalo", parent, dotSprite, additive),
                };
            }
            for (int i = 0; i < chips.Length; i++)
            {
                chips[i] = new Chip { Renderer = MakeRenderer("RaiseChip", parent, chipSprite, additive) };
                chips[i].Renderer.sortingOrder = FrontOrder + 1;
            }
            for (int i = 0; i < goldShots.Length; i++)
            {
                goldShots[i] = new GoldShot
                {
                    Glow = MakeRenderer("GoldGlow", parent, streakSprite, additive),
                    Core = MakeRenderer("GoldCore", parent, streakSprite, additive),
                    Bullet = MakeRenderer("GoldBullet", parent, bulletSprite, null),
                    Halo = MakeRenderer("GoldHalo", parent, dotSprite, additive),
                };
            }
            for (int i = 0; i < allInShots.Length; i++)
            {
                var shot = new AllInShot
                {
                    Trail = MakeRenderer("AllInTrail", parent, streakSprite, additive),
                    Glow = MakeRenderer("AllInGlow", parent, streakSprite, additive),
                    Core = MakeRenderer("AllInCore", parent, streakSprite, additive),
                    Bullet = MakeRenderer("AllInBullet", parent, bulletSprite, null),
                    Halo = MakeRenderer("AllInHalo", parent, dotSprite, additive),
                    Flash = MakeRenderer("AllInFlash", parent, dotSprite, additive),
                    Ring = MakeRenderer("AllInRing", parent, ringSprite, additive),
                    ExitGlow = MakeRenderer("AllInExitGlow", parent, dotSprite, additive),
                    Sparks = new SpriteRenderer[AllInExitSparks],
                };
                shot.ExitGlow.sortingOrder = FrontOrder + 2;
                for (int j = 0; j < shot.Sparks.Length; j++)
                {
                    shot.Sparks[j] = MakeRenderer("AllInExitSpark", parent, streakSprite, additive);
                    shot.Sparks[j].sortingOrder = FrontOrder + 2;
                }
                allInShots[i] = shot;
            }
            for (int i = 0; i < glints.Length; i++)
            {
                glints[i] = new Glint
                {
                    Emblem = MakeRenderer("SalvoMark", parent, null, null),
                    Shard = MakeRenderer("SalvoShard", parent, null, null),
                    Horizontal = MakeRenderer("GoldGlint", parent, glowSprite, additive),
                    Vertical = MakeRenderer("GoldGlint", parent, glowSprite, additive),
                };
                glints[i].Horizontal.sortingOrder = glints[i].Vertical.sortingOrder = FrontOrder + 2;
            }
        }

        // 소버린 탄 1발을 총구에서 적까지 그림
        public void SpawnRoyalShot(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target)
        {
            var shot = royalShots[royalShotCursor];
            royalShotCursor = (royalShotCursor + 1) % royalShots.Length;
            shot.From = origin + MuzzleOffsetOf(source, direction);
            shot.To = target;
            shot.BornAt = Time.time;
            shot.Glow.sortingOrder = OrderFor(direction, -1);
            shot.Core.sortingOrder = OrderFor(direction, 0);
            shot.Head.sortingOrder = OrderFor(direction, 1);
            TickRoyalShot(shot);
        }

        // 소버린 한 발의 총구 화염을 첫 적 쪽으로 뻗게 그림 (적 여럿을 쏴도 한 발에 한 번)
        public void SpawnRoyalMuzzle(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target)
        {
            var muzzle = royalMuzzles[royalMuzzleCursor];
            royalMuzzleCursor = (royalMuzzleCursor + 1) % royalMuzzles.Length;
            muzzle.Position = origin + MuzzleOffsetOf(source, direction);
            Vector2 aim = target - muzzle.Position;
            muzzle.Direction = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.down;
            muzzle.BornAt = Time.time;
            muzzle.Glow.sortingOrder = OrderFor(direction, 1);
            muzzle.Flame.sortingOrder = OrderFor(direction, 2);
            TickRoyalMuzzle(muzzle);
        }

        // 체크레이즈 탄 1발을 총구에서 관통 끝까지 날림
        void SpawnRaise(AimDirection direction, Vector2 from, Vector2 end)
        {
            var raise = raises[raiseCursor];
            raiseCursor = (raiseCursor + 1) % raises.Length;
            raise.From = from;
            raise.End = end;
            raise.BornAt = Time.time;
            raise.Trail.sortingOrder = raise.Glow.sortingOrder = OrderFor(direction, -1);
            raise.Core.sortingOrder = OrderFor(direction, 0);
            raise.Bullet.sortingOrder = OrderFor(direction, 1);
            raise.Halo.sortingOrder = OrderFor(direction, 2);
            TickRaise(raise);
        }

        // 체크레이즈 탄이 총구에서 position까지 날아가는 시간 (관통한 적의 타격·칩을 이만큼 늦춤)
        public static float RaiseHitDelay(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 position)
        {
            return Vector2.Distance(PierceGeometry.Muzzle(source, origin, direction), position) / RaiseSpeed;
        }

        // 관통한 적 자리에 칩을 delay초 뒤 내려앉힘
        public void SpawnChip(Vector2 position, float delay)
        {
            var chip = chips[chipCursor];
            chipCursor = (chipCursor + 1) % chips.Length;
            chip.Position = position;
            chip.BornAt = Time.time + delay;
            TickChip(chip);
        }

        // 탄두와 꼬리가 끝까지 날아가 사라지고, 지나간 자리의 궤적은 그 뒤로 옅어짐
        static void TickRaise(Raise raise)
        {
            float age = Time.time - raise.BornAt;
            Vector2 delta = raise.End - raise.From;
            float distance = delta.magnitude;
            float travel = distance / RaiseSpeed;
            bool visible = age >= 0f && distance > 0.0001f && age < travel + RaiseTrailSeconds;
            bool flying = visible && age < travel;
            raise.Trail.enabled = visible;
            raise.Glow.enabled = raise.Core.enabled = raise.Bullet.enabled = raise.Halo.enabled = flying;
            if (visible == false)
            {
                return;
            }

            Vector2 direction = delta / distance;
            float reach = Mathf.Min(distance, age * RaiseSpeed);
            Vector2 tip = raise.From + direction * reach;
            float fade = Mathf.Max(0f, (age - travel) / RaiseTrailSeconds);

            Stretch(raise.Trail, raise.From, tip, RaiseTrailThickness * (1f - 0.5f * fade));
            Color trail = RaiseTrailColor;
            trail.a *= 1f - fade;
            raise.Trail.color = DisplayPreferences.EffectColor(trail);

            if (flying == false)
            {
                return;
            }

            Vector2 tail = raise.From + direction * Mathf.Max(0f, reach - RaiseTailLength);
            Stretch(raise.Glow, tail, tip, RaiseGlowThickness);
            raise.Glow.color = DisplayPreferences.EffectColor(RaiseGlowColor);
            Stretch(raise.Core, tail, tip, RaiseCoreThickness);
            raise.Core.color = DisplayPreferences.EffectColor(RaiseCoreColor);

            // 총구를 막 벗어날 때는 탄두가 총 안쪽으로 튀어나오지 않게 짧게 그림
            Stretch(raise.Bullet, tip - direction * Mathf.Min(RaiseBulletLength, reach), tip, RaiseBulletThickness);
            raise.Bullet.color = DisplayPreferences.EffectColor(RaiseBulletColor);
            raise.Halo.transform.localPosition = tip - direction * RaiseBulletLength * 0.3f;
            raise.Halo.transform.localScale = new Vector3(RaiseHaloSize, RaiseHaloSize, 1f);
            raise.Halo.color = DisplayPreferences.EffectColor(RaiseHaloColor);
        }

        // 올인 관통탄 1발을 총구에서 적을 지나 AllInOvershoot만큼 더 날림 (피해는 겨눈 적 하나만)
        public void SpawnAllInShot(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target)
        {
            var shot = allInShots[allInShotCursor];
            allInShotCursor = (allInShotCursor + 1) % allInShots.Length;
            shot.From = origin + MuzzleOffsetOf(source, direction);
            shot.Target = target;
            Vector2 delta = target - shot.From;
            shot.End = target + (delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.down) * AllInOvershoot;
            shot.BornAt = Time.time;
            shot.Trail.sortingOrder = shot.Glow.sortingOrder = OrderFor(direction, -1);
            shot.Core.sortingOrder = OrderFor(direction, 0);
            shot.Bullet.sortingOrder = OrderFor(direction, 1);
            shot.Halo.sortingOrder = shot.Flash.sortingOrder = shot.Ring.sortingOrder = OrderFor(direction, 2);
            TickAllInShot(shot);
        }

        // 올인 탄이 총구에서 position까지 날아가는 시간 (맞은 적의 타격을 이만큼 늦춤)
        public static float AllInHitDelay(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 position)
        {
            return Vector2.Distance(origin + MuzzleOffsetOf(source, direction), position) / AllInSpeed;
        }

        // 총구 섬광과 충격 링이 먼저 터지고, 탄두가 꼬리를 끌고 적을 지나 끝까지 날아가 사라짐
        // 적에 닿는 순간 진행 방향으로 관통 빛과 파편이 튀고, 지나간 자리의 궤적은 그 뒤로 옅어짐
        static void TickAllInShot(AllInShot shot)
        {
            float age = Time.time - shot.BornAt;
            Vector2 delta = shot.End - shot.From;
            float distance = delta.magnitude;
            float travel = distance / AllInSpeed;
            float hit = Vector2.Distance(shot.From, shot.Target) / AllInSpeed;
            bool alive = age >= 0f && distance > 0.0001f;
            bool visible = alive && age < travel + AllInTrailSeconds;
            bool flying = visible && age < travel;
            Vector2 direction = distance > 0.0001f ? delta / distance : Vector2.down;

            shot.Trail.enabled = visible;
            shot.Glow.enabled = shot.Core.enabled = shot.Bullet.enabled = shot.Halo.enabled = flying;

            // 총구 섬광·충격 링
            float muzzle = alive ? age / AllInMuzzleSeconds : 1f;
            shot.Flash.enabled = shot.Ring.enabled = muzzle < 1f;
            if (muzzle < 1f)
            {
                float flash = AllInFlashSize * Mathf.Lerp(0.6f, 1f, Mathf.Min(1f, muzzle / 0.3f));
                shot.Flash.transform.localPosition = shot.From;
                shot.Flash.transform.localScale = new Vector3(flash, flash, 1f);
                shot.Flash.color = DisplayPreferences.EffectColor(new Color(1f, 0.85f, 0.6f, 1f - muzzle * muzzle));
                float ring = AllInRingSize * Mathf.Lerp(0.3f, 1f, 1f - (1f - muzzle) * (1f - muzzle));
                shot.Ring.transform.localPosition = shot.From;
                shot.Ring.transform.localScale = new Vector3(ring, ring, 1f);
                shot.Ring.color = DisplayPreferences.EffectColor(new Color(1f, 0.6f, 0.35f, 0.8f * (1f - muzzle)));
            }

            // 관통 빛·파편 (적에 닿은 순간부터)
            float exit = alive ? (age - hit) / AllInExitSeconds : -1f;
            bool exiting = exit >= 0f && exit < 1f;
            shot.ExitGlow.enabled = exiting;
            if (exiting)
            {
                float glow = 0.7f * Mathf.Lerp(0.6f, 1.2f, exit);
                shot.ExitGlow.transform.localPosition = shot.Target + direction * 0.2f;
                shot.ExitGlow.transform.localScale = new Vector3(glow, glow, 1f);
                shot.ExitGlow.color = DisplayPreferences.EffectColor(new Color(1f, 0.7f, 0.4f, 0.9f * (1f - exit)));
            }
            for (int i = 0; i < shot.Sparks.Length; i++)
            {
                SpriteRenderer spark = shot.Sparks[i];
                spark.enabled = exiting;
                if (exiting == false)
                {
                    continue;
                }
                // 진행 방향을 가운데로 부채꼴로 퍼짐 (가운데 파편이 가장 멀리 감)
                float side = shot.Sparks.Length > 1 ? (float)i / (shot.Sparks.Length - 1) * 2f - 1f : 0f;
                float angle = side * AllInExitSpread * Mathf.Deg2Rad;
                Vector2 way = new Vector2(direction.x * Mathf.Cos(angle) - direction.y * Mathf.Sin(angle),
                    direction.x * Mathf.Sin(angle) + direction.y * Mathf.Cos(angle));
                float reach = AllInExitDistance * (1f - 0.4f * Mathf.Abs(side)) * (1f - (1f - exit) * (1f - exit));
                Vector2 head = shot.Target + way * (0.1f + reach);
                float length = 0.35f * (1f - 0.6f * exit);
                Stretch(spark, head - way * length, head, 0.07f * (1f - exit));
                spark.color = DisplayPreferences.EffectColor(new Color(1f, 0.6f + 0.3f * (1f - exit), 0.3f, (1f - exit) * (1f - exit)));
            }

            if (visible == false)
            {
                return;
            }

            float reachAll = Mathf.Min(distance, age * AllInSpeed);
            Vector2 tip = shot.From + direction * reachAll;
            float fade = Mathf.Max(0f, (age - travel) / AllInTrailSeconds);
            Stretch(shot.Trail, shot.From, tip, AllInTrailThickness * (1f - 0.5f * fade));
            Color trail = AllInTrailColor;
            trail.a *= 1f - fade;
            shot.Trail.color = DisplayPreferences.EffectColor(trail);

            if (flying == false)
            {
                return;
            }

            // 적을 지난 뒤에는 끝까지 가며 옅어짐
            float past = age > hit ? Mathf.Clamp01((age - hit) / Mathf.Max(0.0001f, travel - hit)) : 0f;
            float alpha = 1f - past * past;
            Vector2 tail = shot.From + direction * Mathf.Max(0f, reachAll - AllInTailLength);
            Stretch(shot.Glow, tail, tip, AllInGlowThickness);
            Color glowColor = AllInGlowColor;
            glowColor.a *= alpha;
            shot.Glow.color = DisplayPreferences.EffectColor(glowColor);
            Stretch(shot.Core, tail, tip, AllInCoreThickness);
            Color core = AllInCoreColor;
            core.a *= alpha;
            shot.Core.color = DisplayPreferences.EffectColor(core);

            Stretch(shot.Bullet, tip - direction * Mathf.Min(AllInBulletLength, reachAll), tip, AllInBulletThickness);
            Color bullet = AllInBulletColor;
            bullet.a *= alpha;
            shot.Bullet.color = DisplayPreferences.EffectColor(bullet);
            shot.Halo.transform.localPosition = tip - direction * AllInBulletLength * 0.3f;
            shot.Halo.transform.localScale = new Vector3(AllInHaloSize, AllInHaloSize, 1f);
            Color halo = AllInHaloColor;
            halo.a *= alpha;
            shot.Halo.color = DisplayPreferences.EffectColor(halo);
        }

        // 잭팟 산탄 1발을 금빛 탄으로 그림 (발마다 조금씩 늦게·크기를 달리해 부채꼴이 딱딱해 보이지 않게 함)
        public void SpawnGoldShot(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target)
        {
            var shot = goldShots[goldShotCursor];
            goldShotCursor = (goldShotCursor + 1) % goldShots.Length;
            shot.From = origin + MuzzleOffsetOf(source, direction);
            shot.To = target;
            bool salvo = source.Pattern == AttackPattern.RoyalSalvo;
            shot.Scale = salvo ? 1.45f : Random.Range(0.85f, 1.15f);
            shot.BornAt = Time.time + (salvo ? 0f : Random.Range(0f, GoldStagger));
            shot.Glow.sortingOrder = OrderFor(direction, -1);
            shot.Core.sortingOrder = OrderFor(direction, 0);
            shot.Bullet.sortingOrder = OrderFor(direction, 1);
            shot.Halo.sortingOrder = OrderFor(direction, 2);
            TickGoldShot(shot);
        }

        // 맞은 적에 delay초 뒤 십자 반짝임을 띄움
        public void SpawnGlint(Vector2 position, float delay, Sprite emblem = null, bool joker = false)
        {
            var glint = glints[glintCursor];
            glintCursor = (glintCursor + 1) % glints.Length;
            glint.Position = position;
            glint.Shard.sprite = glint.Emblem.sprite = emblem;
            glint.Shard.sortingOrder = FrontOrder + 2;
            glint.Emblem.sortingOrder = FrontOrder + 3;
            glint.Joker = joker;
            glint.BornAt = Time.time + delay;
            TickGlint(glint);
        }

        // 탄두가 먼저 적에 닿아 사라지고, 금빛 꼬리는 탄두 쪽으로 줄어들며 옅어짐
        static void TickGoldShot(GoldShot shot)
        {
            float t = (Time.time - shot.BornAt) / GoldShotSeconds;
            bool visible = t >= 0f && t < 1f;
            float head = Mathf.Min(1f, t / GoldTravelRatio);
            shot.Glow.enabled = shot.Core.enabled = visible;
            shot.Bullet.enabled = shot.Halo.enabled = visible && head < 1f;
            if (visible == false)
            {
                return;
            }

            Vector2 delta = shot.To - shot.From;
            float distance = delta.magnitude;
            Vector2 direction = distance > 0.0001f ? delta / distance : Vector2.right;
            Vector2 tip = shot.From + delta * head;
            float tailRatio = distance > 0.0001f ? Mathf.Min(1f, GoldTrailLength / distance) : 0f;
            float after = head < 1f ? 0f : (t - GoldTravelRatio) / (1f - GoldTravelRatio);
            Vector2 tail = shot.From + delta * Mathf.Max(0f, head - tailRatio * (1f - after));
            float fade = 1f - after;

            Stretch(shot.Glow, tail, tip, GoldGlowThickness * shot.Scale);
            Color glow = GoldGlowColor;
            glow.a *= fade;
            shot.Glow.color = DisplayPreferences.EffectColor(glow);

            Stretch(shot.Core, tail, tip, GoldCoreThickness * shot.Scale);
            Color core = GoldCoreColor;
            core.a *= fade;
            shot.Core.color = DisplayPreferences.EffectColor(core);

            if (shot.Bullet.enabled)
            {
                Stretch(shot.Bullet, tip - direction * BulletLength * shot.Scale, tip, BulletThickness * shot.Scale);
                shot.Bullet.color = DisplayPreferences.EffectColor(BulletColor);
                float halo = GoldHaloSize * shot.Scale;
                shot.Halo.transform.localPosition = tip - direction * BulletLength * shot.Scale * 0.3f;
                shot.Halo.transform.localScale = new Vector3(halo, halo, 1f);
                shot.Halo.color = DisplayPreferences.EffectColor(GoldHaloColor);
            }
        }

        // 금빛 섬광과 카드 문양을 표시한다.
        static void TickGlint(Glint glint)
        {
            float t = (Time.time - glint.BornAt) / (glint.Joker ? 0.31f : GlintSeconds);
            bool visible = t >= 0f && t < 1f;
            glint.Horizontal.enabled = glint.Vertical.enabled = visible;
            var mark = glint.Emblem;
            mark.enabled = visible && mark.sprite != null;
            glint.Shard.enabled = mark.enabled;
            if (mark.enabled)
            {
                mark.transform.localPosition = glint.Position + new Vector2(-0.13f * t, 0.1f + t * 0.19f);
                Vector3 iconScale = Vector3.one / mark.sprite.bounds.size.y;
                mark.transform.localScale = iconScale * (glint.Joker ? 0.48f : 0.18f);
                mark.color = DisplayPreferences.EffectColor(glint.Joker ? new Color(1f, 0.13f, 0.15f, 1f-t) : new Color(1f, 0.82f, 0.34f, 1f-t));
                glint.Shard.transform.localPosition = glint.Position + new Vector2(t * 0.22f, 0.06f - t * t * 0.18f);
                glint.Shard.transform.localRotation = Quaternion.Euler(0f, 0f, t * 180f);
                // 조커 본체만 강조하고 주변 파편은 기존 크기를 유지한다.
                glint.Shard.transform.localScale = iconScale * ((glint.Joker ? 0.32f : 0.18f) * 0.58f * (1f - t));
                glint.Shard.color = mark.color;
            }
            if (visible == false)
            {
                return;
            }

            // 마지막 조커는 금빛 섬광이 먼저 퍼지고 붉은 문양이 잠시 남는다.
            if (glint.Joker)
            {
                float pulse = Mathf.Clamp01(t / 0.58f);
                float reach = 0.55f * (1f - Mathf.Pow(1f - pulse, 4f));
                Vector2 axis = new Vector2(1f, 0.26f) * reach;
                Vector2 cross = new Vector2(-axis.y, axis.x) * 0.55f;
                float width = Mathf.Lerp(0.13f, 0.025f, pulse);
                Stretch(glint.Horizontal, glint.Position - axis, glint.Position + axis, width);
                Stretch(glint.Vertical, glint.Position - cross, glint.Position + cross, width);
                glint.Horizontal.color = glint.Vertical.color = DisplayPreferences.EffectColor(new Color(1f, 0.72f, 0.25f, 1f - pulse));
                return;
            }

            float length = GlintSize * Mathf.Lerp(0.5f, 1f, Mathf.Min(1f, t / 0.3f));
            float thickness = 0.07f * (1f - 0.5f * t);
            Vector2 p = glint.Position;
            Stretch(glint.Horizontal, p - new Vector2(length * 0.5f, 0f), p + new Vector2(length * 0.5f, 0f), thickness);
            Stretch(glint.Vertical, p - new Vector2(0f, length * 0.35f), p + new Vector2(0f, length * 0.35f), thickness);
            Color color = new Color(1f, 0.92f, 0.6f, 1f - t * t);
            glint.Horizontal.color = glint.Vertical.color = DisplayPreferences.EffectColor(color);
        }

        // 크게 떠서 판 위로 내려앉듯 줄어든 뒤 옅어짐 (회전 없음)
        static void TickChip(Chip chip)
        {
            float t = (Time.time - chip.BornAt) / ChipSeconds;
            chip.Renderer.enabled = t >= 0f && t < 1f;
            if (chip.Renderer.enabled == false)
            {
                return;
            }

            float land = Mathf.Min(1f, t / 0.3f);
            float size = ChipSize * Mathf.Lerp(1.35f, 1f, 1f - (1f - land) * (1f - land));
            chip.Renderer.transform.localPosition = chip.Position;
            chip.Renderer.transform.localScale = new Vector3(size, size * ChipSquash, 1f);
            chip.Renderer.color = DisplayPreferences.EffectColor(new Color(1f, 0.78f, 0.38f, t < 0.3f ? 1f : 1f - (t - 0.3f) / 0.7f));
        }

        // 탄두가 먼저 적에 닿고 번짐·심은 꼬리부터 줄어듦, 탄두는 닿은 뒤 커지며 사라짐
        static void TickRoyalShot(RoyalShot shot)
        {
            float t = (Time.time - shot.BornAt) / RoyalSeconds;
            bool visible = t >= 0f && t < 1f;
            shot.Glow.enabled = shot.Core.enabled = shot.Head.enabled = visible;
            if (visible == false)
            {
                return;
            }

            float head = Mathf.Min(1f, t / RoyalTravelRatio);
            float tail = Mathf.Max(0f, (t - RoyalTravelRatio * 0.5f) / (1f - RoyalTravelRatio * 0.5f));
            Vector2 a = Vector2.Lerp(shot.From, shot.To, tail);
            Vector2 b = Vector2.Lerp(shot.From, shot.To, head);
            float fade = 1f - t * t;

            Stretch(shot.Glow, a, b, RoyalGlowThickness * (1f - 0.5f * t));
            Color glow = RoyalGlowColor;
            glow.a *= fade;
            shot.Glow.color = DisplayPreferences.EffectColor(glow);

            Stretch(shot.Core, a, b, RoyalCoreThickness);
            Color core = RoyalCoreColor;
            core.a *= fade;
            shot.Core.color = DisplayPreferences.EffectColor(core);

            float size = RoyalHeadSize * (head < 1f ? 0.7f : Mathf.Lerp(0.7f, 1.3f, (t - RoyalTravelRatio) / (1f - RoyalTravelRatio)));
            shot.Head.transform.localPosition = b;
            shot.Head.transform.localScale = new Vector3(size, size, 1f);
            shot.Head.color = DisplayPreferences.EffectColor(new Color(1f, 0.95f, 0.8f, head < 1f ? 1f : 1f - t));
        }

        // 불꽃은 총구 쪽이 가장 밝고 끝으로 갈수록 옅으며, 처음에 빠르게 뻗은 뒤 가늘어지며 사라짐 (회전 없음)
        static void TickRoyalMuzzle(RoyalMuzzle muzzle)
        {
            float t = (Time.time - muzzle.BornAt) / RoyalMuzzleSeconds;
            bool visible = t >= 0f && t < 1f;
            muzzle.Glow.enabled = muzzle.Flame.enabled = visible;
            if (visible == false)
            {
                return;
            }

            float glowSize = RoyalMuzzleGlowSize * Mathf.Lerp(0.8f, 1.1f, t);
            muzzle.Glow.transform.localPosition = muzzle.Position;
            muzzle.Glow.transform.localScale = new Vector3(glowSize, glowSize, 1f);
            muzzle.Glow.color = DisplayPreferences.EffectColor(new Color(1f, 0.3f, 0.32f, 0.75f * (1f - t)));

            // Streak은 +x 끝이 밝으므로 불꽃 끝에서 총구 쪽으로 늘여 총구가 가장 밝게 함
            float length = RoyalFlameLength * Mathf.Lerp(0.6f, 1f, Mathf.Min(1f, t / 0.3f));
            Vector2 tip = muzzle.Position + muzzle.Direction * length;
            Stretch(muzzle.Flame, tip, muzzle.Position, RoyalFlameThickness * (1f - 0.6f * t));
            muzzle.Flame.color = DisplayPreferences.EffectColor(new Color(1f, 0.92f, 0.65f, 1f - t * t));
        }

        // 템페스트 한 발의 첫 번개를 총구에서 첫 적까지 그리고, 그 적에 회전 고리를 띄움
        public void SpawnLightningShot(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target)
        {
            SpawnBolt(origin + MuzzleOffsetOf(source, direction), target, 0f, OrderFor(direction, 0));

            var wheel = wheels[wheelCursor];
            wheelCursor = (wheelCursor + 1) % wheels.Length;
            wheel.Position = target;
            wheel.Angle = Random.Range(0f, 72f);
            wheel.BornAt = Time.time;
            TickWheel(wheel);
        }

        // 같은 발에서 link번째 적으로 튀는 번개를 앞 적에서 이어 그림 (link는 1부터)
        public void SpawnLightningLink(Vector2 from, Vector2 to, int link)
        {
            SpawnBolt(from, to, link * BoltChainDelay, FrontOrder + 1);
        }

        void SpawnBolt(Vector2 from, Vector2 to, float delay, int order)
        {
            var bolt = bolts[boltCursor];
            boltCursor = (boltCursor + 1) % bolts.Length;
            bolt.From = from;
            bolt.To = to;
            bolt.Seed = Random.Range(0, 10000);
            bolt.BornAt = Time.time + delay;
            for (int j = 0; j < BoltSegments; j++)
            {
                bolt.Glows[j].sortingOrder = order;
                bolt.Cores[j].sortingOrder = order + 1;
            }
            TickBolt(bolt);
        }

        // 처음엔 밝게 번쩍이고 이후 옅어짐, 꺾인 모양은 BoltFlickerSeconds마다 새로 뽑음
        static void TickBolt(Bolt bolt)
        {
            float age = Time.time - bolt.BornAt;
            float t = age / BoltSeconds;
            bool visible = t >= 0f && t < 1f;
            if (visible == false)
            {
                for (int j = 0; j < BoltSegments; j++) bolt.Glows[j].enabled = bolt.Cores[j].enabled = false;
                return;
            }

            Vector2 delta = bolt.To - bolt.From;
            float length = delta.magnitude;
            Vector2 side = length > 0.0001f ? new Vector2(-delta.y, delta.x) / length : Vector2.zero;
            float amplitude = Mathf.Min(0.35f, length * 0.12f);
            int step = Mathf.FloorToInt(age / BoltFlickerSeconds);
            float alpha = t < 0.15f ? 1f : (1f - t) / 0.85f;
            float glowWidth = 0.26f * (1f - 0.4f * t);
            float coreWidth = 0.06f;

            Vector2 previous = bolt.From;
            for (int j = 0; j < BoltSegments; j++)
            {
                int k = j + 1;
                Vector2 next = Vector2.Lerp(bolt.From, bolt.To, (float)k / BoltSegments);
                if (k < BoltSegments)
                {
                    float jitter = Hash(bolt.Seed, step, k) * 2f - 1f;
                    next += side * jitter * amplitude * Mathf.Sin(Mathf.PI * k / BoltSegments);
                }

                // 마디 사이가 벌어지지 않게 양 끝을 조금씩 늘림
                Vector2 along = (next - previous).normalized;
                Stretch(bolt.Glows[j], previous - along * glowWidth * 0.3f, next + along * glowWidth * 0.3f, glowWidth);
                Stretch(bolt.Cores[j], previous - along * coreWidth * 0.5f, next + along * coreWidth * 0.5f, coreWidth);

                Color glow = BoltGlowColor;
                glow.a *= alpha;
                bolt.Glows[j].color = DisplayPreferences.EffectColor(glow);
                Color core = BoltCoreColor;
                core.a *= alpha;
                bolt.Cores[j].color = DisplayPreferences.EffectColor(core);
                bolt.Glows[j].enabled = bolt.Cores[j].enabled = true;
                previous = next;
            }
        }

        // 고리는 살짝 커지며 반대 방향으로 돌다가 옅어짐
        static void TickWheel(Wheel wheel)
        {
            float t = (Time.time - wheel.BornAt) / WheelSeconds;
            bool visible = t >= 0f && t < 1f;
            wheel.Renderer.enabled = visible;
            if (visible == false)
            {
                return;
            }

            float size = WheelSize * Mathf.Lerp(0.6f, 1f, 1f - (1f - t) * (1f - t));
            wheel.Renderer.transform.localPosition = wheel.Position;
            wheel.Renderer.transform.localRotation = Quaternion.Euler(0f, 0f, wheel.Angle - 200f * t);
            wheel.Renderer.transform.localScale = new Vector3(size, size, 1f);
            wheel.Renderer.color = DisplayPreferences.EffectColor(new Color(0.75f, 0.9f, 1f, 1f - t));
        }

        // seed·step·k마다 고정된 0~1 값 (같은 step 동안은 번개 모양이 그대로 유지됨)
        static float Hash(int seed, int step, int k)
        {
            return Mathf.Repeat(Mathf.Sin(seed * 12.9898f + step * 78.233f + k * 37.719f) * 43758.5453f, 1f);
        }

        // 범위 폭발의 빛 레이어를 delay초 뒤에 띄움 (링은 공격 반경까지 퍼져 피해 범위를 보여줌)
        // 피해 범위가 아닌 꾸밈 폭발은 ring을 꺼서 범위로 오해하지 않게 함
        public void SpawnBlast(Vector2 position, float radius, float delay, float seconds, bool showdown = false, bool ring = true)
        {
            var blast = blasts[blastCursor];
            blastCursor = (blastCursor + 1) % blasts.Length;
            blast.Position = position;
            blast.Showdown = showdown;
            blast.NoRing = ring == false;
            blast.Radius = radius;
            blast.Seconds = seconds;
            blast.Angle = Random.Range(0f, 360f);
            blast.BornAt = Time.time + delay;
            TickBlast(blast);
        }

        // 섬광은 짧게 부풀며 사라지고, 링과 파편은 빠르게 퍼진 뒤 천천히 멈추며 옅어짐
        static void TickBlast(Blast blast)
        {
            float t = (Time.time - blast.BornAt) / blast.Seconds;
            bool visible = t >= 0f && t < 1f;
            float spread = 1f - (1f - Mathf.Clamp01(t)) * (1f - Mathf.Clamp01(t)) * (1f - Mathf.Clamp01(t));

            // 쇼다운은 보라색 이중 충격파와 금빛 십자 섬광을 남김
            blast.Echo.enabled = visible && blast.Showdown && t > 0.12f;
            blast.Cross.enabled = visible && blast.Showdown && t < 0.5f;
            blast.CrossVertical.enabled = blast.Cross.enabled;
            if (blast.Echo.enabled)
            {
                float echoT = Mathf.Clamp01((t - 0.12f) / 0.88f);
                float size = blast.Radius * 2f / BlastRingRadius * Mathf.Lerp(0.15f, 0.82f, 1f - Mathf.Pow(1f - echoT, 3f));
                blast.Echo.transform.localPosition = blast.Position;
                blast.Echo.transform.localScale = new Vector3(size, size, 1f);
                blast.Echo.color = DisplayPreferences.EffectColor(new Color(0.75f, 0.25f, 1f, 0.9f * (1f - echoT)));
            }
            if (blast.Cross.enabled)
            {
                Stretch(blast.Cross, blast.Position - Vector2.right * blast.Radius, blast.Position + Vector2.right * blast.Radius,
                    blast.Radius * 0.22f * (1f - t * 2f));
                blast.Cross.color = DisplayPreferences.EffectColor(new Color(1f, 0.9f, 0.5f, 1f - t * 2f));
                Stretch(blast.CrossVertical, blast.Position - Vector2.up * blast.Radius * 0.65f,
                    blast.Position + Vector2.up * blast.Radius * 0.65f, blast.Radius * 0.12f * (1f - t * 2f));
                blast.CrossVertical.color = blast.Cross.color;
            }

            float coreT = t / 0.35f;
            blast.Core.enabled = visible && coreT < 1f;
            if (blast.Core.enabled)
            {
                float size = blast.Radius * Mathf.Lerp(1.3f, 1.9f, coreT);
                blast.Core.transform.localPosition = blast.Position;
                blast.Core.transform.localScale = new Vector3(size, size, 1f);
                blast.Core.color = DisplayPreferences.EffectColor(new Color(1f, 0.95f, 0.8f, 1f - coreT));
            }

            blast.Ring.enabled = visible && blast.NoRing == false;
            if (blast.Ring.enabled)
            {
                float ringRadius = blast.Radius * Mathf.Lerp(0.25f, 1f, spread);
                float scale = ringRadius * 2f / BlastRingRadius;
                blast.Ring.transform.localPosition = blast.Position;
                blast.Ring.transform.localScale = new Vector3(scale, scale, 1f);
                blast.Ring.color = DisplayPreferences.EffectColor(new Color(1f, 0.72f, 0.38f, 0.9f * (1f - t)));
                if (blast.Showdown) blast.Ring.color = DisplayPreferences.EffectColor(new Color(0.6f, 0.32f, 1f, 1f - t));
            }

            for (int i = 0; i < blast.Sparks.Length; i++)
            {
                var spark = blast.Sparks[i];
                spark.enabled = visible;
                if (!spark.enabled) continue;
                float angle = (blast.Angle + i * (360f / blast.Sparks.Length) + (i % 2) * 17f) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float reach = (i % 2 == 0 ? 1.25f : 0.95f) * blast.Radius;
                var head = blast.Position + direction * reach * Mathf.Lerp(0.15f, 1f, spread);
                float length = reach * (0.32f - 0.2f * t);
                Stretch(spark, head - direction * length, head, 0.1f * Mathf.Sqrt(blast.Radius) * (1f - t));
                if (blast.Showdown)
                    Stretch(spark, head - direction * length * 1.5f, head, 0.23f * Mathf.Sqrt(blast.Radius) * (1f - t));
                spark.color = DisplayPreferences.EffectColor(new Color(1f, 0.8f + 0.15f * (1f - t), 0.45f, 1f - t));
            }
        }

        // 공격 1발의 Tracer를 그림 (관통은 Beam이 따로 그리므로 제외)
        public void SpawnTracer(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target)
        {
            if (source == null || source.Pattern == AttackPattern.Pierce)
            {
                return;
            }

            Vector2 from = origin + MuzzleOffsetOf(source, direction);
            if ((target - from).sqrMagnitude < 0.0001f)
            {
                return;
            }

            Tracer tracer = tracers[tracerCursor];
            tracerCursor = (tracerCursor + 1) % tracers.Length;

            tracer.From = from;
            tracer.To = target;
            tracer.Style = StyleOf(source.Pattern);
            tracer.BornAt = Time.time;
            tracer.Renderer.sortingOrder = OrderFor(direction, 0);
            tracer.Renderer.enabled = true;

            // 이번 프레임의 Tick이 이미 지났을 수 있으므로 바로 위치·크기·색을 잡음
            // (안 잡으면 이전 상태 그대로 한 프레임 그려져 엉뚱한 곳에 흰 띠가 보임)
            TickTracer(tracer);
        }

        // 관통 1발의 Beam을 그림 (유닛에 궤적 스프라이트가 없으면 그리지 않음)
        // length - 타겟 뒤로 뻗는 거리 (하우스 룰이 늘릴 수 있어 전투 기록의 값을 씀)
        public void SpawnBeam(UnitDefinition source, Vector2 origin, AimDirection direction, Vector2 target, float length)
        {
            if (source != null && source.StraightPierce)
            {
                var muzzle = PierceGeometry.Muzzle(source, origin, direction);
                if (source.Id == CheckRaiseId)
                {
                    SpawnRaise(direction, muzzle, PierceGeometry.End(muzzle, target, length));
                    SpawnSniperImpact(muzzle, 0.75f, OrderFor(direction, 1));
                    return;
                }
                var tracer = tracers[tracerCursor];
                tracerCursor = (tracerCursor + 1) % tracers.Length;
                tracer.From = muzzle;
                tracer.To = PierceGeometry.End(muzzle, target, length);
                tracer.Style = SniperTracer;
                tracer.BornAt = Time.time;
                tracer.Renderer.sortingOrder = OrderFor(direction, 0);
                tracer.Renderer.enabled = true;
                TickTracer(tracer);
                SpawnSniperImpact(muzzle, 0.55f, OrderFor(direction, 1));
                return;
            }
            Sprite core = source == null ? null : source.PierceTrailEffect;
            if (core == null)
            {
                return;
            }

            Vector2 from = origin + MuzzleOffsetOf(source, direction);
            Vector2 delta = target - from;
            if (delta.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Beam beam = beams[beamCursor];
            beamCursor = (beamCursor + 1) % beams.Length;

            beam.From = from;
            beam.Target = target;
            beam.End = target + delta.normalized * Mathf.Max(MinBeamOvershoot, length);
            beam.BornAt = Time.time;
            beam.Core.sprite = core;
            beam.RailGunner = source.Id == "straight_flush";

            beam.Core.sortingOrder = OrderFor(direction, 0);
            beam.Glow.sortingOrder = OrderFor(direction, -1);
            beam.Tail.sortingOrder = OrderFor(direction, -1);
            beam.Flash.sortingOrder = OrderFor(direction, 1);

            // Tracer와 같은 이유로 바로 그림
            TickBeam(beam);
        }

        // 짧은 백색 충격과 흩어지는 황동색 파편. 원형 마법진이나 지속 광선은 사용하지 않는다.
        public void SpawnSniperImpact(Vector2 position, float size = 1f, int order = FrontOrder + 2, float delay = 0f, float seconds = 0.24f)
        {
            var impact = impacts[impactCursor];
            impactCursor = (impactCursor + 1) % impacts.Length;
            impact.Position = position;
            impact.Size = size;
            impact.Seconds = seconds;
            impact.BornAt = Time.time + delay;
            impact.Core.sortingOrder = order;
            foreach (var spark in impact.Sparks) spark.sortingOrder = order;
            TickImpact(impact);
        }

        static void TickImpact(Impact impact)
        {
            float t = (Time.time - impact.BornAt) / impact.Seconds;
            bool visible = t >= 0 && t < 1;
            impact.Core.enabled = visible && t < 0.38f;
            if (impact.Core.enabled)
            {
                impact.Core.transform.localPosition = impact.Position;
                impact.Core.transform.localScale = Vector3.one * impact.Size * Mathf.Lerp(0.6f, 0.2f, t);
                impact.Core.color = DisplayPreferences.EffectColor(new Color(1f, 0.94f, 0.8f, 1 - t / 0.38f));
            }
            for (int i = 0; i < impact.Sparks.Length; i++)
            {
                var spark = impact.Sparks[i];
                spark.enabled = visible;
                if (!spark.enabled) continue;
                float angle = (i * 137.5f + 15f) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float distance = impact.Size * (0.08f + 0.65f * t);
                float length = impact.Size * (0.23f - 0.16f * t);
                var head = impact.Position + direction * distance;
                Stretch(spark, head, head + direction * length, 0.045f * impact.Size * (1-t));
                spark.color = DisplayPreferences.EffectColor(new Color(1f, 0.65f + 0.2f * (1-t), 0.32f, (1-t)*(1-t)));
            }
        }

        // 살아 있는 Tracer·Beam을 시간에 맞춰 다시 그림
        public void Tick()
        {
            foreach (var impact in impacts) TickImpact(impact);
            foreach (var blast in blasts) TickBlast(blast);
            foreach (var bolt in bolts) TickBolt(bolt);
            foreach (var wheel in wheels) TickWheel(wheel);
            foreach (var shot in royalShots) TickRoyalShot(shot);
            foreach (var muzzle in royalMuzzles) TickRoyalMuzzle(muzzle);
            foreach (var raise in raises) TickRaise(raise);
            foreach (var chip in chips) TickChip(chip);
            foreach (var shot in goldShots) TickGoldShot(shot);
            foreach (var glint in glints) TickGlint(glint);
            foreach (var shot in allInShots) TickAllInShot(shot);
            for (int i = 0; i < tracers.Length; i++)
            {
                TickTracer(tracers[i]);
            }

            for (int i = 0; i < beams.Length; i++)
            {
                TickBeam(beams[i]);
            }
        }

        // 새 전투를 시작할 때 남은 연출을 모두 끔
        public void Clear()
        {
            foreach (var impact in impacts)
            {
                impact.BornAt = float.NegativeInfinity;
                impact.Core.enabled = false;
                foreach (var spark in impact.Sparks) spark.enabled = false;
            }
            foreach (var blast in blasts)
            {
                blast.BornAt = float.NegativeInfinity;
                blast.Core.enabled = blast.Ring.enabled = false;
                blast.Echo.enabled = blast.Cross.enabled = blast.CrossVertical.enabled = false;
                foreach (var spark in blast.Sparks) spark.enabled = false;
            }
            foreach (var bolt in bolts)
            {
                bolt.BornAt = float.NegativeInfinity;
                TickBolt(bolt);
            }
            foreach (var wheel in wheels)
            {
                wheel.BornAt = float.NegativeInfinity;
                wheel.Renderer.enabled = false;
            }
            foreach (var shot in royalShots)
            {
                shot.BornAt = float.NegativeInfinity;
                shot.Glow.enabled = shot.Core.enabled = shot.Head.enabled = false;
            }
            foreach (var muzzle in royalMuzzles)
            {
                muzzle.BornAt = float.NegativeInfinity;
                muzzle.Glow.enabled = muzzle.Flame.enabled = false;
            }
            foreach (var raise in raises)
            {
                raise.BornAt = float.NegativeInfinity;
                raise.Trail.enabled = raise.Glow.enabled = raise.Core.enabled = raise.Bullet.enabled = raise.Halo.enabled = false;
            }
            foreach (var chip in chips)
            {
                chip.BornAt = float.NegativeInfinity;
                chip.Renderer.enabled = false;
            }
            foreach (var shot in goldShots)
            {
                shot.BornAt = float.NegativeInfinity;
                shot.Glow.enabled = shot.Core.enabled = shot.Bullet.enabled = shot.Halo.enabled = false;
            }
            foreach (var glint in glints)
            {
                glint.BornAt = float.NegativeInfinity;
                glint.Shard.enabled = glint.Emblem.enabled = glint.Horizontal.enabled = glint.Vertical.enabled = false;
            }
            foreach (var shot in allInShots)
            {
                shot.BornAt = float.NegativeInfinity;
                TickAllInShot(shot);
            }
            foreach (Tracer tracer in tracers)
            {
                tracer.Renderer.enabled = false;
            }

            foreach (Beam beam in beams)
            {
                beam.BornAt = float.NegativeInfinity;
                beam.Core.enabled = beam.Glow.enabled = beam.Tail.enabled = beam.Flash.enabled = false;
            }
        }

        // 머리가 먼저 적에 닿고 꼬리가 뒤따라와 머리 쪽으로 줄어들며 사라짐
        static void TickTracer(Tracer tracer)
        {
            SpriteRenderer sr = tracer.Renderer;
            if (sr.enabled == false)
            {
                return;
            }

            float t = (Time.time - tracer.BornAt) / tracer.Style.Seconds;
            if (t >= 1f)
            {
                sr.enabled = false;
                return;
            }

            float head = Mathf.Min(1f, t / TracerTravelRatio);
            float tail = Mathf.Max(0f, (t - TracerTravelRatio * 0.5f) / (1f - TracerTravelRatio * 0.5f));
            Vector2 a = Vector2.Lerp(tracer.From, tracer.To, tail);
            Vector2 b = Vector2.Lerp(tracer.From, tracer.To, head);

            Color color = tracer.Style.Color;
            color.a = 1f - Mathf.Max(0f, t - 0.5f) * 2f;
            sr.color = DisplayPreferences.EffectColor(color);
            Stretch(sr, a, b, tracer.Style.Thickness);
        }

        // 처음 BeamExtendSeconds 동안 총구에서 끝까지 뻗고, 이후 굵기가 줄며 사라짐
        static void TickBeam(Beam beam)
        {
            float age = Time.time - beam.BornAt;
            if (age >= BeamSeconds || age < 0f)
            {
                if (beam.Core.enabled || beam.Flash.enabled)
                {
                    beam.Core.enabled = beam.Glow.enabled = beam.Tail.enabled = beam.Flash.enabled = false;
                }
                return;
            }

            float coreLength = Vector2.Distance(beam.From, beam.Target);
            float totalLength = coreLength + Vector2.Distance(beam.Target, beam.End);
            float reach = totalLength * Mathf.Min(1f, age / BeamExtendSeconds);

            // 다 뻗은 뒤로는 굵기를 1 -> 0으로 줄임 (처음엔 천천히, 끝에서 빠르게)
            float fade = Mathf.Max(0f, (age - BeamExtendSeconds) / (BeamSeconds - BeamExtendSeconds));
            float width = 1f - fade * fade;

            Vector2 direction = (beam.Target - beam.From).normalized;
            // 레일건은 적을 지난 구간까지 같은 심을 이어 관통선이 끊기지 않게 함
            Vector2 coreEnd = beam.From + direction * (beam.RailGunner ? reach : Mathf.Min(reach, coreLength));
            Stretch(beam.Core, beam.From, coreEnd, BeamCoreThickness * width);
            beam.Core.color = DisplayPreferences.EffectColor(new Color(1f, 1f, 1f, width));
            beam.Core.enabled = true;

            Stretch(beam.Glow, beam.From, coreEnd, (beam.RailGunner ? 0.22f : BeamGlowThickness) * (0.6f + 0.4f * width));
            Color glow = beam.RailGunner ? new Color(0.15f, 0.85f, 1f, 0.4f) : BeamGlowColor;
            glow.a *= width;
            beam.Glow.color = DisplayPreferences.EffectColor(glow);
            beam.Glow.enabled = true;

            // 적을 지난 꼬리 - 다 뻗었을 때 기준으로 끝 쪽이 투명해지는 Streak을 그림
            bool tailVisible = beam.RailGunner == false && reach > coreLength + 0.01f;
            if (tailVisible)
            {
                Stretch(beam.Tail, beam.Target, beam.Target + direction * (reach - coreLength), BeamTailThickness * width);
                Color tail = beam.RailGunner ? new Color(0.4f, 0.95f, 1f, 0.85f) : BeamTailColor;
                tail.a *= width;
                beam.Tail.color = DisplayPreferences.EffectColor(tail);
            }
            beam.Tail.enabled = tailVisible;

            // 총구 Flash - 커지면서 옅어짐
            float flashT = age / FlashSeconds;
            if (flashT < 1f)
            {
                float size = beam.RailGunner ? Mathf.Lerp(0.25f, 0.5f, flashT) : Mathf.Lerp(FlashStartSize, FlashEndSize, flashT);
                Transform flash = beam.Flash.transform;
                flash.localPosition = new Vector3(beam.From.x, beam.From.y, 0f);
                flash.localRotation = Quaternion.identity;
                flash.localScale = new Vector3(size / beam.Flash.sprite.bounds.size.x, size / beam.Flash.sprite.bounds.size.y, 1f);
                Color color = beam.RailGunner ? new Color(0.7f, 1f, 1f, 1f) : FlashColor;
                color.a = 1f - flashT;
                beam.Flash.color = DisplayPreferences.EffectColor(color);
            }
            beam.Flash.enabled = flashT < 1f;
        }

        // 스프라이트를 a에서 b까지 thickness 굵기로 늘여 놓음 (스프라이트의 +x가 b 쪽)
        static void Stretch(SpriteRenderer sr, Vector2 a, Vector2 b, float thickness)
        {
            Vector2 delta = b - a;
            Vector2 size = sr.sprite.bounds.size;
            Vector2 middle = (a + b) * 0.5f;

            sr.transform.localPosition = new Vector3(middle.x, middle.y, 0f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            sr.transform.localScale = new Vector3(Mathf.Max(0.0001f, delta.magnitude) / size.x, Mathf.Max(0.0001f, thickness) / size.y, 1f);
        }

        static TracerStyle StyleOf(AttackPattern pattern)
        {
            switch (pattern)
            {
                case AttackPattern.Shotgun:
                case AttackPattern.Heavy:
                    return HeavyTracer;
                case AttackPattern.Multi:
                    return MultiTracer;
                case AttackPattern.Splash:
                    return ShellTracer;
                default:
                    return RapidTracer;
            }
        }

        static int OrderFor(AimDirection direction, int offset)
        {
            if (direction == AimDirection.Up)
            {
                return Mathf.Min(FrontOrder - BackOrderOffset + offset, BackOrderMax);
            }
            return FrontOrder + offset;
        }

        // 연출 시작점으로 쓸 첫 번째 총구 위치 (왼쪽은 오른쪽 총구의 x를 뒤집어 씀)
        static Vector2 MuzzleOffsetOf(UnitDefinition definition, AimDirection direction)
        {
            Vector2[] muzzles = definition.MuzzlesFor(direction);

            if (muzzles == null || muzzles.Length == 0)
            {
                return Vector2.zero;
            }

            Vector2 muzzle = muzzles[0];
            return direction == AimDirection.Left ? new Vector2(-muzzle.x, muzzle.y) : muzzle;
        }

        // 가로 단면 - 가운데가 가장 밝고 위아래 가장자리로 갈수록 투명
        static float Across(float y)
        {
            float d = Mathf.Abs(y - 0.5f) * 2f;
            return (1f - d) * (1f - d);
        }

        // 길이 방향 양 끝을 살짝 흐려 끝이 각지지 않게 함
        static float Ends(float x)
        {
            return Mathf.SmoothStep(0f, 1f, x / 0.08f) * Mathf.SmoothStep(0f, 1f, (1f - x) / 0.08f);
        }

        // 흰색에 alpha(x, y)만 다른 텍스처로 스프라이트를 만듦 (x·y는 0~1, shade가 있으면 밝기도 다르게 함)
        static Sprite MakeSprite(int width, int height, System.Func<float, float, float> alpha, System.Func<float, float, float> shade = null)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width, v = (y + 0.5f) / height;
                    float a = Mathf.Clamp01(alpha(u, v));
                    byte value = shade == null ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(shade(u, v)) * 255f);
                    pixels[y * width + x] = new Color32(value, value, value, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), height);
        }

        static SpriteRenderer MakeRenderer(string name, Transform parent, Sprite sprite, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.enabled = false;
            if (material != null)
            {
                sr.sharedMaterial = material;
            }
            return sr;
        }
    }
}
