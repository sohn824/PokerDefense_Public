using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * UnitSlotView
     *
     * 보드 한 칸의 월드 스페이스 표현과 클릭 판정 영역
     *
     * highlight - 배치 안내, 선택, 합치기, 조합, 목표 재료를 테두리 모양으로 구분
     * art - 유닛 아트
     * muzzle - 발사 순간의 총구 화염 (총구가 여럿이면 복제해 씀)
     * starLabel - 랭크 별
     * combineMark - 조합할 수 있는 유닛 표시 (같은 조합의 두 재료는 같은 모양과 색)
     * spotMark - 놓으려는 유닛이 자리에 따라 받는 효과가 있는 칸 표시
     * actionHint - 이 칸을 누르면 일어날 일 (배치·합치기·유닛 교체·이동·교환 등)
     * hitbox - BoardScreen의 Physics2D 클릭 검사 대상 (누를 수 없는 칸은 꺼 둠)
     */
    public sealed class UnitSlotView : MonoBehaviour
    {
        // 칸 깜빡임 종류 (합치기·조합할 수 있는 칸, 처음 몇 Run의 배치 안내)
        public enum Pulse { None, Merge, Combine, Place }

        // 칸 테두리 이미지 - 배치 안내(씬에 연결된 기본), 고른 칸, 합치기, 조합, 목표 재료
        Sprite placeFrame;
        static Sprite selectedFrame;
        static Sprite mergeFrame;
        static Sprite combineFrame;
        static Sprite goalFrame;

        // 목표 조합의 재료 칸인지 (다른 표시가 없어도 테두리를 켜 둠)
        bool goalMaterial;

        // 깜빡이는 빠르기와 투명도 범위 (배치 안내는 더 옅게)
        const float PulseSpeed = 4f;
        const float PlaceAlphaMin = 0.36f;
        const float PlaceAlphaMax = 0.68f;
        const float PulseAlphaMin = 0.68f;
        const float PulseAlphaMax = 1f;

        // 깜빡이지 않는 배치 안내 테두리의 투명도
        const float PlaceFrameAlpha = 0.48f;

        // 조합 표시의 위치 오프셋 (칸 오른쪽 위)과 커졌다 작아지는 정도
        static readonly Vector3 CombineMarkPosition = new Vector3(0.34f, 0.2f, 0f);
        const float CombineMarkPulse = 0.15f;

        // 자리 효과 표시의 위치 오프셋 (칸 왼쪽, 별과 목표 표시와 행동 문구를 피함)과 색
        static readonly Vector3 SpotMarkPosition = new Vector3(-0.34f, -0.04f, 0f);
        static readonly Color SpotMarkColor = new Color(0.44f, 0.82f, 0.55f);

        // 아트는 칸 높이의 85%로 두고 발끝을 칸 바닥에 붙임
        internal const float ArtScale = 0.85f;
        internal const float ArtBottomY = -0.46f;

        // 유닛의 별 표시 위치 오프셋
        internal const float StarTopY = 0.40f;

        // 선택 후 각 칸에 뜨는 행동 문구(이동/머지/교환)의 위치 오프셋
        // 유닛 몸통에 묻히지 않게 칸 아래쪽 발치에 둠
        const float ActionHintY = -0.30f;

        // 폭이 넓은 유닛이 슬롯 타일을 넘지 않도록 이 폭에 맞춰 기준 배율을 낮춤
        internal const float ArtMaxWidth = 0.9f;

        // 발사 반동 연출용 상수
        const float RecoilMaxSeconds = 0.10f;
        const float RecoilIntervalRatio = 0.45f;
        const float RecoilAmount = 0.06f;

        // 호흡 연출용 상수
        const float BreathAmount = 0.015f;
        const float BreathSpeed = 2.9f;

        // 총구 화염 연출용 상수
        const float MuzzleSeconds = 0.06f;
        const float MuzzleScale = 0.40f;

        // 발사 전 예열 연출용 상수 - 공격 간격이 2초 이상인 유닛만, 쏘기 0.3초 전부터 총구에 빛이 모임
        internal const float ChargeMaxRate = 0.5f;
        internal const float ChargeSeconds = 0.3f;
        const float ChargeScaleFrom = 0.5f;
        const float ChargeScaleTo = 0.14f;
        static readonly Color ChargeColor = new Color(1f, 0.82f, 0.4f);

        // 공용 총구 화염을 그리지 않는 소버린의 id
        const string RoyalId = "royal_straight_flush";

        // 머지·승급 Sweep 연출용 상수
        const float SweepSeconds = 0.9f;
        static readonly int SweepProgressId = Shader.PropertyToID("_SweepProgress");

        // 승급 연출용 상수 (아트 튀기·빛 고리·승급 문구·별 강조)
        const float PromoteSeconds = 1.1f;
        const float PromotePopSeconds = 0.35f;
        const float PromotePunch = 0.3f;
        const float PromoteRingSeconds = 0.6f;
        const float PromoteRingFrom = 0.4f;
        const float PromoteRingTo = 1.7f;
        const float PromoteRingY = 0f;
        const float PromoteTextY = 0.55f;
        const float PromoteTextRise = 0.45f;
        const float PromoteTextFadeStart = 0.7f;
        const float PromoteStarPop = 0.8f;
        static readonly Color PromoteColor = new Color(0.6f, 0.95f, 1f);

        // ★3이 되면 금색으로 더 크게 보여줌
        static readonly Color PromoteMaxColor = new Color(1f, 0.82f, 0.25f);
        const float PromoteMaxSize = 1.3f;

        // 빛 고리 텍스처 크기 (코드로 한 번 만들어 모든 칸이 같이 씀)
        const int RingTextureSize = 128;
        static Sprite promoteRingSprite;

        // 특수·조합 전용 유닛의 별 하나에 흐르는 홀로그램 색
        // 네 모서리에 색상환을 조금씩 어긋나게 넣고 시간에 따라 돌림
        const string HoloStar = "★";
        const float HoloCyclesPerSecond = 0.25f;
        const float HoloSaturation = 0.55f;

        // 최고 랭크 Rim 연출용 프로퍼티
        static readonly int RimAmountId = Shader.PropertyToID("_RimAmount");

        // 배치·교체 Appear 연출용 상수
        const float AppearSeconds = 0.45f;
        static readonly int AppearProgressId = Shader.PropertyToID("_AppearProgress");

        [SerializeField] SpriteRenderer highlight;

        [Tooltip("유닛 아트")]
        [SerializeField] SpriteRenderer art;

        [Tooltip("발사 순간의 총구 화염 이펙트")]
        [SerializeField] SpriteRenderer muzzle;

        [SerializeField] TextMeshPro starLabel;
        [SerializeField] Collider2D hitbox;

        // 선택 후 이 칸을 누르면 무슨 일이 일어나는지 미리 보여주는 문구
        TextMeshPro actionHint;

        // 조합할 수 있는 유닛에 띄우는 표시
        TextMeshPro combineMark;

        // 지금 깜빡이는 종류
        Pulse pulse;

        UnitInstance current;

        // 홀로그램 별을 쓰는 동안 바꾼 starLabel 색을 되돌릴 원래 색
        Color starBaseColor;
        bool holoStar;

        // 현재 아트 스프라이트를 칸에 맞춘 기준 배율 (좁은 유닛은 ArtScale 그대로)
        float artFitScale = ArtScale;

        // 총구가 여럿인 유닛이 쓰는 muzzle 렌더러 풀
        // [0]은 씬에 있는 muzzle이고 나머지는 처음 쓸 때 복제해서 붙임
        readonly List<SpriteRenderer> muzzlePool = new List<SpriteRenderer>();

        // 공용 이펙트 (유닛 전용 이펙트가 없는 경우 사용)
        Sprite sharedMuzzleSprite;

        // Sweep 연출을 시작한 Time.time (재생 중이 아니면 -1)
        float sweepStartedAt = -1f;

        // Appear 연출을 시작한 Time.time (재생 중이 아니면 -1)
        float appearStartedAt = -1f;

        // 발사 전 총구에 모이는 빛 (처음 쓸 때 만듦)
        SpriteRenderer chargeGlow;

        // 승급 연출의 빛 고리와 문구
        SpriteRenderer promoteRing;
        TextMeshPro promoteText;

        // 승급 연출을 시작한 Time.time (재생 중이 아니면 -1)
        float promoteStartedAt = -1f;

        // 이번 승급 연출의 색과 크기 배율 (★3이면 금색·더 큼)
        Color promoteColor;
        float promoteSize = 1f;

        // 이 칸만 빛나게 하려고 Sweep 진행도·Rim 세기·Appear 진행도를 머티리얼 대신 여기에 넣음
        // (UnitSprite.shader의 _SweepProgress·_RimAmount·_AppearProgress 프로퍼티)
        MaterialPropertyBlock artBlock;

        public int Index { get; private set; }

        void Awake()
        {
            LoadFrames();
            artBlock = new MaterialPropertyBlock();

            starLabel.outlineColor = new Color32(0, 0, 0, 255);
            starLabel.outlineWidth = 0.25f;
            // 유닛 아트(sortingOrder 3)에 가리지 않도록 더 위로 올림
            starLabel.sortingOrder = 6;
            starLabel.transform.localPosition = new Vector3(0f, StarTopY, 0f);
            starBaseColor = starLabel.color;
            sharedMuzzleSprite = muzzle.sprite;
        }

        // Bind에서 처음 한 번 호출
        // starLabel을 복제해 행동 문구용 라벨을 만듦
        void BuildActionHint()
        {
            actionHint = Instantiate(starLabel, transform);
            actionHint.name = "ActionHint";
            actionHint.transform.localPosition = new Vector3(0f, ActionHintY, 0f);
            actionHint.rectTransform.sizeDelta = new Vector2(1.8f, 0.5f);
            actionHint.fontSize = starLabel.fontSize * 1.2f;
            actionHint.color = new Color(1f, 0.96f, 0.72f);
            actionHint.outlineColor = new Color32(0, 0, 0, 255);
            actionHint.outlineWidth = 0.35f;
            actionHint.alignment = TextAlignmentOptions.Center;
            actionHint.sortingOrder = 8;
            actionHint.textWrappingMode = TextWrappingModes.NoWrap;
            actionHint.text = string.Empty;
            actionHint.gameObject.SetActive(false);
        }

        // 칸 번호를 정하고 유닛 아트에 머티리얼을 씌움 (BoardScreen.Awake에서 한 번 호출)
        public void Bind(int index, Material artMaterial)
        {
            Index = index;

            if (artMaterial != null)
            {
                art.sharedMaterial = artMaterial;
            }

            if (actionHint == null)
            {
                BuildActionHint();
                BuildCombineMark();
                BuildPromote();
            }
        }

        // Bind에서 처음 한 번 호출
        // starLabel을 복제해 조합 표시용 라벨을 만듦
        void BuildCombineMark()
        {
            combineMark = Instantiate(starLabel, transform);
            combineMark.name = "CombineMark";
            combineMark.transform.localPosition = CombineMarkPosition;
            combineMark.rectTransform.sizeDelta = new Vector2(1f, 0.5f);
            combineMark.fontSize = starLabel.fontSize * 1.4f;
            combineMark.color = Color.white;
            combineMark.outlineColor = new Color32(0, 0, 0, 255);
            combineMark.outlineWidth = 0.3f;
            combineMark.alignment = TextAlignmentOptions.Center;
            combineMark.sortingOrder = 8;
            combineMark.textWrappingMode = TextWrappingModes.NoWrap;
            combineMark.text = string.Empty;
            combineMark.gameObject.SetActive(false);
        }

        TextMeshPro spotMark;

        // 지금 놓거나 옮기려는 유닛이 이 칸에서 자리에 따른 효과를 받으면 표시 (효과 종류와 상관없이 같은 모양)
        public void SetSpotMark(bool visible)
        {
            if (visible && spotMark == null)
            {
                spotMark = Instantiate(starLabel, transform);
                spotMark.name = "SpotMark";
                spotMark.transform.localPosition = SpotMarkPosition;
                spotMark.transform.localScale = Vector3.one;
                spotMark.enableVertexGradient = false;
                spotMark.fontSize = starLabel.fontSize * 1.8f;
                spotMark.color = SpotMarkColor;
                spotMark.text = "+";
                spotMark.sortingOrder = 8;
            }

            if (spotMark != null)
            {
                spotMark.gameObject.SetActive(visible);
            }
        }

        // 조합 표시를 바꿈 (빈 문자열이면 숨김)
        TextMeshPro goalMark;

        public void SetGoalMark(bool visible)
        {
            goalMaterial = visible;
            if (visible && goalMark == null)
            {
                goalMark = Instantiate(starLabel, transform);
                goalMark.name = "GoalMark";
                goalMark.transform.localPosition = new Vector3(-0.29f, 0.2f, 0f);
                goalMark.transform.localScale = Vector3.one;
                goalMark.enableVertexGradient = false;
                goalMark.color = UiStyle.Goal;
                goalMark.text = Loc.T("slot.goal");
                goalMark.sortingOrder = 7;
            }
            if (goalMark != null) goalMark.gameObject.SetActive(visible);
        }

        public void SetCombineMark(string text)
        {
            combineMark.text = text;
            combineMark.gameObject.SetActive(string.IsNullOrEmpty(text) == false);
        }

        // 합칠 수 있는 칸의 깜빡임과 조합 표시의 움직임 (일시정지 중에도 실제 시간으로 움직임)
        void Update()
        {
            float wave = (Mathf.Sin(Time.unscaledTime * PulseSpeed) + 1f) * 0.5f;

            if (pulse != Pulse.None)
            {
                float alpha = pulse == Pulse.Place
                    ? Mathf.Lerp(PlaceAlphaMin, PlaceAlphaMax, wave)
                    : Mathf.Lerp(PulseAlphaMin, PulseAlphaMax, wave);
                highlight.color = new Color(1f, 1f, 1f, alpha);
            }

            if (combineMark != null && combineMark.gameObject.activeSelf)
            {
                combineMark.transform.localScale = Vector3.one * (1f + CombineMarkPulse * wave);
            }
        }

        // Bind에서 처음 한 번 호출
        // 아트 뒤에 퍼지는 빛 고리와, starLabel을 복제한 승급 문구를 만듦
        void BuildPromote()
        {
            GameObject ring = new GameObject("PromoteRing", typeof(SpriteRenderer));
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0f, PromoteRingY, 0f);
            promoteRing = ring.GetComponent<SpriteRenderer>();
            promoteRing.sprite = PromoteRingSprite();
            promoteRing.sortingLayerID = art.sortingLayerID;
            // 유닛 아트 바로 뒤에 그림
            promoteRing.sortingOrder = art.sortingOrder - 1;
            promoteRing.enabled = false;

            promoteText = Instantiate(starLabel, transform);
            promoteText.name = "PromoteText";
            promoteText.fontSize = starLabel.fontSize * 1.3f;
            promoteText.rectTransform.sizeDelta = new Vector2(2.4f, 0.5f);
            promoteText.alignment = TextAlignmentOptions.Center;
            promoteText.textWrappingMode = TextWrappingModes.NoWrap;
            promoteText.outlineColor = new Color32(0, 0, 0, 255);
            promoteText.outlineWidth = 0.3f;
            promoteText.sortingOrder = 9;
            promoteText.text = string.Empty;
            promoteText.gameObject.SetActive(false);
        }

        // 가운데가 은은하게 밝고 가장자리에 밝은 띠가 있는 원형 빛 고리 스프라이트 (처음 쓸 때 한 번 만듦)
        static Sprite PromoteRingSprite()
        {
            if (promoteRingSprite != null)
            {
                return promoteRingSprite;
            }

            Texture2D texture = new Texture2D(RingTextureSize, RingTextureSize, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = RingTextureSize * 0.5f;

            for (int y = 0; y < RingTextureSize; y++)
            {
                for (int x = 0; x < RingTextureSize; x++)
                {
                    // 중심에서의 거리 (0 중심 -> 1 가장자리)
                    float d = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half;
                    float band = (d - 0.8f) / 0.09f;
                    float ring = Mathf.Exp(-band * band);
                    float glow = 0.3f * Mathf.Clamp01(1f - d);
                    float alpha = d >= 1f ? 0f : Mathf.Clamp01(ring + glow);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();

            // 1유닛 크기 스프라이트 (칸 높이와 같음)
            promoteRingSprite = Sprite.Create(texture, new Rect(0f, 0f, RingTextureSize, RingTextureSize),
                new Vector2(0.5f, 0.5f), RingTextureSize);
            return promoteRingSprite;
        }

        // 빈 문자열이면 문구를 숨김
        public void SetActionHint(string text)
        {
            bool show = string.IsNullOrEmpty(text) == false;

            if (show)
            {
                // 유닛 그림 위에서도 읽히게 글자 뒤에 어두운 띠를 둠
                actionHint.text = "<mark=#000000B0 padding=\"12,12,4,4\">" + text + "</mark>";
            }

            actionHint.gameObject.SetActive(show);
        }

        // 카드는 바깥쪽부터 소모하고 가운데 조커를 마지막에 남김
        SpriteRenderer[] salvoCards;
        static readonly int[] CardPositions = { -2, 2, -1, 1, 0 };

        void PrepareSalvoCards(UnitDefinition definition)
        {
            if (salvoCards != null || definition.SalvoCard == null)
                return;
            salvoCards = new SpriteRenderer[CombatContext.SalvoSize];
            for (int i = 0; i < salvoCards.Length; i++)
            {
                int x = CardPositions[i];
                var card = new GameObject("SalvoCard").AddComponent<SpriteRenderer>();
                salvoCards[i] = card;
                card.transform.SetParent(transform, false);
                card.transform.localPosition = new Vector3(0.28f + x * 0.066f, 0.36f - x * 0.042f - x * x * 0.009f, 0);
                card.transform.localRotation = Quaternion.Euler(0, 0, -25f - x * 12f);
                card.sprite = definition.SalvoCard;
                card.sortingLayerID = art.sortingLayerID;
                card.sortingOrder = 4;
                var icon = new GameObject("Suit").AddComponent<SpriteRenderer>();
                icon.transform.SetParent(card.transform, false);
                icon.sortingLayerID = art.sortingLayerID;
                icon.sortingOrder = 5;
                icon.sprite = definition.SalvoIcon(i);
                if (icon.sprite != null)
                    icon.transform.localScale = Vector3.one * (card.sprite.bounds.size.y * 0.53f / icon.sprite.bounds.size.y);
                icon.color = x == 0 ? new Color(1f, 0.1f, 0.1f) : new Color(0.55f, 0.25f, 0.05f);
            }
        }

        void UpdateSalvoCards(int shots, float age)
        {
            if (salvoCards == null)
                return;
            int fired = shots == 0 ? 0 : (shots - 1) % CombatContext.SalvoSize + 1;
            for (int i = 0; i < salvoCards.Length; i++)
            {
                var card = salvoCards[i];
                float flash = i == fired - 1 ? Mathf.Clamp01(1f - age / 0.085f) : 0f;
                bool visible = i >= fired || flash > 0;
                if (card.gameObject.activeSelf != visible) card.gameObject.SetActive(visible);
                if (!visible) continue;
                card.color = Color.Lerp(new Color(1f, 0.76f, 0.27f), Color.white, flash);
                card.transform.localScale = Vector3.one * ((0.098f + 0.04f * flash) / card.sprite.bounds.size.y);
            }
        }

        public void Show(UnitInstance unit, AimDirection direction = AimDirection.Down)
        {
            current = unit;
            bool empress = unit != null && unit.Definition.Pattern == AttackPattern.RoyalSalvo;
            if (empress)
            {
                PrepareSalvoCards(unit.Definition);
                UpdateSalvoCards(0, -1);
            }
            else if (salvoCards != null)
                foreach (var card in salvoCards) card.gameObject.SetActive(false);

            if (unit == null)
            {
                art.enabled = false;
                HideMuzzles();
                ApplyCharge(direction, 0f, 1f);
                starLabel.text = string.Empty;

                // 나타나는 도중에 칸이 비면 재생을 끝내고 다 보이는 값(1)으로 되돌림
                // 다음에 들어오는 유닛이 반쯤 가려진 채 남지 않게 함
                if (appearStartedAt >= 0f)
                {
                    appearStartedAt = -1f;
                    SetArtValue(AppearProgressId, 1f);
                }

                StopPromote();
                return;
            }

            if (unit.Definition.HasArt == false)
            {
                Debug.LogWarning($"{unit.Definition.DisplayName}에 4방향 아트가 없음");
            }

            // 랭크 없는 유닛(특수·조합 전용)은 랭크 대신 홀로그램 별 하나를 보여줌
            holoStar = unit.HasStars == false;
            starLabel.text = holoStar ? HoloStar : unit.GradeLabel;
            starLabel.enableVertexGradient = holoStar;
            starLabel.color = holoStar ? Color.white : starBaseColor;
            ApplyHoloStar();
            art.enabled = true;
            art.sprite = unit.Definition.ArtFor(direction);
            FitArtToCell();
            ApplyArtTransform(0f);

            // ★3 또는 랭크 없는 유닛이면 Rim 연출을 켜고 아니면 끔
            SetArtValue(RimAmountId, unit.CanPromote ? 0f : 1f);
        }

        // 슬롯에 있는 유닛의 조준 방향과 발사 반동 갱신 (BoardScreen.UpdateSlotArt가 매 프레임 호출)
        // charge는 발사 전 예열 진행도 (0이면 예열 없음, 1이면 쏘기 직전)
        public void SetAim(AimDirection direction, float secondsSinceShot, float attacksPerSecond, int shotCount, float charge = 0f)
        {
            if (current == null)
            {
                return;
            }

            if (current.Definition.Pattern == AttackPattern.RoyalSalvo)
                UpdateSalvoCards(shotCount, secondsSinceShot);
            art.sprite = current.Definition.ArtFor(direction);
            FitArtToCell();

            float punch = 0f;

            if (secondsSinceShot >= 0f && attacksPerSecond > 0f)
            {
                // 체크레이즈는 저격총 한 발이 무겁게 보이도록 반동을 더 크고 길게 줌
                bool sniper = current.Definition.Id == ShotEffects.CheckRaiseId;
                float duration = Mathf.Min(sniper ? 0.24f : current.Definition.StraightPierce ? 0.16f : RecoilMaxSeconds, RecoilIntervalRatio / attacksPerSecond);

                if (secondsSinceShot < duration)
                {
                    // 쏘는 순간 커졌다가 원래 크기로 되돌아옴
                    float remain = 1f - (secondsSinceShot / duration);
                    punch = (sniper ? 0.14f : current.Definition.StraightPierce ? 0.10f : RecoilAmount) * remain * remain;
                }
            }

            // ApplyArtTransform은 호흡 상수와 반동(punch)을 반영해
            // 아트 scale을 계산하고 그 때 쓴 scale을 반환함
            float artScale = ApplyArtTransform(punch);
            // 반동으로 커진 만큼 muzzle 이펙트도 밀어줌
            ApplyMuzzle(direction, secondsSinceShot, shotCount, artScale / artFitScale);
            ApplyCharge(direction, charge, artScale / artFitScale);
            ApplySweep();
            ApplyAppear();
            ApplyPromote();
            ApplyHoloStar();
        }

        // 홀로그램 별의 네 모서리 색을 지금 시각에 맞춰 바꿈 (Show와 SetAim에서 호출)
        void ApplyHoloStar()
        {
            if (holoStar == false)
            {
                return;
            }

            float hue = Time.time * HoloCyclesPerSecond;
            starLabel.colorGradient = new VertexGradient(
                HoloColor(hue), HoloColor(hue + 0.15f), HoloColor(hue + 0.35f), HoloColor(hue + 0.5f));
        }

        static Color HoloColor(float hue) => Color.HSVToRGB(Mathf.Repeat(hue, 1f), HoloSaturation, 1f);

        // 배치·교체로 이 칸에 새 유닛이 들어왔을 때 BoardScreen이 호출하여 Appear 연출을 시작
        // 첫 프레임에 다 보였다가 사라지지 않게 바로 0을 넣음
        public void PlayAppear()
        {
            appearStartedAt = Time.time;
            SetArtValue(AppearProgressId, 0f);
        }

        // Appear 진행도(0 -> 1)를 셰이더에 넣음 (SetAim에서 매 프레임 호출)
        // 재생 중이 아니면 블록을 건드리지 않음
        void ApplyAppear()
        {
            if (appearStartedAt < 0f)
            {
                return;
            }

            float progress = (Time.time - appearStartedAt) / AppearSeconds;

            // 다 나타나면 1(효과 없음)로 고정하고 재생을 끝냄
            if (progress >= 1f)
            {
                progress = 1f;
                appearStartedAt = -1f;
            }

            SetArtValue(AppearProgressId, progress);
        }

        // 머지·승급으로 이 칸의 유닛이 강해졌을 때 BoardScreen이 호출하여 Sweep 연출을 시작
        public void PlaySweep()
        {
            sweepStartedAt = Time.time;
        }

        // 머지로 랭크가 오른 순간 BoardScreen이 호출하여 승급 연출을 시작 (Sweep과 함께 재생)
        // 아트가 크게 튀고, 뒤로 빛 고리가 퍼지고, 승급 문구가 떠오르고, 별 표시가 커졌다 돌아옴
        public void PlayPromote(UnitInstance unit)
        {
            bool max = unit.Star >= UnitDefinition.MaxStar;
            promoteColor = max ? PromoteMaxColor : PromoteColor;
            promoteSize = max ? PromoteMaxSize : 1f;
            promoteText.text = Loc.F("slot.promote", unit.GradeLabel);
            promoteText.gameObject.SetActive(true);
            promoteRing.enabled = true;
            promoteStartedAt = Time.time;
            ApplyPromote();
        }

        // 승급 연출 진행 (SetAim에서 매 프레임 호출, 아트 튀기는 ApplyArtTransform이 PromotePop으로 반영)
        void ApplyPromote()
        {
            if (promoteStartedAt < 0f)
            {
                return;
            }

            float elapsed = Time.time - promoteStartedAt;

            if (elapsed >= PromoteSeconds)
            {
                StopPromote();
                return;
            }

            // 빛 고리 - PromoteRingSeconds 동안 커지며 흐려짐
            float ringT = Mathf.Clamp01(elapsed / PromoteRingSeconds);
            float ringEase = 1f - (1f - ringT) * (1f - ringT);
            float ringScale = Mathf.Lerp(PromoteRingFrom, PromoteRingTo, ringEase) * promoteSize;
            promoteRing.transform.localScale = new Vector3(ringScale, ringScale, 1f);
            promoteRing.color = new Color(promoteColor.r, promoteColor.g, promoteColor.b, 1f - ringT);

            // 승급 문구 - 위로 떠오르고 끝에서 흐려짐
            float t = elapsed / PromoteSeconds;
            float fade = 1f - Mathf.Clamp01((t - PromoteTextFadeStart) / (1f - PromoteTextFadeStart));
            promoteText.transform.localPosition = new Vector3(0f, PromoteTextY + PromoteTextRise * (1f - (1f - t) * (1f - t)), 0f);
            promoteText.color = new Color(promoteColor.r, promoteColor.g, promoteColor.b, fade);
            float textScale = promoteSize * (1f + 0.3f * PromotePop(elapsed));
            promoteText.transform.localScale = new Vector3(textScale, textScale, 1f);

            // 별 표시 - 아트와 같이 커졌다 돌아옴
            float starScale = 1f + PromoteStarPop * PromotePop(elapsed);
            starLabel.transform.localScale = new Vector3(starScale, starScale, 1f);
        }

        // 시작 후 PromotePopSeconds 동안 0 -> 1 -> 0으로 오르내리는 튀기 세기 (재생 중이 아니면 0)
        float PromotePop(float elapsed)
        {
            if (promoteStartedAt < 0f || elapsed >= PromotePopSeconds)
            {
                return 0f;
            }

            return Mathf.Sin(Mathf.PI * elapsed / PromotePopSeconds);
        }

        // 승급 연출을 끝내고 빛 고리·문구를 숨기며 별 표시 크기를 되돌림
        void StopPromote()
        {
            if (promoteRing == null)
            {
                return;
            }

            promoteStartedAt = -1f;
            promoteRing.enabled = false;
            promoteText.gameObject.SetActive(false);
            starLabel.transform.localScale = Vector3.one;
        }

        // Sweep 진행도(0 -> 1)를 셰이더에 넣음 (SetAim에서 매 프레임 호출)
        // 재생 중이 아니면 블록을 건드리지 않음
        void ApplySweep()
        {
            if (sweepStartedAt < 0f)
            {
                return;
            }

            float progress = (Time.time - sweepStartedAt) / SweepSeconds;

            // 다 지나가면 0으로 되돌려 효과를 끄고 재생을 끝냄
            if (progress >= 1f)
            {
                progress = 0f;
                sweepStartedAt = -1f;
            }

            SetArtValue(SweepProgressId, progress);
        }

        // 이 칸의 아트에만 셰이더 값 하나를 넣음 (Sweep 연출 진행도 / Rim 연출 세기 / Appear 연출 진행도)
        void SetArtValue(int propertyId, float value)
        {
            // SetPropertyBlock은 렌더러의 블록을 통째로 바꾸므로
            // 이 렌더러에만 따로 넣어 둔 셰이더 값을 먼저 읽어 와 이 값만 바꿔 다시 넣음
            art.GetPropertyBlock(artBlock);
            artBlock.SetFloat(propertyId, value);
            art.SetPropertyBlock(artBlock);
        }

        void ApplyMuzzle(AimDirection direction, float secondsSinceShot, int shotCount, float artGrowth)
        {
            if (secondsSinceShot < 0f || secondsSinceShot >= MuzzleSeconds)
            {
                HideMuzzles();
                return;
            }

            UnitDefinition definition = current.Definition;
            Vector2[] muzzles = definition.MuzzlesFor(direction);

            // 소버린은 ShotEffects가 전용 총구 화염을 그리므로 공용 화염을 겹쳐 그리지 않음
            if (muzzles == null || muzzles.Length == 0 || definition.Id == RoyalId)
            {
                HideMuzzles();
                return;
            }

            float t = secondsSinceShot / MuzzleSeconds;

            // 등 뒤로 쏘면 몸에 가려야 하므로 order를 낮게, 나머지는 몸 앞에 나와야 하므로 높게
            int order = direction == AimDirection.Up ? 2 : 8;

            // 유닛 전용 이펙트가 없으면 공용 이펙트를 씀
            Sprite flash = definition.AttackEffect != null ? definition.AttackEffect : sharedMuzzleSprite;

            if (definition.MuzzlesFireTogether)
            {
                // 적을 여럿 동시에 때리는 유닛은 모든 총구에서 화염이 함께 나옴
                for (int i = 0; i < muzzles.Length; i++)
                {
                    DrawMuzzleFlash(MuzzleAt(i), flash, Recoiled(Aimed(muzzles[i], direction), artGrowth), order, t);
                }

                HideMuzzlesFrom(muzzles.Length);
                return;
            }

            // 총구 하나씩 번갈아 쏨 (어느 총구인지는 CombatContext가 센 발사 횟수로 정함)
            // 이펙트가 보이는 0.06초 동안은 같은 총구로 유지되고 발사마다 바뀜
            int pick = definition.MuzzleRandomOrder
                ? Scatter(shotCount) % muzzles.Length
                : shotCount % muzzles.Length;

            DrawMuzzleFlash(MuzzleAt(0), flash, Recoiled(Aimed(muzzles[pick], direction), artGrowth), order, t);
            HideMuzzlesFrom(1);
        }

        // 발사 전 총구에 모이는 빛 - 넓게 퍼진 고리가 총구로 줄어들며 밝아짐
        void ApplyCharge(AimDirection direction, float charge, float artGrowth)
        {
            Vector2[] muzzles = charge > 0f ? current.Definition.MuzzlesFor(direction) : null;

            if (muzzles == null || muzzles.Length == 0)
            {
                if (chargeGlow != null)
                {
                    chargeGlow.enabled = false;
                }

                return;
            }

            if (chargeGlow == null)
            {
                GameObject glow = new GameObject("ChargeGlow", typeof(SpriteRenderer));
                glow.transform.SetParent(transform, false);
                chargeGlow = glow.GetComponent<SpriteRenderer>();
                chargeGlow.sprite = PromoteRingSprite();
                chargeGlow.sortingLayerID = art.sortingLayerID;
            }

            Vector2 position = Recoiled(Aimed(muzzles[0], direction), artGrowth);
            chargeGlow.enabled = true;
            chargeGlow.sortingOrder = direction == AimDirection.Up ? 2 : 8;
            chargeGlow.transform.localPosition = new Vector3(position.x, position.y, 0f);

            float scale = Mathf.Lerp(ChargeScaleFrom, ChargeScaleTo, charge);
            chargeGlow.transform.localScale = new Vector3(scale, scale, 1f);
            chargeGlow.color = DisplayPreferences.EffectColor(new Color(ChargeColor.r, ChargeColor.g, ChargeColor.b, charge * charge));
        }

        // 측면은 좌우를 대칭으로 묶으므로 왼쪽을 볼 때만 x를 뒤집음
        static Vector2 Aimed(Vector2 muzzle, AimDirection direction)
        {
            return direction == AimDirection.Left ? new Vector2(-muzzle.x, muzzle.y) : muzzle;
        }

        // 발사 횟수를 해시해 총구를 무작위처럼 고름
        // 2654435761은 Knuth 곱셈 해시 상수, 연속된 발사 횟수도 고르게 흩어지게 함
        // 프레임 기준으로 고르면 화염 이펙트가 보이는 동안 총구가 바뀌므로 발사 횟수 기준으로 고름
        static int Scatter(int shotCount)
        {
            uint h = (uint)shotCount * 2654435761u;
            h ^= h >> 15;
            return (int)(h & 0x7fffffff);
        }

        // 반동으로 커진 아트에 맞춰 화염 위치를 밀어 줌
        static Vector2 Recoiled(Vector2 muzzleOffset, float artGrowth)
        {
            return new Vector2(muzzleOffset.x * artGrowth,
                               ArtBottomY + (muzzleOffset.y - ArtBottomY) * artGrowth);
        }

        // 총구 화염 이펙트 그리기 (renderer를 켜고 스프라이트, 위치, 크기, 투명도 조정)
        static void DrawMuzzleFlash(SpriteRenderer renderer, Sprite flash, Vector2 offset, int sortingOrder, float t)
        {
            renderer.enabled = true;
            renderer.sprite = flash;
            renderer.sortingOrder = sortingOrder;
            renderer.transform.localPosition = new Vector3(offset.x, offset.y, 0f);

            float scale = MuzzleScale * (0.7f + 0.5f * t);
            renderer.transform.localScale = new Vector3(scale, scale, 1f);

            Color c = renderer.color;
            c.a = 1f - t * t;
            renderer.color = DisplayPreferences.EffectColor(c);
        }

        void HideMuzzles()
        {
            HideMuzzlesFrom(0);
        }

        // muzzlePool에 있는 muzzle sprite를 from번째부터 끝까지 끔
        void HideMuzzlesFrom(int from)
        {
            if (from == 0)
            {
                muzzle.enabled = false;
            }

            for (int i = 1; i < muzzlePool.Count; i++)
            {
                if (i >= from)
                {
                    muzzlePool[i].enabled = false;
                }
            }
        }

        // muzzlePool을 index번째까지 채워서 반환 (모자라는 경우 씬의 muzzle을 복제해 채움)
        SpriteRenderer MuzzleAt(int index)
        {
            if (muzzlePool.Count == 0)
            {
                muzzlePool.Add(muzzle);
            }

            while (muzzlePool.Count <= index)
            {
                SpriteRenderer clone = Instantiate(muzzle, muzzle.transform.parent);
                clone.name = muzzle.name + "_" + muzzlePool.Count;
                muzzlePool.Add(clone);
            }

            return muzzlePool[index];
        }

        // 아트 스프라이트가 타일 슬롯을 넘지 않도록 폭에 맞춰 기준 배율을 낮춤
        // 스프라이트가 바뀔 때(Show·SetAim)마다 호출 (타일 슬롯을 안넘으면 ArtScale 그대로)
        void FitArtToCell()
        {
            if (art.sprite == null)
            {
                artFitScale = ArtScale;
                return;
            }

            float spriteWidth = art.sprite.rect.width / art.sprite.pixelsPerUnit;
            artFitScale = Mathf.Min(ArtScale, ArtMaxWidth / spriteWidth);
        }

        // 호흡과 반동을 합친 크기로 아트를 키우고, 그때 쓴 스케일을 반환
        // 화염이 총구에 붙어있게 하기 위해서는 아트가 커진 배율(반환값 / artFitScale)만큼 화염도 밀어야 함
        float ApplyArtTransform(float punch)
        {
            // 호흡 상수를 time에 따라 Sin으로 흔들어서 아트가 살짝 커졌다 작아졌다 하도록 함
            float breath = Mathf.Sin(Time.time * BreathSpeed) * BreathAmount;

            // 승급 순간에는 아트가 크게 튀었다 돌아옴
            float promote = PromotePunch * promoteSize * PromotePop(Time.time - promoteStartedAt);

            // 호흡과 반동(punch)·승급 튀기를 합쳐서 스케일을 계산 (계수를 합쳐서 아트를 그만큼 키움)
            float scale = artFitScale * (1f + punch + breath + promote);
            art.transform.localPosition = new Vector3(0f, ArtBottomY, 0f);
            art.transform.localScale = new Vector3(scale, scale, 1f);

            return scale;
        }

        // 테두리 이미지를 한 번만 읽어 둠
        // BoardScreen이 이 칸의 Awake보다 먼저 SetHighlight를 부를 수 있어 양쪽에서 부름
        // (늦게 읽으면 빈 테두리가 배치 안내 테두리로 굳어 일부 칸만 강조가 사라졌음)
        void LoadFrames()
        {
            if (placeFrame == null)
            {
                placeFrame = highlight.sprite;
            }
            if (selectedFrame == null)
            {
                selectedFrame = Resources.Load<Sprite>("Ivory/Selected");
                mergeFrame = Resources.Load<Sprite>("Ivory/Merge");
                combineFrame = Resources.Load<Sprite>("Ivory/Combine");
                goalFrame = Resources.Load<Sprite>("Ivory/Goal");
            }
        }

        // 칸 상태에 맞는 테두리 이미지를 골라 켬 (깜빡임을 받은 칸은 Update에서 깜빡임)
        public void SetHighlight(bool on, bool selected, Pulse kind = Pulse.None)
        {
            LoadFrames();
            highlight.enabled = on || goalMaterial;
            pulse = on && selected == false ? kind : Pulse.None;
            // 고른 칸 > 합치기 > 조합 > 목표 재료 > 배치 안내 순으로 테두리를 고름
            highlight.sprite = selected ? selectedFrame
                : pulse == Pulse.Merge ? mergeFrame
                : pulse == Pulse.Combine ? combineFrame
                : goalMaterial ? goalFrame : placeFrame;
            highlight.color = highlight.sprite == placeFrame ? new Color(1f, 1f, 1f, PlaceFrameAlpha) : Color.white;
        }

        // 누를 수 없는 칸은 hitbox를 꺼서 Physics2D 검사에서 아예 빠지게 함
        public void SetInteractable(bool interactable)
        {
            hitbox.enabled = interactable;
        }
    }
}
