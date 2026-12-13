using System;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * TutorialBlocker
     *
     * 튜토리얼에서 지금 누를 곳 밖의 터치를 막는 투명한 판 (그리는 것은 없고 입력만 받음)
     * Passes가 true를 돌려주는 화면 좌표는 통과시켜 아래 UI·보드가 받음
     * 보드 칸은 UI가 아니라 BoardScreen이 "UI 위를 눌렀는지"로 거르므로, 막은 곳의 보드 터치도 무시됨
     */
    public sealed class TutorialBlocker : Graphic, ICanvasRaycastFilter
    {
        // 통과시킬 화면 좌표인지 (null이면 모두 막음)
        public Func<Vector2, bool> Passes { get; set; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            return Passes == null || Passes(screenPoint) == false;
        }
    }
}
