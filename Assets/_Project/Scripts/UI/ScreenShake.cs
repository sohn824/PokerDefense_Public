using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * ScreenShake
     *
     * 보스 등장·보스 처치·라이프 감소 때 카메라를 잠깐 흔드는 클래스 (CombatScreen이 만들고 매 프레임 Tick 호출)
     * 카메라만 흔들어 화면 UI(Overlay 캔버스)는 움직이지 않음
     * 약한 흔들림은 위아래로만, 큰 사건은 좌우까지 섞어 세기와 함께 모양도 구분함
     * 여러 번 겹쳐 불리면 더 센 흔들림을 따름
     */
    public sealed class ScreenShake
    {
        // 흔들림이 위치를 바꾸는 빠르기 (Perlin 노이즈를 따라가는 속도)
        const float Frequency = 30f;

        readonly Transform target;
        readonly Vector3 basePosition;

        float amplitude;
        float duration;
        float remaining;

        // 지금 흔들림을 위아래로만 줄지 여부
        bool verticalOnly;

        public ScreenShake(Transform target)
        {
            this.target = target;
            basePosition = target != null ? target.localPosition : Vector3.zero;
        }

        // amplitude(월드 단위)만큼 seconds초 동안 흔듦 (진행 중인 흔들림보다 약하면 무시)
        // 자주 나오는 약한 흔들림은 verticalOnly로 위아래로만 흔듦
        public void Add(float amplitude, float seconds, bool verticalOnly = false)
        {
            if (!DisplayPreferences.ShakeEnabled)
            {
                return;
            }

            float current = remaining > 0f ? this.amplitude * remaining / duration : 0f;
            if (amplitude < current)
            {
                return;
            }

            this.amplitude = amplitude;
            duration = seconds;
            remaining = seconds;
            this.verticalOnly = verticalOnly;
        }

        // 남은 시간에 비례해 약해지며 흔들리고, 끝나면 제자리로 돌림 (일시정지 중에는 멈춤)
        public void Tick()
        {
            if (target == null || remaining <= 0f)
            {
                return;
            }

            if (!DisplayPreferences.ShakeEnabled)
            {
                Stop();
                return;
            }

            remaining -= Time.deltaTime;
            if (remaining <= 0f)
            {
                target.localPosition = basePosition;
                return;
            }

            float strength = amplitude * remaining / duration;
            float t = Time.time * Frequency;
            float x = verticalOnly ? 0f : Mathf.PerlinNoise(t, 0.3f) - 0.5f;
            Vector3 offset = new Vector3(x, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * strength);
            target.localPosition = basePosition + offset;
        }

        // 흔들림을 멈추고 제자리로 돌림
        public void Stop()
        {
            remaining = 0f;
            if (target != null)
            {
                target.localPosition = basePosition;
            }
        }
    }
}
