using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * OptionDropdown
     *
     * 옵션 버튼 아래로 펼치는 선택 목록 (언어·음성이 같이 씀)
     * 항목은 받은 버튼을 복제해 만들고, 다른 버튼보다 위에 그리도록 오버레이 바로 아래에 둠
     * 항목 뒤에 바탕판을, 그 뒤에 빈 곳을 누르면 닫는 투명한 막을 깖
     * 위치는 캔버스 배율이 정해진 뒤 열 때마다 잼
     */
    public sealed class OptionDropdown
    {
        const float ItemHeight = 90f;
        const float ItemGap = 6f;
        const string SelectedColor = UiStyle.GoldHex;

        readonly RectTransform root;
        readonly RectTransform panel;
        readonly Button anchor;
        readonly Button template;
        readonly Action<int> picked;
        readonly Action toggled;
        readonly List<Button> items = new List<Button>();

        public bool IsOpen => root.gameObject.activeSelf;

        // picked - 고른 항목 번호를 받음 (목록은 먼저 닫힘)
        // toggled - 열리거나 닫힐 때 불림 (버튼 글자의 ▼·▲를 바꿀 때 씀)
        public OptionDropdown(string name, Transform overlay, Button anchor, Button template, Action<int> picked, Action toggled)
        {
            this.anchor = anchor;
            this.template = template;
            this.picked = picked;
            this.toggled = toggled;

            root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(overlay, false);
            Stretch(root);

            var blocker = new GameObject("Blocker", typeof(RectTransform), typeof(Image), typeof(Button));
            blocker.transform.SetParent(root, false);
            Stretch((RectTransform)blocker.transform);
            blocker.GetComponent<Image>().color = Color.clear;
            Button close = blocker.GetComponent<Button>();
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(Close);

            var background = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(root, false);
            background.GetComponent<Image>().color = UiStyle.TableBronze;
            panel = (RectTransform)background.transform;

            root.gameObject.SetActive(false);
        }

        // labels 순서대로 항목을 놓고 selected 번째를 금색으로 표시함
        public void Open(IReadOnlyList<string> labels, int selected)
        {
            while (items.Count < labels.Count)
            {
                int index = items.Count;
                Button item = UnityEngine.Object.Instantiate(template, root);
                item.name = "Item" + index;
                // 복제하면 씬에 저장된 클릭 연결까지 따라오므로 새로 만듦
                item.onClick = new Button.ButtonClickedEvent();
                item.onClick.AddListener(() =>
                {
                    Close();
                    picked(index);
                });
                item.GetComponentInChildren<TMP_Text>().fontSize = 34f;
                items.Add(item);
            }

            var anchorRect = (RectTransform)anchor.transform;
            Vector3 bottom = root.InverseTransformPoint(
                anchorRect.TransformPoint(new Vector3(anchorRect.rect.center.x, anchorRect.rect.yMin)));
            float width = anchorRect.rect.width;

            Place(panel, bottom, new Vector2(width + ItemGap * 2f, labels.Count * (ItemHeight + ItemGap) + ItemGap), 0f);
            for (int i = 0; i < items.Count; i++)
            {
                items[i].gameObject.SetActive(i < labels.Count);
                if (i >= labels.Count)
                {
                    continue;
                }
                Place((RectTransform)items[i].transform, bottom, new Vector2(width, ItemHeight), ItemGap + i * (ItemHeight + ItemGap));
                items[i].GetComponent<ButtonSkin>().StyleTab(i == selected);
                items[i].GetComponentInChildren<TMP_Text>().text = i == selected ? $"<color={SelectedColor}>{labels[i]}</color>" : labels[i];
            }

            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            toggled();
        }

        public void Close()
        {
            if (IsOpen == false)
            {
                return;
            }
            root.gameObject.SetActive(false);
            toggled();
        }

        // 위쪽 가운데를 기준점으로 bottom에서 down만큼 내려 놓음
        static void Place(RectTransform rect, Vector3 bottom, Vector2 size, float down)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(bottom.x, bottom.y - down);
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
