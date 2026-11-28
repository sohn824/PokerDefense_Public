using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * SummonLayoutFitter
     *
     * 1000×1500으로 배치한 컷인을 부모 영역에 맞춰 확대·축소하는 클래스
     * 가로·세로 중 더 작은 배율을 써서 원화와 이름이 영역 밖으로 나가지 않게 함
     */
    public sealed class SummonLayoutFitter : MonoBehaviour
    {
        void LateUpdate()
        {
            RectTransform parent = (RectTransform)transform.parent;
            float scale = Mathf.Min(parent.rect.width / 1000f, parent.rect.height / 1500f);
            transform.localScale = Vector3.one * scale;
        }
    }
}
