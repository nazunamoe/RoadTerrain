using Unity.Mathematics;

namespace TerrainCore
{
    /// <summary>지형 한 곳에 맞춘 평면: h = Height + dot(Gradient, xz - center).</summary>
    public struct GroundPlane
    {
        /// <summary>중심에서의 평면 높이(m).</summary>
        public float Height;
        /// <summary>xz 방향 기울기(m/m). 오르막 방향을 가리킨다.</summary>
        public float2 Gradient;
        /// <summary>평면과 지형의 가장 큰 높이 차(m). 지형이 평면에서 얼마나 벗어나는지.</summary>
        public float MaxResidual;
        /// <summary>계산에 쓴 텍셀 수.</summary>
        public int Samples;
    }

    public static class PlaneFit
    {
        /// <summary>
        /// 텍셀 영역 data(행 우선, 폭 w) 가운데 center에서 radius 안쪽의 높이에 최소제곱 평면을 맞춘다.
        /// 표본이 모자라거나 한 줄로 몰려 있으면 false.
        /// </summary>
        public static bool TryFit(in HeightFrame frame, int x0, int y0, int w, int h, ushort[] data, float2 center, float radius, out GroundPlane plane)
        {
            plane = default;
            int n = 0;
            double sx = 0, sz = 0, sy = 0, sxx = 0, sxz = 0, szz = 0, sxy = 0, szy = 0;
            for (int ty = 0; ty < h; ty++)
            {
                for (int tx = 0; tx < w; tx++)
                {
                    float2 d = frame.TexelCenterToWorld(x0 + tx, y0 + ty) - center;
                    if (math.lengthsq(d) > radius * radius)
                    {
                        continue;
                    }

                    double y = frame.Decode(data[ty * w + tx]);
                    n++;
                    sx += d.x;
                    sz += d.y;
                    sy += y;
                    sxx += (double)d.x * d.x;
                    sxz += (double)d.x * d.y;
                    szz += (double)d.y * d.y;
                    sxy += d.x * y;
                    szy += d.y * y;
                }
            }

            if (n < 6)
            {
                return false;
            }

            double mx = sx / n, mz = sz / n, my = sy / n;
            double cxx = sxx / n - mx * mx;
            double cxz = sxz / n - mx * mz;
            double czz = szz / n - mz * mz;
            double cxy = sxy / n - mx * my;
            double czy = szy / n - mz * my;
            double det = cxx * czz - cxz * cxz;
            if (det < 1e-3)
            {
                return false;
            }

            double gx = (cxy * czz - czy * cxz) / det;
            double gz = (czy * cxx - cxy * cxz) / det;
            plane.Gradient = new float2((float)gx, (float)gz);
            plane.Height = (float)(my - gx * mx - gz * mz);
            plane.Samples = n;

            for (int ty = 0; ty < h; ty++)
            {
                for (int tx = 0; tx < w; tx++)
                {
                    float2 d = frame.TexelCenterToWorld(x0 + tx, y0 + ty) - center;
                    if (math.lengthsq(d) > radius * radius)
                    {
                        continue;
                    }

                    float fitted = plane.Height + math.dot(plane.Gradient, d);
                    plane.MaxResidual = math.max(plane.MaxResidual, math.abs(frame.Decode(data[ty * w + tx]) - fitted));
                }
            }

            return true;
        }
    }
}
