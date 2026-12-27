using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace PokerDefense.UI
{
    /**
     * ButtonSkin
     *
     * 버튼 역할에 맞는 공통 배경색을 입히는 클래스
     * 샴페인으로 채운 주 행동 버튼은 라벨을 어두운 글(Ink)로 바꾸고, 채움이 바뀌면 원래 라벨 색으로 되돌림
     * 비활성 버튼은 글자를 회색으로 표시함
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

        enum LabelTone { Original, Ink, Disabled }
        TMP_Text[] labels;
        Color[] labelColors;
        LabelTone labelTone;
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

        const float HudLabelMargin = 14f;

        void Awake()
        {
            image = GetComponent<Image>();
            selectable = GetComponent<Selectable>();
            // 상단 HUD 버튼은 폭이 좁아 긴 번역(일본어 등)은 테두리 안쪽 여백까지 두고 줄임
            if (plate != null && plate.IsHudButton)
            {
                foreach (TMP_Text label in GetComponentsInChildren<TMP_Text>(true))
                {
                    label.margin = new Vector4(HudLabelMargin, 0f, HudLabelMargin, 0f);
                    label.textWrappingMode = TextWrappingModes.NoWrap;
                    label.fontSizeMax = label.fontSize;
                    label.fontSizeMin = label.fontSize * 0.7f;
                    label.enableAutoSizing = true;
                }
            }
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
                fill = selectedTab ? UiStyle.TabSelected : UiStyle.TabIdle;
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

            // 샴페인 채움 위에는 밝은 글이 묻히므로 어두운 글로 바꿈 (누를 때 밝아지기 전 색으로 판단)
            bool champagne = lastOn && fill == UiStyle.Champagne;
            SetLabelTone(!lastOn ? LabelTone.Disabled : champagne ? LabelTone.Ink : LabelTone.Original);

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
                // 아래 행동 버튼은 주 행동만 금테, 보조는 어두운 테두리
                if (tableButton)
                {
                    edge = lastOn && role == Role.Primary ? UiStyle.TableButtonEdge : UiStyle.TableButtonEdgeMuted;
                }
                if (tab)
                {
                    edge = selectedTab ? UiStyle.TableButtonEdge : UiStyle.TabEdge;
                }
                plate.Configure(fill, edge, false, champagne);
            }
            else
            {
                image.color = fill;
            }
        }

        // 원래 글자색은 처음 바꿀 때만 기억함 (비활성과 샴페인을 오갈 때 바뀐 색을 원래 색으로 기억하지 않게)
        // 편집 화면에서는 바꾸지 않음 (씬에 저장되면 실행할 때 그 색을 원래 색으로 알게 됨)
        void SetLabelTone(LabelTone tone)
        {
            if (tone == labelTone || Application.isPlaying == false)
            {
                return;
            }
            labels ??= GetComponentsInChildren<TMP_Text>(true);
            labelColors ??= new Color[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                if (labelTone == LabelTone.Original)
                {
                    labelColors[i] = labels[i].color;
                }
                if (tone == LabelTone.Disabled)
                {
                    labels[i].color = UiStyle.TextDisabled;
                }
                else if (tone == LabelTone.Ink)
                {
                    // 둘째 줄부터는 보조 글이라 조금 옅게
                    labels[i].color = i == 0 ? UiStyle.Ink : new Color(UiStyle.Ink.r, UiStyle.Ink.g, UiStyle.Ink.b, 0.72f);
                }
                else
                {
                    labels[i].color = labelColors[i];
                }
            }
            labelTone = tone;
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
