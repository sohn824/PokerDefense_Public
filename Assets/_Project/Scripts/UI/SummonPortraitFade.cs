using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * SummonPortraitFade
     *
     * 소환 원화의 아래쪽을 투명하게 흐리는 메시 효과
     * 원화가 이미지 끝에서 잘려 있어도 잘린 경계가 보이지 않게 함
     * Image가 만든 사각형 하나를 흐려지는 여러 칸과 그 위 한 칸으로 나눔
     * 아래로 갈수록 정점 알파를 줄임
     */
    [RequireComponent(typeof(Image))]
    public sealed class SummonPortraitFade : BaseMeshEffect
    {
        // 흐려지는 구간을 나누는 칸 수 (칸이 많을수록 곡선이 매끄러움)
        const int Bands = 6;

        // 알파 곡선 지수 - 선형 색 공간에서 섞이면 직선으로 줄인 알파가 끝에서야 어두워 보여 곡선으로 줄임
        const float AlphaCurve = 2.2f;

        [Tooltip("원화 높이 중 아래에서부터 흐려지는 비율")]
        [SerializeField, Range(0.01f, 1f)] float fadeHeight = 0.35f;

        public override void ModifyMesh(VertexHelper vh)
        {
            // Simple 타입 Image의 사각형(정점 4개)만 다룸
            if (IsActive() == false || vh.currentVertCount != 4)
            {
                return;
            }

            // Image(Simple)의 정점 순서 - 0 왼쪽 아래, 1 왼쪽 위, 2 오른쪽 위, 3 오른쪽 아래
            UIVertex bottomLeft = default, topLeft = default, topRight = default, bottomRight = default;
            vh.PopulateUIVertex(ref bottomLeft, 0);
            vh.PopulateUIVertex(ref topLeft, 1);
            vh.PopulateUIVertex(ref topRight, 2);
            vh.PopulateUIVertex(ref bottomRight, 3);

            vh.Clear();

            // 아래에서부터 칸 경계마다 왼쪽·오른쪽 정점을 넣음 (k번째 경계 = 2k, 2k + 1)
            for (int k = 0; k <= Bands; k++)
            {
                float step = k / (float)Bands;
                byte alpha = (byte)Mathf.RoundToInt(Mathf.Pow(step, AlphaCurve) * 255f);
                vh.AddVert(Lerp(bottomLeft, topLeft, fadeHeight * step, alpha));
                vh.AddVert(Lerp(bottomRight, topRight, fadeHeight * step, alpha));
            }

            // 맨 위 두 정점 (원래 색 그대로)
            vh.AddVert(topLeft);
            vh.AddVert(topRight);

            // 위아래 경계 사이마다 사각형 하나 (삼각형 두 개)
            // 마지막 칸은 흐림이 끝난 높이부터 맨 위까지
            for (int k = 0; k <= Bands; k++)
            {
                int lower = k * 2;
                int upper = lower + 2;
                vh.AddTriangle(lower, upper, upper + 1);
                vh.AddTriangle(upper + 1, lower + 1, lower);
            }
        }

        // a(아래)에서 b(위)로 t만큼 간 정점 (위치·UV 보간, 색은 a를 쓰고 알파만 바꿈)
        static UIVertex Lerp(UIVertex a, UIVertex b, float t, byte alpha)
        {
            UIVertex vertex = a;
            vertex.position = Vector3.Lerp(a.position, b.position, t);
            vertex.uv0 = Vector4.Lerp(a.uv0, b.uv0, t);
            vertex.color.a = (byte)(a.color.a * alpha / 255);
            return vertex;
        }
    }
}
