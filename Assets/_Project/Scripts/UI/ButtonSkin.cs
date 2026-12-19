using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace PokerDefense.UI
{
    /**
     * ButtonSkin
     *
     * 버튼 역할에 맞는 공통 배경색을 입히는 클래스
     * 비활성일 때는 배경만 어둡게 하고 라벨은 그대로 둠
     */
    [RequireComponent(typeof(Image))]
    public sealed class ButtonSkin : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public enum Role { Primary, Secondary, Danger }

        [SerializeField] Role role = Role.Secondary;

        // ArenaPanelGraphic (버튼 배경 프레임 클래스)
        // 있으면 Image는 투명한 클릭 영역으로 두고 이 프레임에 색을 입힘
        [SerializeField] ArenaPanelGraphic plate;

        Image image;
        Selectable selectable;
        bool lastOn;

        // 탭 모양 여부 - 씬에 미리 탭으로 맞춘 버튼(타이틀 아래 줄)도 실행 때 그대로 유지됨
        [SerializeField, HideInInspector] bool tab;
        [SerializeField, HideInInspector] bool selectedTab;

        public void StyleTab(bool selected)
        {
            tab = true;
            selectedTab = selected;
            plate.SetFinish(ArenaPanelGraphic.Finish.Tab);
            Apply();
        }

        public void StyleAction(bool primary)
        {
            role = primary ? Role.Primary : Role.Secondary;
            plate.SetFinish(ArenaPanelGraphic.Finish.Action);
            Apply();
        }
        bool pressed;

        public void SetPlate(ArenaPanelGraphic value)
        {
            plate = value;
            Apply();
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left)
            {
                pressed = true;
                Apply();
            }
        }

        public void OnPointerUp(PointerEventData e)
        {
            pressed = false;
            Apply();
        }

        public void OnPointerExit(PointerEventData e)
        {
            pressed = false;
            Apply();
        }

        void OnDisable()
        {
            pressed = false;
        }

        void Awake()
        {
            image = GetComponent<Image>();
            selectable = GetComponent<Selectable>();
            Apply();
        }

        void OnEnable()
        {
            pressed = false;
            Apply();
        }

        // interactable이 바뀔 때만 색을 다시 적용함
        void Update()
        {
            bool on = selectable == null || selectable.IsInteractable();

            if (on != lastOn)
            {
                Apply();
            }
        }

        void Apply()
        {
            if (image == null)
            {
                image = GetComponent<Image>();
            }

            if (selectable == null)
            {
                selectable = GetComponent<Selectable>();
            }

            lastOn = selectable == null || selectable.IsInteractable();

            if (lastOn == false)
            {
                pressed = false;
            }

            Color fill = lastOn ? RoleColor() : UiStyle.ButtonDisabled;
            if (tab)
            {
                fill = selectedTab ? UiStyle.TableButtonPrimary : UiStyle.TabIdle;
            }
            // 상단 HUD 버튼과 아래 행동 버튼은 테이블 전용 색을 씀
            bool tableButton = plate != null && plate.IsTableButton;
            if (plate != null && plate.IsHudButton && lastOn)
            {
                fill = plate.IsSpeedButton ? UiStyle.HudSpeedButton : UiStyle.HudButton;
            }
            if (tableButton)
            {
                fill = !lastOn ? UiStyle.TableButtonDisabled
                    : role == Role.Primary ? UiStyle.TableButtonPrimary
                    : UiStyle.TableButtonSecondary;
            }

            // 누르는 동안 살짝 밝게
            if (pressed && lastOn)
            {
                fill = Color.Lerp(fill, UiStyle.TextPrimary, 0.12f);
            }

            if (plate != null)
            {
                image.color = Color.clear;
                Color edge = lastOn == false
                    ? UiStyle.BorderMuted
                    : role == Role.Primary ? UiStyle.BorderPrimary : UiStyle.Border;
                if (plate.IsHudButton && lastOn)
                {
                    edge = UiStyle.HudButtonEdge;
                }
                if (tableButton)
                {
                    edge = lastOn ? UiStyle.TableButtonEdge : UiStyle.TableButtonEdgeMuted;
                }
                if (tab)
                {
                    edge = selectedTab ? UiStyle.TableButtonEdge : UiStyle.TabEdge;
                }
                plate.Configure(fill, edge, false);
            }
            else
            {
                image.color = fill;
            }
        }

        Color RoleColor()
        {
            switch (role)
            {
                case Role.Primary:
                    return UiStyle.ButtonPrimary;
                case Role.Danger:
                    return UiStyle.ButtonDanger;
                default:
                    return UiStyle.ButtonSecondary;
            }
        }
    }
}
