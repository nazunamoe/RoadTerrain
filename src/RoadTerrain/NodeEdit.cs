using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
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
        /// 노드 앞뒤 도로가 노드 높이에서 수평으로 출발하도록 가까운 제어점을 노드 높이 쪽으로 당긴다(strength 0~1).
        /// 경사로가 수평 교차로로 들어가는 곳의 꺾임(턱)을 부드럽게 한다.
        /// </summary>
        public void SmoothEntry(Entity node, float strength)
        {
            strength = math.saturate(strength);
            foreach (var ce in m_Manager.GetBuffer<ConnectedEdge>(node))
            {
                var edge = m_Manager.GetComponentData<Edge>(ce.m_Edge);
                var c = GetCurve(ce.m_Edge);
                var b = c.m_Bezier;
                if (edge.m_Start == node)
                {
                    b.b.y = math.lerp(b.b.y, b.a.y, strength);
                }

                if (edge.m_End == node)
                {
                    b.c.y = math.lerp(b.c.y, b.d.y, strength);
                }

                c.m_Bezier = b;
                m_Curves[ce.m_Edge] = c;
            }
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
            if (m_Nodes.Count == 0 && m_Curves.Count == 0)
            {
                return null;
            }

            var record = new EditRecord { Label = label };
            foreach (var kv in m_Nodes)
            {
                record.Nodes.Add((kv.Key, m_OriginalNodes[kv.Key]));
                m_Manager.SetComponentData(kv.Key, kv.Value);
                MarkUpdated(kv.Key);
            }

            foreach (var kv in m_Curves)
            {
                var c = kv.Value;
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

            return record;
        }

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
    }
}
