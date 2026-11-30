using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using TerrainCore;
using Unity.Entities;
using Unity.Mathematics;

namespace RoadTerrain
{
    /// <summary>교차로 하나의 기울임.</summary>
    public struct JunctionTilt
    {
        /// <summary>평면 기울기(m/m), 오르막 방향.</summary>
        public float2 Gradient;

        /// <summary>
        /// 도로 쪽 범위 0~2. 0이면 입구 가까이에서, 1이면 연결 도로의 교차로 쪽 절반에 걸쳐, 2면 도로 전체에 걸쳐 풀린다.
        /// </summary>
        public float Reach;

        public bool Same(in JunctionTilt other) => math.distance(Gradient, other.Gradient) < 0.0005f && math.abs(Reach - other.Reach) < 0.001f;
    }

    /// <summary>
    /// [시험] 교차로를 통째로(도로 폭 방향까지) 기울인다.
    /// 게임이 저장하는 값만으로는 도로 폭 방향이 항상 수평이라, GeometrySystem이 계산한 형상의 높이를
    /// LaneSystem보다 앞에서(Modification4) 평면 위로 다시 쓴다. 차선·지형·도로 모양은 그 뒤 단계에서 이 값을 읽는다.
    /// - 평면: 노드 위치를 지나고 기울기 g. 노드를 올리고 내리면 평면도 따라간다.
    /// - 교차로 형상(StartNodeGeometry/EndNodeGeometry)은 모두 평면 위로 옮긴다.
    /// - 도로 형상(EdgeGeometry)의 길이 방향 점 일곱 개 중 입구와 그다음 점은 평면 높이로 옮긴다(입구는 항상,
    ///   그다음 점은 범위 1까지 비례). 범위가 1을 넘으면 가운데 점 셋은 중심 높이(종단 모양)를 그대로 두고
    ///   폭 방향 높이 차만 평면 쪽으로 옮긴다. 도로 양쪽 교차로가 모두 기울어 있으면 거기서 둘을 섞는다
    ///   (<see cref="TiltBlend"/>). 그래서 도로 하나를 한 번에 계산한다.
    ///   곡선 하나에 점이 넷뿐이라 범위는 m 단위가 아니고, 1보다 작으면 입구에서 폭 방향 기울기가 꺾이며 풀린다.
    /// - 원래 높이와 무관한 값은 덮어쓰므로 몇 번 적용해도 같다. 원래 높이와 섞는 점은 두 번 적용하면 달라지므로
    ///   이번에 GeometrySystem이 다시 계산한 도로(Updated가 붙은 것)에만 적용한다.
    ///   불러온 직후에는 Updated 없이 전부 다시 계산되므로, 기울임을 저장하게 되면 그 프레임을 따로 처리해야 한다.
    /// - 세션 한정: 목록은 메모리에만 있다. 다시 불러오면 게임이 도로 형상을 원래대로 계산한다.
    ///   단 차선(Lane·Curve)은 세이브에 저장되고 LaneSystem은 Updated가 붙은 것만 다시 만들므로, 기울인 채 저장하면
    ///   불러온 뒤 차선만 기운 높이로 남을 수 있다(코드상 추정, 인게임 확인 필요). "기울임 풀기"가 다시 계산시킨다.
    /// </summary>
    public partial class JunctionTiltSystem : GameSystemBase
    {
        private readonly Dictionary<Entity, JunctionTilt> m_Tilts = new Dictionary<Entity, JunctionTilt>();
        private readonly HashSet<Entity> m_NotLogged = new HashSet<Entity>();
        private readonly List<Entity> m_Gone = new List<Entity>();
        private readonly HashSet<Entity> m_Edges = new HashSet<Entity>();
        private readonly Dictionary<Entity, NodeResult> m_Results = new Dictionary<Entity, NodeResult>();
        private EntityQuery m_UpdatedNets;

        /// <summary>이번 프레임에 교차로 하나에서 옮긴 결과.</summary>
        private struct NodeResult
        {
            public int Roads;
            public float Largest;
            public Bounds3 Bounds;
        }

        public int Count => m_Tilts.Count;

        public bool TryGet(Entity node, out JunctionTilt tilt) => m_Tilts.TryGetValue(node, out tilt);

        /// <summary>지금 기울어 있는 노드(복사본이라 돌면서 Remove해도 된다).</summary>
        public Entity[] TiltedNodes()
        {
            var nodes = new Entity[m_Tilts.Count];
            m_Tilts.Keys.CopyTo(nodes, 0);
            return nodes;
        }

        /// <summary>목록만 바꾼다. 형상에 반영하려면 노드와 연결 도로에 Updated를 붙여야 한다(NodeEdit.Touch).</summary>
        public void Set(Entity node, JunctionTilt tilt)
        {
            m_Tilts[node] = tilt;
            m_NotLogged.Add(node);
        }

