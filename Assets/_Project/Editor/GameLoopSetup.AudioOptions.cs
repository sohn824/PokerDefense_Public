using System;
using PokerDefense.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.Editor
{
    public static partial class GameLoopSetup
    {
        const float TrackHeight = 14f;   // 슬라이더 막대 두께
        const float KnobSize = 48f;      // 슬라이더 손잡이 지름

        // 오디오 옵션의 슬라이더 3개와 음소거 체크 상자만 다시 꾸미는 메뉴 (Game·Title 씬)
        // 오브젝트는 그대로 두고 안쪽 그림만 새로 만들므로 MenuScreen의 참조는 유지됨
        [MenuItem("Tools/Poker Defense/Update Audio Options UI")]
        public static void UpdateAudioOptionsUI()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            foreach (string name in new[] { "Title", "Game" })
            {
                UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(Scenes + name + ".unity");
                MenuScreen menu = UnityEngine.Object.FindAnyObjectByType<MenuScreen>(FindObjectsInactive.Include);
                SerializedObject so = new SerializedObject(menu);
                foreach (string field in new[] { "master", "music", "effects" })
                {
                    StyleSlider((UnityEngine.UI.Slider)so.FindProperty(field).objectReferenceValue);
                }
                StyleMute((Toggle)so.FindProperty("mute").objectReferenceValue);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        // 가는 막대 + 값만큼 채운 금색 막대 + 둥근 손잡이
        // 슬라이더 자체 Image는 투명하게 두고 줄 전체를 누를 수 있게 남김
        static void StyleSlider(UnityEngine.UI.Slider slider)
        {
            RectTransform rt = (RectTransform)slider.transform;
            ClearChildren(rt);
            rt.GetComponent<Image>().color = Color.clear;

            Image track = Rect("Track", rt, Vector2.zero, new Vector2(0f, TrackHeight)).gameObject.AddComponent<Image>();
            StretchX(track.rectTransform, 0f);
            track.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            track.type = Image.Type.Sliced;
            track.color = UiStyle.Border;
            track.raycastTarget = false;

            // 채운 막대는 손잡이 가운데까지 오도록 손잡이 반지름만큼 안쪽에서 시작해 왼쪽 끝으로 늘림
            RectTransform fillArea = Rect("FillArea", rt, Vector2.zero, new Vector2(0f, TrackHeight));
            StretchX(fillArea, KnobSize * 0.5f);
            Image fill = Rect("Fill", fillArea, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            fill.sprite = track.sprite;
            fill.type = Image.Type.Sliced;
            fill.color = UiStyle.Accent;
            fill.raycastTarget = false;
            fill.rectTransform.offsetMin = new Vector2(-KnobSize * 0.5f, 0f);
            fill.rectTransform.offsetMax = Vector2.zero;

            RectTransform area = Rect("HandleArea", rt, Vector2.zero, Vector2.zero);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(KnobSize * 0.5f, 0f);
            area.offsetMax = new Vector2(-KnobSize * 0.5f, 0f);
            Image handle = Rect("Handle", area, Vector2.zero, new Vector2(KnobSize, KnobSize - rt.sizeDelta.y)).gameObject.AddComponent<Image>();
            handle.sprite = BuiltinSprite("UI/Skin/Knob.psd");
            handle.color = UiStyle.Accent;

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            EditorUtility.SetDirty(slider);
        }

        // 테두리가 보이는 체크 상자 + 켜면 금색 사각형 표시
        static void StyleMute(Toggle toggle)
        {
            Transform oldBox = toggle.transform.Find("Box");
            if (oldBox != null)
            {
                UnityEngine.Object.DestroyImmediate(oldBox.gameObject);
            }
            Image box = Rect("Box", toggle.transform, new Vector2(-270f, 0f), new Vector2(65f, 65f)).gameObject.AddComponent<Image>();
            box.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            box.type = Image.Type.Sliced;
            box.color = UiStyle.Border;
            Image inner = Rect("Inner", box.transform, Vector2.zero, new Vector2(53f, 53f)).gameObject.AddComponent<Image>();
            inner.sprite = box.sprite;
            inner.type = Image.Type.Sliced;
            inner.color = UiStyle.ButtonSecondary;
            inner.raycastTarget = false;
            // 기본 체크 표시 그림은 어두운 회색이라 금색으로 칠해도 어둡게 보이므로 채운 사각형을 씀
            Image mark = Rect("Mark", box.transform, Vector2.zero, new Vector2(37f, 37f)).gameObject.AddComponent<Image>();
            mark.sprite = box.sprite;
            mark.type = Image.Type.Sliced;
            mark.color = UiStyle.Accent;
            mark.raycastTarget = false;
            box.transform.SetAsFirstSibling();
            toggle.targetGraphic = box;
            toggle.graphic = mark;
            EditorUtility.SetDirty(toggle);
        }

        // 가로로 부모 폭을 채우고(양쪽 inset만큼 안쪽), 세로는 가운데에 고정
        static void StretchX(RectTransform rt, float inset)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.offsetMin = new Vector2(inset, -TrackHeight * 0.5f);
            rt.offsetMax = new Vector2(-inset, TrackHeight * 0.5f);
        }

        static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
            }
        }

        static Sprite BuiltinSprite(string path) => AssetDatabase.GetBuiltinExtraResource<Sprite>(path);
    }
}
