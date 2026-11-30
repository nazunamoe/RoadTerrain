using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;

namespace RoadTerrain
{
    /// <summary>교차로 하나의 기울임.</summary>
    public struct JunctionTilt
    {
        /// <summary>평면 기울기(m/m), 오르막 방향.</summary>
        public float2 Gradient;

        /// <summary>도로 쪽 범위 0~1. 1이면 연결 도로의 교차로 쪽 절반에 걸쳐 풀리고, 0이면 입구 가까이에서 풀린다.</summary>
        public float Reach;

        public bool Same(in JunctionTilt other) => math.distance(Gradient, other.Gradient) < 0.0005f && math.abs(Reach - other.Reach) < 0.001f;
    }

    /// <summary>
    /// [시험] 교차로를 통째로(도로 폭 방향까지) 기울인다.
    /// 게임이 저장하는 값만으로는 도로 폭 방향이 항상 수평이라, GeometrySystem이 계산한 형상의 높이를
    /// LaneSystem보다 앞에서(Modification4) 평면 위로 다시 쓴다. 차선·지형·도로 모양은 그 뒤 단계에서 이 값을 읽는다.
    /// - 평면: 노드 위치를 지나고 기울기 g. 노드를 올리고 내리면 평면도 따라간다.
    /// - 교차로 형상(StartNodeGeometry/EndNodeGeometry)은 모두 평면 위로, 도로 형상(EdgeGeometry)은 노드 쪽 절반의
    ///   노드에 가까운 제어점 두 개만 옮겨, 도로 가운데로 갈수록 원래 모양으로 이어진다.
    ///   입구 점은 항상 평면 위, 그다음 점은 범위(<see cref="JunctionTilt.Reach"/>)만큼만 평면 쪽으로 옮긴다.
    ///   곡선 하나에 점이 넷뿐이라 범위는 m 단위가 아니고, 1보다 작으면 입구에서 폭 방향 기울기가 꺾이며 풀린다.
    /// - 전부 옮기는 값은 덮어쓰므로 몇 번 적용해도 같다. 일부만 옮기는 점(범위 &lt; 1)은 두 번 적용하면 달라지므로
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
        private EntityQuery m_UpdatedNets;

        public int Count => m_Tilts.Count;

        public bool TryGet(Entity node, out JunctionTilt tilt) => m_Tilts.TryGetValue(node, out tilt);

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
            foreach (var kv in m_Tilts)
            {
                var node = kv.Key;
                if (!EntityManager.Exists(node) || EntityManager.HasComponent<Deleted>(node) || !EntityManager.HasComponent<Node>(node) || !EntityManager.HasBuffer<ConnectedEdge>(node))
                {
                    m_Gone.Add(node);
                    continue;
                }

                Apply(node, kv.Value);
            }

            foreach (var node in m_Gone)
            {
                Mod.log.Info($"교차로 기울임: 노드 {node.Index}가 없어져 목록에서 뺐습니다");
                Remove(node);
            }
        }

        private void Apply(Entity node, JunctionTilt tilt)
        {
            // 기울인 뒤에 회전교차로 등으로 바뀐 노드는 게임 형상을 그대로 둔다.
            if (EntityManager.HasComponent<NodeGeometry>(node) && EntityManager.GetComponentData<NodeGeometry>(node).m_Flatness > 0.5f)
            {
                return;
            }

            var plane = new Plane(EntityManager.GetComponentData<Node>(node).m_Position, tilt.Gradient);
            var edges = EntityManager.GetBuffer<ConnectedEdge>(node, true).ToNativeArray(Unity.Collections.Allocator.Temp);
            float largest = 0f;
            int roads = 0;
            Bounds3 nodeBounds = default;
            bool any = false;

            for (int i = 0; i < edges.Length; i++)
            {
                var entity = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Edge>(entity) || !EntityManager.HasComponent<EdgeGeometry>(entity) || EntityManager.HasComponent<Temp>(entity))
                {
                    continue;
                }

                var edge = EntityManager.GetComponentData<Edge>(entity);
                bool atStart = edge.m_Start == node;
                bool atEnd = edge.m_End == node;
                if (!atStart && !atEnd)
                {
                    continue;
                }

                var geometry = EntityManager.GetComponentData<EdgeGeometry>(entity);
                float2 heights = Heights(entity);
                // 일부만 옮기는 점(범위 < 1)은 새로 계산된 도로에만 적용한다. 다시 옮기면 점점 평면에 가까워진다.
                // 전부 옮기는 값은 몇 번 써도 같으므로 매번 덮어쓴다.
                bool second = tilt.Reach >= 0.999f || EntityManager.HasComponent<Updated>(entity);
                if (atStart)
                {
                    // m_Start: a(노드 쪽 입구) → d(도로 가운데)
                    plane.Put(ref geometry.m_Start.m_Left.a, ref largest);
                    plane.Put(ref geometry.m_Start.m_Right.a, ref largest);
                    if (second)
                    {
                        plane.Put(ref geometry.m_Start.m_Left.b, ref largest, tilt.Reach);
                        plane.Put(ref geometry.m_Start.m_Right.b, ref largest, tilt.Reach);
                    }

                    Measure(ref geometry.m_Start);
                    Include(ref geometry.m_Bounds, geometry.m_Start.m_Left, geometry.m_Start.m_Right, heights);

                    var start = EntityManager.GetComponentData<StartNodeGeometry>(entity);
                    PutNode(plane, ref start.m_Geometry, heights, ref largest);
                    EntityManager.SetComponentData(entity, start);
                    Union(ref nodeBounds, ref any, start.m_Geometry.m_Bounds);
                }

                if (atEnd)
                {
                    // m_End: a(도로 가운데) → d(노드 쪽 입구)
                    plane.Put(ref geometry.m_End.m_Left.d, ref largest);
                    plane.Put(ref geometry.m_End.m_Right.d, ref largest);
                    if (second)
                    {
                        plane.Put(ref geometry.m_End.m_Left.c, ref largest, tilt.Reach);
                        plane.Put(ref geometry.m_End.m_Right.c, ref largest, tilt.Reach);
                    }

                    Measure(ref geometry.m_End);
                    Include(ref geometry.m_Bounds, geometry.m_End.m_Left, geometry.m_End.m_Right, heights);

                    var end = EntityManager.GetComponentData<EndNodeGeometry>(entity);
                    PutNode(plane, ref end.m_Geometry, heights, ref largest);
                    EntityManager.SetComponentData(entity, end);
                    Union(ref nodeBounds, ref any, end.m_Geometry.m_Bounds);
                }

                EntityManager.SetComponentData(entity, geometry);
                roads++;
            }

            edges.Dispose();

            if (any && EntityManager.HasComponent<NodeGeometry>(node))
            {
                var nodeGeometry = EntityManager.GetComponentData<NodeGeometry>(node);
                nodeGeometry.m_Position = plane.Origin.y;
                nodeGeometry.m_Bounds |= nodeBounds;
                EntityManager.SetComponentData(node, nodeGeometry);
            }

            if (roads > 0 && m_NotLogged.Remove(node))
            {
                float2 g = tilt.Gradient;
                Mod.log.Info($"교차로 기울임 적용: 노드 {node.Index}, 도로 {roads}개, 기울기({g.x:0.000},{g.y:0.000}) = {math.length(g) * 100f:0.0}%, 범위 {tilt.Reach * 100f:0}%, 게임이 계산한 형상에서 최대 {largest:0.00} m 이동");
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

        private static void Union(ref Bounds3 bounds, ref bool any, Bounds3 added)
        {
            bounds = any ? bounds | added : added;
            any = true;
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