        public void Remove(Entity node)
        {
            m_Tilts.Remove(node);
            m_NotLogged.Remove(node);
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_UpdatedNets = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<EdgeGeometry>(), ComponentType.ReadOnly<NodeGeometry>() },
            });
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Tilts.Clear();
            m_NotLogged.Clear();
        }

        protected override void OnUpdate()
        {
            // GeometrySystem은 Updated가 붙은 것만 다시 계산한다. 그럴 때만 다시 덮어쓴다.
            if (m_Tilts.Count == 0 || m_UpdatedNets.IsEmptyIgnoreFilter)
            {
                return;
            }

            m_Gone.Clear();
            m_Edges.Clear();
            m_Results.Clear();
            foreach (var kv in m_Tilts)
            {
                var node = kv.Key;
                if (!EntityManager.Exists(node) || EntityManager.HasComponent<Deleted>(node) || !EntityManager.HasComponent<Node>(node) || !EntityManager.HasBuffer<ConnectedEdge>(node))
                {
                    m_Gone.Add(node);
                    continue;
                }

                if (IsFlat(node))
                {
                    continue;
                }

                foreach (var connected in EntityManager.GetBuffer<ConnectedEdge>(node, true))
                {
                    m_Edges.Add(connected.m_Edge);
                }
            }

            // 양쪽 교차로를 함께 봐야 해서 도로마다 한 번씩 계산한다.
            foreach (var edge in m_Edges)
            {
                ApplyEdge(edge);
            }

            foreach (var kv in m_Results)
            {
                Finish(kv.Key, kv.Value);
            }

            foreach (var node in m_Gone)
            {
                Mod.log.Info($"교차로 기울임: 노드 {node.Index}가 없어져 목록에서 뺐습니다");
                Remove(node);
            }
        }

        /// <summary>회전교차로 등 게임이 평평하게 두는 노드. 기울인 뒤에 그렇게 바뀌면 게임 형상을 그대로 둔다.</summary>
        private bool IsFlat(Entity node) => EntityManager.HasComponent<NodeGeometry>(node) && EntityManager.GetComponentData<NodeGeometry>(node).m_Flatness > 0.5f;

        /// <summary>도로 끝의 노드에 적용할 기울임이 있으면 그 평면을 만든다.</summary>
        private bool TryPlane(Entity node, out Plane plane, out float reach)
        {
            plane = default;
            reach = 0f;
            if (!m_Tilts.TryGetValue(node, out var tilt) || m_Gone.Contains(node) || IsFlat(node))
            {
                return false;
            }

            plane = new Plane(EntityManager.GetComponentData<Node>(node).m_Position, tilt.Gradient);
            reach = tilt.Reach;
            return true;
        }

        private void ApplyEdge(Entity entity)
        {
            if (!EntityManager.Exists(entity) || !EntityManager.HasComponent<Edge>(entity) || !EntityManager.HasComponent<EdgeGeometry>(entity) || EntityManager.HasComponent<Temp>(entity))
            {
                return;
            }

            var edge = EntityManager.GetComponentData<Edge>(entity);
            bool atStart = TryPlane(edge.m_Start, out Plane startPlane, out float startReach);
            bool atEnd = TryPlane(edge.m_End, out Plane endPlane, out float endReach);
            if (!atStart && !atEnd)
            {
                return;
            }

            var geometry = EntityManager.GetComponentData<EdgeGeometry>(entity);
            float2 heights = Heights(entity);
            bool fresh = EntityManager.HasComponent<Updated>(entity);
            float startLargest = 0f;
            float endLargest = 0f;

            // 입구와 그다음 점: 가까운 교차로의 평면 높이로 옮긴다.
            if (atStart)
            {
                PutEnd(startPlane, ref geometry.m_Start.m_Left.a, ref geometry.m_Start.m_Right.a, TiltBlend.Weight(0, startReach), fresh, ref startLargest);
                PutEnd(startPlane, ref geometry.m_Start.m_Left.b, ref geometry.m_Start.m_Right.b, TiltBlend.Weight(1, startReach), fresh, ref startLargest);
            }

            if (atEnd)
            {
                PutEnd(endPlane, ref geometry.m_End.m_Left.d, ref geometry.m_End.m_Right.d, TiltBlend.Weight(0, endReach), fresh, ref endLargest);
                PutEnd(endPlane, ref geometry.m_End.m_Left.c, ref geometry.m_End.m_Right.c, TiltBlend.Weight(1, endReach), fresh, ref endLargest);
            }

            // 가운데 점(범위 > 1일 때만): 폭 방향 높이 차만 옮긴다. 가운데 점은 두 곡선이 같은 값을 받아야 틈이 없다.
            var ends = new Ends { AtStart = atStart, Start = startPlane, StartReach = startReach, AtEnd = atEnd, End = endPlane, EndReach = endReach };
            bool startMiddle = PutShared(ends, 2, ref geometry.m_Start.m_Left.c, ref geometry.m_Start.m_Right.c, fresh, ref startLargest, ref endLargest);
            startMiddle |= PutShared(ends, 3, ref geometry.m_Start.m_Left.d, ref geometry.m_Start.m_Right.d, fresh, ref startLargest, ref endLargest);
            bool endMiddle = PutShared(ends, 3, ref geometry.m_End.m_Left.a, ref geometry.m_End.m_Right.a, fresh, ref startLargest, ref endLargest);
            endMiddle |= PutShared(ends, 4, ref geometry.m_End.m_Left.b, ref geometry.m_End.m_Right.b, fresh, ref startLargest, ref endLargest);

            if (atStart || startMiddle)
            {
                Measure(ref geometry.m_Start);
                Include(ref geometry.m_Bounds, geometry.m_Start.m_Left, geometry.m_Start.m_Right, heights);
            }

            if (atEnd || endMiddle)
            {
                Measure(ref geometry.m_End);
                Include(ref geometry.m_Bounds, geometry.m_End.m_Left, geometry.m_End.m_Right, heights);
            }

            EntityManager.SetComponentData(entity, geometry);

            if (atStart)
            {
                var start = EntityManager.GetComponentData<StartNodeGeometry>(entity);
                PutNode(startPlane, ref start.m_Geometry, heights, ref startLargest);
                EntityManager.SetComponentData(entity, start);
                Collect(edge.m_Start, start.m_Geometry.m_Bounds, startLargest);
            }

            if (atEnd)
            {
                var end = EntityManager.GetComponentData<EndNodeGeometry>(entity);
                PutNode(endPlane, ref end.m_Geometry, heights, ref endLargest);
                EntityManager.SetComponentData(entity, end);
                Collect(edge.m_End, end.m_Geometry.m_Bounds, endLargest);
            }
        }

        /// <summary>입구 쪽 점 한 쌍을 평면 쪽으로 weight만큼 옮긴다.</summary>
        private static void PutEnd(in Plane plane, ref float3 left, ref float3 right, float weight, bool fresh, ref float largest)
        {
            if (weight <= 0f || (!fresh && !TiltBlend.Repeatable(weight)))
            {
                return;
            }

            plane.Put(ref left, ref largest, weight);
            plane.Put(ref right, ref largest, weight);
        }

        private struct Ends
        {
            public bool AtStart;
            public Plane Start;
            public float StartReach;
            public bool AtEnd;
            public Plane End;
            public float EndReach;
        }

        /// <summary>가운데 점 한 쌍의 중심 높이는 두고 폭 방향 높이 차를 양쪽 기울임에 맞춰 섞는다. 옮겼으면 true.</summary>
        private static bool PutShared(in Ends ends, int point, ref float3 left, ref float3 right, bool fresh, ref float startLargest, ref float endLargest)
        {
            float startWeight = ends.AtStart ? TiltBlend.Weight(point, ends.StartReach) : 0f;
            float endWeight = ends.AtEnd ? TiltBlend.Weight(TiltBlend.kLast - point, ends.EndReach) : 0f;
            float coverage = TiltBlend.Coverage(startWeight, endWeight);
            if (coverage <= 0f || (!fresh && !TiltBlend.Repeatable(coverage)))
            {
                return false;
            }

            // 계산되지 않은 빈 곡선(원점)은 건드리지 않는다.
            if (math.all(left.xz == 0f) && math.all(right.xz == 0f))
            {
                return false;
            }

            float original = left.y - right.y;
            float startCross = startWeight > 0f ? ends.Start.Cross(left.xz, right.xz) : 0f;
            float endCross = endWeight > 0f ? ends.End.Cross(left.xz, right.xz) : 0f;
            float difference = TiltBlend.CrossDifference(original, startCross, startWeight, endCross, endWeight);
            float middle = (left.y + right.y) * 0.5f;
            float moved = math.abs(difference - original) * 0.5f;
            left.y = middle + difference * 0.5f;
            right.y = middle - difference * 0.5f;
            if (startWeight > 0f)
            {
                startLargest = math.max(startLargest, moved);
            }

            if (endWeight > 0f)
            {
                endLargest = math.max(endLargest, moved);
            }

            return true;
        }

        private void Collect(Entity node, Bounds3 bounds, float largest)
        {
            bool had = m_Results.TryGetValue(node, out var result);
            result.Bounds = had ? result.Bounds | bounds : bounds;
            result.Largest = math.max(result.Largest, largest);
            result.Roads++;
            m_Results[node] = result;
        }

        private void Finish(Entity node, NodeResult result)
        {
            if (EntityManager.HasComponent<NodeGeometry>(node))
            {
                var nodeGeometry = EntityManager.GetComponentData<NodeGeometry>(node);
                nodeGeometry.m_Position = EntityManager.GetComponentData<Node>(node).m_Position.y;
                nodeGeometry.m_Bounds |= result.Bounds;
                EntityManager.SetComponentData(node, nodeGeometry);
            }

            if (m_NotLogged.Remove(node) && m_Tilts.TryGetValue(node, out var tilt))
            {
                float2 g = tilt.Gradient;
                Mod.log.Info($"교차로 기울임 적용: 노드 {node.Index}, 도로 {result.Roads}개, 기울기({g.x:0.000},{g.y:0.000}) = {math.length(g) * 100f:0.0}%, 범위 {tilt.Reach * 100f:0}%, 게임이 계산한 형상에서 최대 {result.Largest:0.00} m 이동");
            }
        }

        /// <summary>도로 합성의 높이 범위(바닥~위). 경계 상자에 더한다.</summary>
        private float2 Heights(Entity edge)
        {
            if (EntityManager.HasComponent<Composition>(edge))
            {
                var composition = EntityManager.GetComponentData<Composition>(edge).m_Edge;
                if (EntityManager.HasComponent<NetCompositionData>(composition))
                {
                    var range = EntityManager.GetComponentData<NetCompositionData>(composition).m_HeightRange;
                    return new float2(range.min, range.max);
                }
            }

            return float2.zero;
        }

        private static void PutNode(in Plane plane, ref EdgeNodeGeometry geometry, float2 heights, ref float largest)
        {
            plane.Put(ref geometry.m_Left.m_Left, ref largest);
            plane.Put(ref geometry.m_Left.m_Right, ref largest);
            plane.Put(ref geometry.m_Right.m_Left, ref largest);
            plane.Put(ref geometry.m_Right.m_Right, ref largest);
            plane.Put(ref geometry.m_Middle, ref largest);
            Measure(ref geometry.m_Left);
            Measure(ref geometry.m_Right);
            Include(ref geometry.m_Bounds, geometry.m_Left.m_Left, geometry.m_Left.m_Right, heights);
            Include(ref geometry.m_Bounds, geometry.m_Right.m_Left, geometry.m_Right.m_Right, heights);
            Include(ref geometry.m_Bounds, geometry.m_Middle, geometry.m_Middle, heights);
        }

        private static void Measure(ref Segment segment)
        {
            // GeometrySystem이 길이를 음수로 두는 경우(쓰지 않는 조각)는 건드리지 않는다.
            if (segment.m_Length.x >= 0f)
            {
                segment.m_Length = new float2(MathUtils.Length(segment.m_Left), MathUtils.Length(segment.m_Right));
            }
        }

        private static void Include(ref Bounds3 bounds, Bezier4x3 a, Bezier4x3 b, float2 heights)
        {
            if (math.all(a.a.xz == 0f) && math.all(a.d.xz == 0f))
            {
                return;
            }

            var added = MathUtils.TightBounds(a) | MathUtils.TightBounds(b);
            added.min.y += heights.x;
            added.max.y += heights.y;
            bounds |= added;
        }

        /// <summary>노드를 지나는 기울어진 평면.</summary>
        private readonly struct Plane
        {
            public readonly float3 Origin;
            private readonly float2 m_Gradient;

            public Plane(float3 origin, float2 gradient)
            {
                Origin = origin;
                m_Gradient = gradient;
            }

            private float Height(float2 xz) => Origin.y + math.dot(m_Gradient, xz - Origin.xz);

            /// <summary>이 평면에서 두 점의 높이 차(왼쪽 − 오른쪽).</summary>
            public float Cross(float2 left, float2 right) => math.dot(m_Gradient, left - right);

            /// <summary>점의 높이를 평면 쪽으로 weight만큼(1이면 평면 위로) 옮기고, 가장 크게 움직인 양을 기록한다.</summary>
            public void Put(ref float3 point, ref float largest, float weight = 1f)
            {
                float y = math.lerp(point.y, Height(point.xz), weight);
                largest = math.max(largest, math.abs(y - point.y));
                point.y = y;
            }

            public void Put(ref Bezier4x3 curve, ref float largest)
            {
                // 계산되지 않은 빈 곡선(원점)은 건드리지 않는다. 옮기면 경계 상자가 터무니없이 커진다.
                if (math.all(curve.a.xz == 0f) && math.all(curve.d.xz == 0f))
                {
                    return;
                }

                Put(ref curve.a, ref largest);
                Put(ref curve.b, ref largest);
                Put(ref curve.c, ref largest);
                Put(ref curve.d, ref largest);
            }
        }
    }
}
