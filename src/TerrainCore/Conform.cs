using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace TerrainCore
{
    // 공통 엔진 — 게임 ECS 타입을 쓰지 않는 순수 계산(정적 클래스·일반 struct만).
    // 소스 공유 방식이라 두 모드 DLL에 각각 들어가므로, ECS 컴포넌트/시스템 타입은 여기에 두지 않는다
    // (같은 이름의 ECS 타입이 두 어셈블리에 있으면 TypeManager 충돌 위험).

    /// <summary>비탈(영향 구간) 곡선 모양.</summary>
    public enum SlopeShape
    {
        /// <summary>smoothstep. 도로 쪽도 바깥 쪽도 완만하게 이어진다.</summary>
        Smooth = 0,
        /// <summary>직선 비탈.</summary>
        Linear = 1,
        /// <summary>전환 구간을 절반으로 줄인 급경사.</summary>
        Steep = 2,
        /// <summary>정한 각도의 비탈면. 높이 차에 따라 폭이 달라지고 원래 지형과 만나는 곳에서 끝난다.</summary>
        Angle = 3,
    }

    /// <summary>깎기/채우기 허용 범위.</summary>
    public enum CutFillMode
    {
        Both = 0,
        CutOnly = 1,
        FillOnly = 2,
    }

    public struct ConformParams
    {
        /// <summary>도로 가장자리 바깥으로 지형을 도로 높이에 완전히 맞추는 폭(m).</summary>
        public float Margin;
        /// <summary>그 바깥으로 원래 지형과 부드럽게 이어주는 폭(m). <see cref="SlopeShape.Angle"/>에서는 비탈의 최대 폭.</summary>
        public float Falloff;
        /// <summary>비탈면의 각도(도). <see cref="SlopeShape.Angle"/>에서만 쓴다.</summary>
        public float Angle;
        /// <summary>기반 높이맵을 도로면보다 낮춰 두는 양(m). 덧그리기(cascade)가 최종 가장자리를 정하게 하려는 값. TODO(검증 필요): 적정값은 인게임에서 확인.</summary>
        public float SurfaceOffset;
        public SlopeShape Shape;
        public CutFillMode Mode;

        public static ConformParams Default => new ConformParams
        {
            Margin = 1f,
            Falloff = 12f,
            Angle = 35f,
            SurfaceOffset = 0.2f,
            Shape = SlopeShape.Smooth,
            Mode = CutFillMode.Both,
        };
    }

    /// <summary>도로 중심선 위의 한 점: 위치(xz), 도로면 높이, 반폭.</summary>
    public struct PathSample
    {
        public float2 Pos;
        public float Y;
        public float HalfWidth;
    }

    /// <summary>높이맵 텍셀 ↔ 월드 좌표 변환 정보. 게임의 TerrainSystem.heightmap 규칙을 따른다(확인: TerrainSystem.ApplyToTerrain/UpdateMinMax).</summary>
    public struct HeightFrame
    {
        public int Width;
        public int Height;
        /// <summary>높이맵이 덮는 영역의 최소 모서리(월드 xz).</summary>
        public float2 Offset;
        /// <summary>높이맵이 덮는 영역의 크기(m).</summary>
        public float2 Size;
        /// <summary>16비트 값 0~1이 나타내는 높이 범위(m).</summary>
        public float HeightScale;
        /// <summary>값 0의 높이(m).</summary>
        public float HeightOffset;

        public float2 TexelSize => Size / new float2(Width, Height);

        public float2 TexelCenterToWorld(int x, int y) => Offset + (new float2(x + 0.5f, y + 0.5f)) * TexelSize;

        public float Decode(ushort v) => v / 65535f * HeightScale + HeightOffset;

        public ushort Encode(float height)
        {
            float n = (height - HeightOffset) / HeightScale * 65535f;
            return (ushort)math.clamp((int)math.round(n), 0, 65535);
        }

        /// <summary>월드 xz 범위를 덮는 텍셀 영역(경계 안으로 잘림). 비면 false.</summary>
        public bool TryGetRegion(float2 worldMin, float2 worldMax, out int x, out int y, out int w, out int h)
        {
            float2 t = TexelSize;
            float2 a = (worldMin - Offset) / t;
            float2 b = (worldMax - Offset) / t;
            int x0 = math.max((int)math.floor(a.x), 0);
            int y0 = math.max((int)math.floor(a.y), 0);
            int x1 = math.min((int)math.ceil(b.x), Width - 1);
            int y1 = math.min((int)math.ceil(b.y), Height - 1);
            x = x0;
            y = y0;
            w = x1 - x0 + 1;
            h = y1 - y0 + 1;
            return w > 0 && h > 0;
        }
    }

    public static class Conformer
    {
        /// <summary>경로들이 영향을 주는 월드 xz 범위(여유 포함).</summary>
        public static bool GetWorldBounds(IReadOnlyList<PathSample[]> paths, in ConformParams p, out float2 min, out float2 max)
        {
            min = new float2(float.MaxValue);
            max = new float2(float.MinValue);
            bool any = false;
            for (int i = 0; i < paths.Count; i++)
            {
                var path = paths[i];
                for (int j = 0; j < path.Length; j++)
                {
                    float r = path[j].HalfWidth + p.Margin + p.Falloff;
                    min = math.min(min, path[j].Pos - r);
                    max = math.max(max, path[j].Pos + r);
                    any = true;
                }
            }

            return any;
        }

        /// <summary>각도 비탈이 최대 폭 끝에서 원래 지형과 이만큼(m) 넘게 어긋나면 "다 내려오지 못함"으로 센다.</summary>
        private const float kUnfinishedStep = 0.5f;

        /// <summary>
        /// 텍셀 영역 data(행 우선, 폭 w)에 경로들을 맞춘 높이를 써 넣는다. 바뀐 텍셀 수를 돌려준다.
        /// 각 텍셀은 가장 가까운(도로 가장자리 기준) 경로 지점의 도로면 높이를 목표로 삼는다.
        /// unfinished: <see cref="SlopeShape.Angle"/>에서 최대 폭 안에 원래 지형과 만나지 못해 끝에 단차가 남는 텍셀 수.
        /// </summary>
        public static int Apply(in HeightFrame frame, int x0, int y0, int w, int h, ushort[] data, IReadOnlyList<PathSample[]> paths, in ConformParams p, out int unfinished)
        {
            int changed = 0;
            unfinished = 0;
            float reach = p.Margin + math.max(p.Falloff, 0f);
            bool byAngle = p.Shape == SlopeShape.Angle;
            // 가로 1 m당 높이 변화
            float grade = byAngle ? math.tan(math.radians(math.clamp(p.Angle, 1f, 89f))) : 0f;
            float edgeBand = math.cmax(frame.TexelSize);
            for (int ty = 0; ty < h; ty++)
            {
                for (int tx = 0; tx < w; tx++)
                {
                    float2 pos = frame.TexelCenterToWorld(x0 + tx, y0 + ty);
                    if (!Nearest(paths, pos, out float edgeDist, out float roadY) || edgeDist >= reach)
                    {
                        continue;
                    }

                    int index = ty * w + tx;
                    float old = frame.Decode(data[index]);
                    float target = roadY - p.SurfaceOffset;
                    float next;
                    if (byAngle)
                    {
                        // 비탈면보다 바깥(도로 높이에서 더 먼 쪽)에 있는 지형만 비탈면까지 당긴다.
                        // 원래 지형이 비탈면 안쪽이면 그대로라서, 비탈은 지형과 만나는 곳에서 끝난다.
                        float spread = math.max(edgeDist - p.Margin, 0f) * grade;
                        next = target + math.clamp(old - target, -spread, spread);
                    }
                    else
                    {
                        float weight = Weight(edgeDist, p);
                        if (weight <= 0f)
                        {
                            continue;
                        }

                        next = math.lerp(old, target, weight);
                    }

                    if (p.Mode == CutFillMode.CutOnly)
                    {
                        next = math.min(old, next);
                    }
                    else if (p.Mode == CutFillMode.FillOnly)
                    {
                        next = math.max(old, next);
                    }

                    // 최대 폭까지 비탈을 더 이어도 남는 차이
                    if (byAngle && edgeDist >= reach - edgeBand && math.abs(next - old) - (reach - edgeDist) * grade > kUnfinishedStep)
                    {
                        unfinished++;
                    }

                    ushort encoded = frame.Encode(next);
                    if (encoded != data[index])
                    {
                        data[index] = encoded;
                        changed++;
                    }
                }
            }

            return changed;
        }

        /// <summary>도로 가장자리에서 바깥으로 e만큼 떨어진 지점의 맞춤 가중치(0~1). <see cref="SlopeShape.Angle"/>은 가중치를 쓰지 않는다.</summary>
        public static float Weight(float edgeDist, in ConformParams p)
        {
            if (edgeDist <= p.Margin)
            {
                return 1f;
            }

            if (p.Falloff <= 0f)
            {
                return 0f;
            }

            float u = 1f - (edgeDist - p.Margin) / p.Falloff;
            if (u <= 0f)
            {
                return 0f;
            }

            switch (p.Shape)
            {
                case SlopeShape.Linear:
                    return math.saturate(u);
                case SlopeShape.Steep:
                    return math.saturate(u * 2f);
                default:
                    u = math.saturate(u);
                    return u * u * (3f - 2f * u);
            }
        }

        /// <summary>점에서 가장 가까운 경로 지점. 도로 가장자리까지의 거리(안쪽이면 음수)와 그 지점의 도로면 높이를 돌려준다.</summary>
        private static bool Nearest(IReadOnlyList<PathSample[]> paths, float2 pos, out float edgeDist, out float roadY)
        {
            edgeDist = float.MaxValue;
            roadY = 0f;
            bool found = false;
            for (int i = 0; i < paths.Count; i++)
            {
                var path = paths[i];
                for (int j = 0; j + 1 < path.Length; j++)
                {
                    float2 a = path[j].Pos;
                    float2 ab = path[j + 1].Pos - a;
                    float len2 = math.dot(ab, ab);
                    float t = len2 > 1e-6f ? math.saturate(math.dot(pos - a, ab) / len2) : 0f;
                    float d = math.distance(pos, a + ab * t);
                    float e = d - math.lerp(path[j].HalfWidth, path[j + 1].HalfWidth, t);
                    if (e < edgeDist)
                    {
                        edgeDist = e;
                        roadY = math.lerp(path[j].Y, path[j + 1].Y, t);
                        found = true;
                    }
                }
            }

            return found;
        }
    }
}
