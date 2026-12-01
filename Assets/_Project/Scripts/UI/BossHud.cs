using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * BossHud
     *
     * 보스가 나오면 이름 배너를 잠깐 띄우는 클래스 (보스 체력 바는 CombatScreen이 보스 머리 위에 그림)
     * 보스 종류마다 전투당 한 번만 띄우고, 그 웨이브에 같은 보스가 여럿이면 수를 함께 보여줌 (예: BEHEMOTH ×6)
     * 배너가 떠 있는 동안 다른 종류가 나오면 배너가 끝난 뒤 이어서 띄움
     */
    public sealed class BossHud : MonoBehaviour
    {
        // 배너 연출 시간 - 나타남, 머묾, 사라짐
        const float BannerInSeconds = 0.2f;
        const float BannerHoldSeconds = 1.1f;
        const float BannerOutSeconds = 0.35f;
        const float BannerStartScale = 1.25f;

        [SerializeField] CombatController combat;

        [Header("등장 배너")]
        [SerializeField] CanvasGroup banner;
        [SerializeField] TMP_Text bannerWave;
        [SerializeField] TMP_Text bannerName;

        // 이번 전투에서 배너를 띄운 보스 종류 (새 전투마다 비움)
        readonly HashSet<EnemyDefinition> announced = new HashSet<EnemyDefinition>();

        float bannerAge = float.PositiveInfinity;

        void Awake()
        {
            combat.CombatStarted += OnCombatStarted;
            banner.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            combat.CombatStarted -= OnCombatStarted;
        }

        void OnCombatStarted(CombatContext context)
        {
            announced.Clear();
            bannerAge = float.PositiveInfinity;
            banner.gameObject.SetActive(false);
        }

        void Update()
        {
            CombatContext context = combat.LatestCombatContext;

            if (context != null && combat.IsFighting && banner.gameObject.activeSelf == false)
            {
                AnnounceNewBoss(context);
            }

            TickBanner();
        }

        // 아직 알리지 않은 종류의 보스가 보이면 배너를 띄움
        void AnnounceNewBoss(CombatContext context)
        {
            IReadOnlyList<EnemyInstance> enemies = context.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyDefinition definition = enemies[i].Definition;
                if (enemies[i].IsAlive == false || definition.Type != EnemyType.Boss || announced.Add(definition) == false)
                {
                    continue;
                }

                int count = CountInWave(context.Wave, definition);
                bannerWave.text = $"WAVE {combat.Stage.WaveIndex + 1}";
                bannerName.text = count > 1
                    ? $"{definition.DisplayName.ToUpperInvariant()} ×{count}"
                    : definition.DisplayName.ToUpperInvariant();
                bannerAge = 0f;
                banner.gameObject.SetActive(true);
                return;
            }
        }

        // 그 웨이브에 나오는 같은 보스의 수
        static int CountInWave(WaveDefinition wave, EnemyDefinition definition)
        {
            int count = 0;
            IReadOnlyList<WaveDefinition.SpawnEntry> entries = wave.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].enemy == definition)
                {
                    count += entries[i].count;
                }
            }
            return count;
        }

        // 배너 - 크게 시작해 제자리로 줄며 나타나고, 잠깐 머문 뒤 옅어짐 (일시정지 중에는 멈춤)
        void TickBanner()
        {
            if (banner.gameObject.activeSelf == false)
            {
                return;
            }

            bannerAge += Time.deltaTime;
            float total = BannerInSeconds + BannerHoldSeconds + BannerOutSeconds;
            if (bannerAge >= total)
            {
                banner.gameObject.SetActive(false);
                return;
            }

            float appear = Mathf.Clamp01(bannerAge / BannerInSeconds);
            float fade = Mathf.Clamp01((bannerAge - BannerInSeconds - BannerHoldSeconds) / BannerOutSeconds);
            banner.alpha = appear * (1f - fade);
            float scale = Mathf.Lerp(BannerStartScale, 1f, 1f - (1f - appear) * (1f - appear));
            banner.transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
