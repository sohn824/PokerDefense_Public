using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * GuidePulse
     *
     * 다음에 누를 버튼을 금색 테두리로 깜빡이고 살짝 키웠다 줄이는 클래스
     * Set으로 처음 켤 때 버튼에 붙고, 버튼 뒤에 조금 더 큰 금색 판을 만들어 둠
     * 크기를 직접 다루는 대상(손패 카드)은 scale을 꺼서 테두리만 깜빡임
     */
    public sealed class GuidePulse : MonoBehaviour
    {
        const float Speed = 5f;
        const float ScaleAmount = 0.04f;
        const float GlowPadding = 10f;
        const float GlowAlphaMin = 0.2f;

        CanvasGroup glow;
        Vector3 baseScale;
        bool on;
        bool scales = true;

        // 버튼의 깜빡임을 켜거나 끔 (끌 때 아직 붙지 않았으면 아무것도 하지 않음)
        // scale이 false면 크기는 건드리지 않고 테두리만 깜빡임
        public static void Set(Component target, bool value, bool scale = true)
        {
            GuidePulse pulse = target.GetComponent<GuidePulse>();

            if (pulse == null)
            {
                if (value == false)
                {
                    return;
                }

                pulse = target.gameObject.AddComponent<GuidePulse>();
                pulse.scales = scale;
            }

            pulse.SetOn(value);
        }

        void SetOn(bool value)
        {
            if (glow == null)
            {
                BuildGlow();
            }

            if (on == value)
            {
                return;
            }

            on = value;
            glow.gameObject.SetActive(value);
            if (scales)
            {
                transform.localScale = baseScale;
            }
        }

        // 버튼 뒤(첫 자식)에 버튼보다 GlowPadding만큼 큰 금색 판을 만듦
        void BuildGlow()
        {
            baseScale = transform.localScale;

            GameObject go = new GameObject("GuideGlow", typeof(RectTransform), typeof(CanvasRenderer));
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.SetAsFirstSibling();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = -Vector2.one * GlowPadding;
            rt.offsetMax = Vector2.one * GlowPadding;
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            go.AddComponent<ArenaPanelGraphic>().Configure(UiStyle.Accent, UiStyle.Accent, false);

            glow = go.AddComponent<CanvasGroup>();
            glow.interactable = false;
            glow.blocksRaycasts = false;
            go.SetActive(false);
        }

        // 일시정지 중에도 실제 시간으로 깜빡임
        void Update()
        {
            if (on == false)
            {
                return;
            }

            float wave = (Mathf.Sin(Time.unscaledTime * Speed) + 1f) * 0.5f;
            glow.alpha = Mathf.Lerp(GlowAlphaMin, 1f, wave);
            if (scales)
            {
                transform.localScale = baseScale * (1f + ScaleAmount * wave);
            }
        }
    }
}
