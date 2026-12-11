using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * HoldButton
     *
     * 버튼을 HoldSeconds 동안 누르고 있으면 Held를 호출하는 클래스
     * 누르는 동안 버튼이 왼쪽부터 차오르고, 손을 떼거나 버튼 밖으로 나가면 취소
     * 꺼 두면(enabled = false) 평범한 버튼처럼 동작
     */
    public sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        const float HoldSeconds = 0.6f;
        static readonly Color FillColor = new Color(1f, 1f, 1f, 0.22f);

        // 끝까지 눌렀을 때 발생
        public event Action Held;

        Selectable selectable;
        RectTransform fill;
        bool holding;
        float heldFor;

        // label 바로 뒤에 차오르는 막대를 만듦 (처음 한 번 호출)
        public void Build(Transform label)
        {
            selectable = GetComponent<Selectable>();

            GameObject go = new GameObject("HoldFill", typeof(RectTransform), typeof(Image));
            fill = (RectTransform)go.transform;
            fill.SetParent(transform, false);

            // 레이아웃 그룹이 있어도 버튼 전체를 덮게 함
            go.AddComponent<LayoutElement>().ignoreLayout = true;

            if (label.parent == transform)
            {
                fill.SetSiblingIndex(label.GetSiblingIndex());
            }

            Image image = go.GetComponent<Image>();
            image.color = FillColor;
            image.raycastTarget = false;
            Stop();
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && selectable.IsInteractable())
            {
                holding = true;
                heldFor = 0f;
            }
        }

        public void OnPointerUp(PointerEventData e) => Stop();
        public void OnPointerExit(PointerEventData e) => Stop();

        // 배속·전투와 무관하게 실제 시간으로 잼
        void Update()
        {
            if (holding == false)
            {
                return;
            }

            heldFor += Time.unscaledDeltaTime;

            if (heldFor >= HoldSeconds)
            {
                Stop();
                Held?.Invoke();
                return;
            }

            ShowProgress(heldFor / HoldSeconds);
        }

        void OnDisable() => Stop();

        void Stop()
        {
            holding = false;
            ShowProgress(0f);
        }

        void ShowProgress(float ratio)
        {
            if (fill == null)
            {
                return;
            }

            fill.gameObject.SetActive(ratio > 0f);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(ratio, 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }
    }
}
