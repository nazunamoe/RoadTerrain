using System.Collections.Generic;
using System.Text;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;

namespace RoadTerrain
{
    /// <summary>노드를 편집할 수 없는 이유.</summary>
    public enum NodeSkip
    {
        None,
        NotNode,
        Owned,
        Elevated,
        NoRoad,
        OwnedRoad,
        ElevatedRoad,
        FlatJunction,
    }

    /// <summary>
    /// 노드·도로 높이를 게임이 저장하는 데이터(Node.m_Position.y, Curve.m_Bezier의 y)만 바꿔 편집한다.
    /// 바꾼 뒤 Updated를 붙이면 GeometrySystem·LaneSystem 등이 다시 계산한다(GroundHeightSystem도 같은 방식으로 고친다).
    /// 모드를 지워도 세이브가 유효하고 바뀐 높이는 그대로 남는다.
    /// </summary>
    public sealed class NodeEdit
    {
        private readonly EntityManager m_Manager;
        private readonly Dictionary<Entity, Node> m_Nodes = new Dictionary<Entity, Node>();
        private readonly Dictionary<Entity, Curve> m_Curves = new Dictionary<Entity, Curve>();
        private readonly Dictionary<Entity, Node> m_OriginalNodes = new Dictionary<Entity, Node>();
        private readonly Dictionary<Entity, Curve> m_OriginalCurves = new Dictionary<Entity, Curve>();
        private readonly List<Entity> m_Skipped = new List<Entity>();

        public NodeEdit(EntityManager manager)
        {
            m_Manager = manager;
        }

        public IReadOnlyList<Entity> Skipped => m_Skipped;

        /// <summary>1단계는 지면 노드만 다룬다: 고가·터널(Elevation 0.5 m 이상)은 제외한다.</summary>
        public bool IsEditableNode(Entity node, out NodeSkip reason)
        {
            reason = NodeSkip.None;
            if (!m_Manager.Exists(node) || !m_Manager.HasComponent<Node>(node) || m_Manager.HasComponent<Edge>(node) || m_Manager.HasComponent<Temp>(node))
            {
                reason = NodeSkip.NotNode;
                return false;
            }

            if (m_Manager.HasComponent<Owner>(node))
            {
                reason = NodeSkip.Owned;
                return false;
            }

            if (m_Manager.HasComponent<Elevation>(node) && math.any(math.abs(m_Manager.GetComponentData<Elevation>(node).m_Elevation) > 0.5f))
            {
                reason = NodeSkip.Elevated;
                return false;
            }

            if (!m_Manager.HasBuffer<ConnectedEdge>(node) || m_Manager.GetBuffer<ConnectedEdge>(node).Length == 0)
            {
                reason = NodeSkip.NoRoad;
                return false;
            }

            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                if (m_Manager.HasComponent<Owner>(ce.m_Edge))
                {
                    reason = NodeSkip.OwnedRoad;
                    return false;
                }

                if (m_Manager.HasComponent<Elevation>(ce.m_Edge) && math.any(math.abs(m_Manager.GetComponentData<Elevation>(ce.m_Edge).m_Elevation) > 0.5f))
                {
                    reason = NodeSkip.ElevatedRoad;
                    return false;
                }
            }

            return true;
        }

        private Node GetNode(Entity e)
        {
            if (!m_Nodes.TryGetValue(e, out var n))
            {
                n = m_Manager.GetComponentData<Node>(e);
                m_OriginalNodes[e] = n;
                m_Nodes[e] = n;
            }

            return n;
        }

        private Curve GetCurve(Entity e)
        {
            if (!m_Curves.TryGetValue(e, out var c))
            {
                c = m_Manager.GetComponentData<Curve>(e);
                m_OriginalCurves[e] = c;
                m_Curves[e] = c;
            }

            return c;
        }

        public float GetHeight(Entity node) => GetNode(node).m_Position.y;

