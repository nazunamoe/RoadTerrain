using Unity.Mathematics;

namespace TerrainCore
{
    /// <summary>
    /// 교차로 기울임이 연결 도로를 따라 풀리는 가중치 계산(순수 계산).
    /// 도로 한 구간의 가장자리 곡선은 베지어 두 개라 길이 방향 점이 일곱이다:
    /// 0 시작 입구, 1·2 시작 쪽 절반의 제어점, 3 도로 가운데, 4·5 끝 쪽 절반의 제어점, 6 끝 입구.
    /// </summary>
    public static class TiltBlend
    {
        /// <summary>끝 입구의 점 번호.</summary>
        public const int kLast = 6;

        /// <summary>
        /// 기울인 교차로에서 센 점 번호(0 = 그 교차로의 입구)의 가중치. reach는 0~2.
        /// - 0~1: 입구 다음 점(1)만 reach만큼. 교차로 쪽 절반에서 풀린다.
        /// - 1~2: 가운데 너머의 점(2~4)이 reach − 1만큼 따라온다. 2면 도로 전체에 걸쳐 풀린다.
        /// 건너편 입구 쪽 두 점(5, 6)은 항상 0이라 건너편 교차로와 어긋나지 않는다.
        /// </summary>
        public static float Weight(int fromNode, float reach)
        {
            switch (fromNode)
            {
                case 0:
                    return 1f;
                case 1:
                    return math.saturate(reach);
                case 2:
                case 3:
                case 4:
                    return math.saturate(reach - 1f);
                default:
                    return 0f;
            }
        }

        /// <summary>가운데 점(2~4)처럼 양쪽 교차로가 함께 닿을 수 있는 점인지.</summary>
        public static bool Shared(int point) => point >= 2 && point <= 4;

        /// <summary>
        /// 두 가중치를 합쳐 원래 모양에서 기울임 쪽으로 옮겨 가는 비율(0~1). 한쪽만 있으면 그 가중치 그대로이고,
        /// 어느 한쪽이 1이면 1이다.
        /// </summary>
        public static float Coverage(float startWeight, float endWeight) => 1f - (1f - startWeight) * (1f - endWeight);

        /// <summary>
        /// 가운데 점의 폭 방향 높이 차(왼쪽 − 오른쪽). 양쪽 교차로의 평면이 원하는 차를 가중치로 평균하고,
        /// 원래 차에서 그 평균 쪽으로 <see cref="Coverage"/>만큼 옮긴다. 어느 쪽을 먼저 계산하느냐와 무관하다.
        /// </summary>
        public static float CrossDifference(float original, float startCross, float startWeight, float endCross, float endWeight)
        {
            float total = startWeight + endWeight;
            if (total <= 0f)
            {
                return original;
            }

            float average = (startCross * startWeight + endCross * endWeight) / total;
            return math.lerp(original, average, Coverage(startWeight, endWeight));
        }

        /// <summary>
        /// 옮기는 비율이 1이면 결과가 원래 높이에 의존하지 않는다. 그렇다면 같은 형상에 몇 번 써도 값이 같고,
        /// 아니면 게임이 새로 계산한 형상에만 써야 한다.
        /// </summary>
        public static bool Repeatable(float coverage) => coverage >= 0.999f;
    }
}