        /// <summary>노드와 연결된 도로 끝을 dy만큼 올리거나 내린다. 도로 끝의 제어점도 같이 움직여 접선(기울기)은 그대로다.</summary>
        public void Shift(Entity node, float dy)
        {
            var n = GetNode(node);
            n.m_Position.y += dy;
            m_Nodes[node] = n;
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                var edge = m_Manager.GetComponentData<Edge>(ce.m_Edge);
                var c = GetCurve(ce.m_Edge);
                var b = c.m_Bezier;
                if (edge.m_Start == node)
                {
                    b.a.y += dy;
                    b.b.y += dy;
                }

                if (edge.m_End == node)
                {
                    b.d.y += dy;
                    b.c.y += dy;
                }

                c.m_Bezier = b;
                m_Curves[ce.m_Edge] = c;
            }
        }

        public void SetHeight(Entity node, float y) => Shift(node, y - GetNode(node).m_Position.y);

        /// <summary>
        /// 지형에 붙일 수 있는 노드인지. 게임이 평평하게 만드는 교차로(NodeGeometry.m_Flatness: 회전교차로·건널목·고정 크기)는 뺀다.
        /// </summary>
        public bool IsFittableNode(Entity node, out NodeSkip reason)
        {
            if (!IsEditableNode(node, out reason))
            {
                return false;
            }

            if (m_Manager.HasComponent<NodeGeometry>(node) && m_Manager.GetComponentData<NodeGeometry>(node).m_Flatness > 0.5f)
            {
                reason = NodeSkip.FlatJunction;
                return false;
            }

            return true;
        }

        /// <summary>지형 평면을 계산할 반경(m): 가장 넓은 연결 도로의 반폭 + 8, 최소 12.</summary>
        public float FitRadius(Entity node)
        {
            float width = 0f;
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                if (m_Manager.HasComponent<Composition>(ce.m_Edge))
                {
                    var composition = m_Manager.GetComponentData<Composition>(ce.m_Edge).m_Edge;
                    if (m_Manager.HasComponent<NetCompositionData>(composition))
                    {
                        width = math.max(width, m_Manager.GetComponentData<NetCompositionData>(composition).m_Width);
                    }
                }
            }

            return math.max(width * 0.5f + 8f, 12f);
        }

        /// <summary>연결 도로가 허용하는 최대 경사(m/m) 중 가장 작은 값. 값이 없으면 float.MaxValue.</summary>
        public float MaxSlope(Entity node)
        {
            float limit = float.MaxValue;
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                if (!m_Manager.HasComponent<PrefabRef>(ce.m_Edge))
                {
                    continue;
                }

                var prefab = m_Manager.GetComponentData<PrefabRef>(ce.m_Edge).m_Prefab;
                if (m_Manager.HasComponent<NetGeometryData>(prefab))
                {
                    float steepness = m_Manager.GetComponentData<NetGeometryData>(prefab).m_MaxSlopeSteepness;
                    if (steepness > 0f)
                    {
                        limit = math.min(limit, steepness);
                    }
                }
            }

            return limit;
        }

        /// <summary>
        /// 교차로를 지형 평면에 붙인다: 노드 높이를 height로 맞추고, 연결 도로의 노드 쪽 제어점을 평면 기울기에 맞춘다
        /// (strength 1이면 평면 그대로, 낮으면 원래 도로 경사 쪽에 가깝게). 반대쪽 제어점은 그대로라 도로가 원래 높이로 이어진다.
        /// 노드와 가까운 제어점 가운데 가장 크게 움직인 높이(m)를 돌려준다.
        /// </summary>
        public float FitToPlane(Entity node, float height, float2 gradient, float strength)
        {
            strength = math.saturate(strength);
            float oldHeight = GetNode(node).m_Position.y;
            SetHeight(node, height);
            float largest = math.abs(height - oldHeight);
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                var edge = m_Manager.GetComponentData<Edge>(ce.m_Edge);
                var c = GetCurve(ce.m_Edge);
                var b = c.m_Bezier;
                var original = m_OriginalCurves[ce.m_Edge].m_Bezier;
                if (edge.m_Start == node && math.distance(b.a.xz, b.b.xz) >= 0.1f)
                {
                    float target = b.a.y + math.dot(gradient, b.b.xz - b.a.xz);
                    b.b.y = math.lerp(b.b.y, target, strength);
                    largest = math.max(largest, math.abs(b.b.y - original.b.y));
                }

                if (edge.m_End == node && math.distance(b.d.xz, b.c.xz) >= 0.1f)
                {
                    float target = b.d.y + math.dot(gradient, b.c.xz - b.d.xz);
                    b.c.y = math.lerp(b.c.y, target, strength);
                    largest = math.max(largest, math.abs(b.c.y - original.c.y));
                }

                c.m_Bezier = b;
                m_Curves[ce.m_Edge] = c;
            }

            return largest;
        }

        /// <summary>
        /// 진단 로그용: 지금 값과 평면 목표를 도로별로 적고, 게임의 T자 보정(m_Offset ≈ 0.5·(노드 높이 − 가까운 제어점의 거리 역수 가중 평균),
        /// GeometrySystem.InitializeNodeGeometryJob)을 편집 전후로 어림한다. 편집하기 전에 부른다.
        /// </summary>
        public string DescribeFit(Entity node, float height, float2 gradient)
        {
            var position = m_Manager.GetComponentData<Node>(node).m_Position;
            var text = new StringBuilder();
            float2 before = 0f;
            float2 after = 0f;
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                var edge = m_Manager.GetComponentData<Edge>(ce.m_Edge);
                var bez = m_Manager.GetComponentData<Curve>(ce.m_Edge).m_Bezier;
                for (int end = 0; end < 2; end++)
                {
                    if ((end == 0 ? edge.m_Start : edge.m_End) != node)
                    {
                        continue;
                    }

                    float3 near = end == 0 ? bez.a : bez.d;
                    float3 control = end == 0 ? bez.b : bez.c;
                    float distance = math.distance(near.xz, control.xz);
                    if (distance < 0.1f)
                    {
                        continue;
                    }

                    float2 direction = (control.xz - near.xz) / distance;
                    float now = (control.y - near.y) / distance;
                    float target = math.dot(gradient, direction);
                    before += new float2(control.y, 1f) / distance;
                    after += new float2(height + target * distance, 1f) / distance;
                    text.Append($" | 도로 {ce.m_Edge.Index} 방향({direction.x:0.00},{direction.y:0.00}) 경사 {now * 100f:0.0}% → {target * 100f:0.0}%");
                }
            }

            if (before.y > 0f)
            {
                text.Append($" | 예상 m_Offset {0.5f * (position.y - before.x / before.y):0.00} → {0.5f * (height - after.x / after.y):0.00}");
            }

            if (m_Manager.HasComponent<NodeGeometry>(node))
            {
                var g = m_Manager.GetComponentData<NodeGeometry>(node);
                text.Append($" | 게임 값 m_Position {g.m_Position:0.00}, m_Offset {g.m_Offset:0.00}");
            }

            return text.ToString();
        }

        /// <summary>
        /// 고른 순서대로 노드들을 경유해 도로를 따라 일정한 경사가 되도록 사이 노드 높이를 맞춘다(수평 거리 기준 선형).
        /// 각 구간은 도로 개수가 가장 적은 경로를 쓰고, 지면·부지 밖 도로만 지난다. 경로를 못 찾으면 false.
        /// </summary>
        public bool ConstantSlope(IReadOnlyList<Entity> waypoints, out int edgeCount)
        {
            edgeCount = 0;
            var nodes = new List<Entity>();
            var edges = new List<Entity>();
            for (int w = 0; w + 1 < waypoints.Count; w++)
            {
                if (!FindPath(waypoints[w], waypoints[w + 1], out var legNodes, out var legEdges))
                {
                    return false;
                }

                for (int i = nodes.Count == 0 ? 0 : 1; i < legNodes.Count; i++)
                {
                    nodes.Add(legNodes[i]);
                }

                edges.AddRange(legEdges);
            }

            var lengths = new float[edges.Count];
            float total = 0f;
            for (int i = 0; i < edges.Count; i++)
            {
                var bez = m_Manager.GetComponentData<Curve>(edges[i]).m_Bezier;
                lengths[i] = MathUtils.Length(bez.xz);
                total += lengths[i];
            }

            if (total < 0.1f)
            {
                return false;
            }

            float y0 = GetNode(nodes[0]).m_Position.y;
            float y1 = GetNode(nodes[nodes.Count - 1]).m_Position.y;
            float s = 0f;
            var targets = new float[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                targets[i] = math.lerp(y0, y1, s / total);
                if (i < lengths.Length)
                {
                    s += lengths[i];
                }
            }

            // 1) 사이 노드와 연결된 도로 끝을 함께 옮긴다(경로 밖 도로도 같이).
            for (int i = 1; i < nodes.Count - 1; i++)
            {
                SetHeight(nodes[i], targets[i]);
            }

            // 2) 경로 도로의 가운데 제어점을 직선으로 맞춰 도로 안에서도 경사가 일정하게 한다.
            for (int i = 0; i < edges.Count; i++)
            {
                var c = GetCurve(edges[i]);
                var b = c.m_Bezier;
                b.b.y = math.lerp(b.a.y, b.d.y, 1f / 3f);
                b.c.y = math.lerp(b.a.y, b.d.y, 2f / 3f);
                c.m_Bezier = b;
                m_Curves[edges[i]] = c;
            }

            edgeCount = edges.Count;
            return true;
        }

        private bool FindPath(Entity first, Entity last, out List<Entity> nodes, out List<Entity> edges)
        {
            nodes = null;
            edges = null;
            if (first == last)
            {
                return false;
            }

            var prev = new Dictionary<Entity, (Entity node, Entity edge)>();
            var queue = new List<Entity> { first };
            int head = 0;
            prev[first] = (Entity.Null, Entity.Null);
            while (head < queue.Count && !prev.ContainsKey(last))
            {
                var n = queue[head++];
                foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(n))
                {
                    if (!m_Manager.HasComponent<Road>(ce.m_Edge))
                    {
                        continue;
                    }

                    var edge = m_Manager.GetComponentData<Edge>(ce.m_Edge);
                    var other = edge.m_Start == n ? edge.m_End : edge.m_Start;
                    if (prev.ContainsKey(other) || !IsEditableNode(other, out _))
                    {
                        continue;
                    }

                    prev[other] = (n, ce.m_Edge);
                    queue.Add(other);
                }
            }

            if (!prev.ContainsKey(last))
            {
                return false;
            }

            nodes = new List<Entity>();
            edges = new List<Entity>();
            for (var n = last; n != Entity.Null; n = prev[n].node)
            {
                nodes.Add(n);
                if (prev[n].edge != Entity.Null)
                {
                    edges.Add(prev[n].edge);
                }
            }

            nodes.Reverse();
            edges.Reverse();
            return true;
        }

        /// <summary>바꾼 값을 실제 엔티티에 쓰고 Updated를 붙인다. 되돌리기 기록을 돌려준다(바뀐 게 없으면 null).</summary>
        public EditRecord Commit(string label)
        {
            var record = new EditRecord { Label = label };
            foreach (var kv in m_Nodes)
            {
                if (!Differs(kv.Value.m_Position, m_OriginalNodes[kv.Key].m_Position))
                {
                    continue;
                }

                record.Nodes.Add((kv.Key, m_OriginalNodes[kv.Key]));
                m_Manager.SetComponentData(kv.Key, kv.Value);
                MarkUpdated(kv.Key);
            }

            foreach (var kv in m_Curves)
            {
                var c = kv.Value;
                var old = m_OriginalCurves[kv.Key].m_Bezier;
                if (!Differs(c.m_Bezier.a, old.a) && !Differs(c.m_Bezier.b, old.b) && !Differs(c.m_Bezier.c, old.c) && !Differs(c.m_Bezier.d, old.d))
                {
                    continue;
                }

                c.m_Length = MathUtils.Length(c.m_Bezier);
                record.Curves.Add((kv.Key, m_OriginalCurves[kv.Key]));
                m_Manager.SetComponentData(kv.Key, c);
                MarkUpdated(kv.Key);
                if (m_Manager.HasComponent<Edge>(kv.Key))
                {
                    var edge = m_Manager.GetComponentData<Edge>(kv.Key);
                    MarkUpdated(edge.m_Start);
                    MarkUpdated(edge.m_End);
                }
            }

            return record.Nodes.Count == 0 && record.Curves.Count == 0 ? null : record;
        }

        /// <summary>1 mm보다 크게 달라졌는지. 그보다 작은 차이는 반올림 오차로 본다.</summary>
        private static bool Differs(float3 a, float3 b) => math.cmax(math.abs(a - b)) > 0.001f;

        /// <summary>Commit 없이 버린다.</summary>
        public void Discard()
        {
            m_Nodes.Clear();
            m_Curves.Clear();
            m_OriginalNodes.Clear();
            m_OriginalCurves.Clear();
        }

        public void Undo(EditRecord record)
        {
            foreach (var (e, n) in record.Nodes)
            {
                if (m_Manager.Exists(e) && m_Manager.HasComponent<Node>(e))
                {
                    m_Manager.SetComponentData(e, n);
                    MarkUpdated(e);
                }
            }

            foreach (var (e, c) in record.Curves)
            {
                if (m_Manager.Exists(e) && m_Manager.HasComponent<Curve>(e))
                {
                    m_Manager.SetComponentData(e, c);
                    MarkUpdated(e);
                    if (m_Manager.HasComponent<Edge>(e))
                    {
                        var edge = m_Manager.GetComponentData<Edge>(e);
                        MarkUpdated(edge.m_Start);
                        MarkUpdated(edge.m_End);
                    }
                }
            }
        }

        /// <summary>저장 데이터는 그대로 두고, 노드와 연결 도로의 형상을 게임이 다시 계산하게 한다.</summary>
        public void Touch(Entity node)
        {
            if (!m_Manager.Exists(node) || !m_Manager.HasBuffer<ConnectedEdge>(node))
            {
                return;
            }

            var edges = new List<Entity>();
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                edges.Add(ce.m_Edge);
            }

            // AddComponent는 버퍼를 무효화하므로 목록을 먼저 만들고 붙인다.
            MarkUpdated(node);
            foreach (var e in edges)
            {
                MarkUpdated(e);
                if (m_Manager.HasComponent<Edge>(e))
                {
                    var edge = m_Manager.GetComponentData<Edge>(e);
                    MarkUpdated(edge.m_Start);
                    MarkUpdated(edge.m_End);
                }
            }
        }

        private void MarkUpdated(Entity e)
        {
            if (m_Manager.Exists(e) && !m_Manager.HasComponent<Updated>(e))
            {
                m_Manager.AddComponent<Updated>(e);
            }
        }
    }

    /// <summary>되돌리기용: 바꾸기 전 값.</summary>
    public sealed class EditRecord
    {
        public string Label;
        public readonly List<(Entity, Node)> Nodes = new List<(Entity, Node)>();
        public readonly List<(Entity, Curve)> Curves = new List<(Entity, Curve)>();
        /// <summary>교차로 기울임(시험)의 바꾸기 전 상태: had가 false면 기울이지 않은 상태였다.</summary>
        public readonly List<(Entity node, bool had, JunctionTilt tilt)> Tilts = new List<(Entity node, bool had, JunctionTilt tilt)>();
    }
}
