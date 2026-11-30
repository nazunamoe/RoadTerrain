using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using TerrainCore;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace RoadTerrain
{
    /// <summary>
    /// 노드 높이 도구: 노드를 클릭해 고르고, 높이 올리기/내리기, 교차로를 지형 경사에 붙이기, 일정 경사 맞추기를 한다.
    /// 지면 노드만 대상이다(고가·터널 제외).
    /// </summary>
    public partial class NodeTool : PanelTool
    {
        public override string toolID => "RoadTerrain.Nodes";

        /// <summary>마우스 아래 대상을 어떻게 찾았는지. 노드 선택이 안 될 때 원인을 가리는 데 쓴다.</summary>
        private enum HoverKind
        {
            Nothing,
            NodeDirect,   // 레이캐스트가 노드를 돌려줌
            NodeNearEnd,  // 도로 몸통이지만 끝 노드가 가까움
            RoadNoNode,   // 도로 몸통, 가까운 노드 없음
            Other,        // 노드도 도로도 아님
        }

        private const float kNearEnd = 6f;
        private const int kHistory = 20;

        private OverlayRenderSystem m_Overlay;
        private TerrainSystem m_Terrain;
        private readonly List<Entity> m_Selected = new List<Entity>(); // 클릭한 순서가 곧 "시작→끝" 순서
        private readonly List<EditRecord> m_History = new List<EditRecord>();
        private Entity m_Hover;
        private HoverKind m_HoverKind;
        private Entity m_LoggedHit;
        private HoverKind m_LoggedKind;
        private ProxyAction m_RaiseKey, m_LowerKey, m_SmoothKey, m_SlopeKey, m_UndoKey;
        private bool m_RaiseRequested, m_LowerRequested, m_SmoothRequested, m_SlopeRequested, m_TiltRequested, m_UntiltRequested;
        private JunctionTiltSystem m_Tilt;

        public override int SelectedCount => m_Selected.Count;

        public override int UndoCount => m_History.Count;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Tilt = World.GetOrCreateSystemManaged<JunctionTiltSystem>();
        }

        public void RequestRaise() => m_RaiseRequested = true;

        public void RequestLower() => m_LowerRequested = true;

        // "Smooth" 이름(요청·단축키·설정)은 저장된 설정 파일과 이어지도록 남겨 두었다. 하는 일은 "지형 경사에 붙이기"다.
        public void RequestSmooth() => m_SmoothRequested = true;

        public void RequestSlope() => m_SlopeRequested = true;

        public void RequestTilt() => m_TiltRequested = true;

        public void RequestUntilt() => m_UntiltRequested = true;

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            m_RaiseKey = EnableKey(Setting.kRaiseAction);
            m_LowerKey = EnableKey(Setting.kLowerAction);
            m_SmoothKey = EnableKey(Setting.kSmoothAction);
            m_SlopeKey = EnableKey(Setting.kSlopeAction);
            m_UndoKey = EnableKey(Setting.kNodeUndoAction);
            m_LoggedKind = HoverKind.Nothing;
            m_LoggedHit = Entity.Null;
            Mod.log.Info($"{toolID}: 도구 시작 (선택 {m_Selected.Count}개, 되돌리기 {m_History.Count}개)");
        }

        protected override void OnStopRunning()
        {
            DisableKeys(m_RaiseKey, m_LowerKey, m_SmoothKey, m_SlopeKey, m_UndoKey);
            m_RaiseRequested = m_LowerRequested = m_SmoothRequested = m_SlopeRequested = m_TiltRequested = m_UntiltRequested = false;
            m_Hover = Entity.Null;
            Mod.log.Info($"{toolID}: 도구 종료");
            base.OnStopRunning();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Selected.Clear();
            m_History.Clear();
            m_Hover = Entity.Null;
            ResetPanelState();
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Net;
            m_ToolRaycastSystem.netLayerMask = Layer.Road;
            m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
        }

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
            applyMode = ApplyMode.None;
            var options = Mod.Options;
            if (options == null)
            {
                return inputDeps;
            }

            m_Selected.RemoveAll(e => !EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e) || !EntityManager.HasComponent<Node>(e));

            bool overUi = MouseOverUI;
            UpdateHover(overUi);

            if (applyAction.WasPressedThisFrame() && !overUi)
            {
                Click();
            }

            if (secondaryApplyAction.WasPressedThisFrame() && !overUi)
            {
                if (m_Selected.Count > 0)
                {
                    ClearSelection();
                }
                else
                {
                    m_ToolSystem.activeTool = m_DefaultToolSystem;
                    return inputDeps;
                }
            }

            if (TakeClearRequest())
            {
                ClearSelection();
            }

            // |: 요청은 키 입력과 상관없이 항상 비운다.
            if (Take(ref m_RaiseRequested) | Pressed(m_RaiseKey))
            {
                Raise(options.HeightStep);
            }

            if (Take(ref m_LowerRequested) | Pressed(m_LowerKey))
            {
                Raise(-options.HeightStep);
            }

            if (Take(ref m_SmoothRequested) | Pressed(m_SmoothKey))
            {
                FitToTerrain(options.SmoothStrength, null);
            }

            if (Take(ref m_TiltRequested))
            {
                // 통째로 기울일 때는 도로의 진입 경사도 평면에 그대로 맞춘다(강도 설정을 쓰지 않는다).
                FitToTerrain(1f, options.TiltReach / 100f);
            }

            if (Take(ref m_UntiltRequested))
            {
                Untilt();
            }

            if (Take(ref m_SlopeRequested) | Pressed(m_SlopeKey))
            {
                ConstantSlope();
            }

            if (TakeUndoRequest() | Pressed(m_UndoKey))
            {
                Undo();
            }

            UpdateSelectionState();
            DrawOverlay();
            return inputDeps;
        }

        private void Click()
        {
            if (m_Hover == Entity.Null)
            {
                Note("No node here. Point at a road end or a junction.", "여기에는 고를 노드가 없습니다. 도로 끝이나 교차로를 가리키세요.", true);
            }
            else if (m_Selected.Remove(m_Hover))
            {
                Note($"Node deselected ({m_Selected.Count} selected)", $"노드 선택 해제 (선택 {m_Selected.Count}개)");
            }
            else
            {
                m_Selected.Add(m_Hover);
                Note($"Node selected ({m_Selected.Count} selected)", $"노드 선택 (선택 {m_Selected.Count}개)");
            }
        }

        private void ClearSelection()
        {
            m_Selected.Clear();
            Note("Selection cleared", "선택을 비웠습니다");
        }

        private void UpdateHover(bool overUi)
        {
            m_Hover = Entity.Null;
            m_HoverKind = HoverKind.Nothing;
            Entity hit = Entity.Null;
            RaycastHit info = default;
            if (!overUi && GetRaycastResult(out hit, out info))
            {
                m_Hover = ResolveNode(hit, info, out m_HoverKind);
            }

            HoverSelectable = m_Hover != Entity.Null;
            switch (m_HoverKind)
            {
                case HoverKind.NodeDirect:
                    HoverText = Mod.Text("node", "노드");
                    break;
                case HoverKind.NodeNearEnd:
                    HoverText = Mod.Text("node (near the road end)", "노드 (도로 끝 근처)");
                    break;
                case HoverKind.RoadNoNode:
                    HoverText = Mod.Text("road body - no node nearby", "도로 몸통 - 근처에 노드 없음");
                    break;
                case HoverKind.Other:
                    HoverText = Mod.Text("not a road node", "도로 노드가 아님");
                    break;
                default:
                    HoverText = Mod.Text("nothing", "대상 없음");
                    break;
            }

            if (m_Hover != Entity.Null && !new NodeEdit(EntityManager).IsEditableNode(m_Hover, out NodeSkip skip))
            {
                HoverText += Mod.Text(" - cannot be edited: ", " - 편집 불가: ") + Describe(skip);
            }

            // 진단 로그: 대상이나 찾은 방식이 바뀔 때만 남긴다. UI 위에 있는 동안은 남기지 않는다.
            if (!overUi && (m_HoverKind != m_LoggedKind || hit != m_LoggedHit))
            {
                m_LoggedKind = m_HoverKind;
                m_LoggedHit = hit;
                if (m_HoverKind != HoverKind.Nothing)
                {
                    Mod.log.Info($"{toolID}: 마우스 {m_HoverKind} (owner {Kind(hit)}, hitEntity {Kind(info.m_HitEntity)}, 노드 {m_Hover.Index})");
                }
            }
        }

        private string Kind(Entity e)
        {
            if (e == Entity.Null || !EntityManager.Exists(e))
            {
                return "없음";
            }

            string kind = EntityManager.HasComponent<Edge>(e) ? "edge" : EntityManager.HasComponent<Node>(e) ? "node" : "기타";
            return $"{kind} {e.Index}{(EntityManager.HasComponent<Temp>(e) ? " temp" : string.Empty)}";
        }

        // 노드 영역을 가리키면 레이캐스트의 owner가 노드다(Game.Net.RaycastJobs.CheckSegment). 도로 몸통이면 도로이므로, 끝 노드가 가까우면 그 노드로 본다.
        private Entity ResolveNode(Entity hit, RaycastHit info, out HoverKind kind)
        {
            if (IsNode(hit))
            {
                kind = HoverKind.NodeDirect;
                return hit;
            }

            if (hit != Entity.Null && EntityManager.Exists(hit) && EntityManager.HasComponent<Edge>(hit))
            {
                var edge = EntityManager.GetComponentData<Edge>(hit);
                Entity best = Entity.Null;
                float bestDistance = kNearEnd;
                foreach (var n in new[] { edge.m_Start, edge.m_End })
                {
                    if (!IsNode(n))
                    {
                        continue;
                    }

                    float d = math.distance(EntityManager.GetComponentData<Node>(n).m_Position.xz, info.m_HitPosition.xz);
                    if (d <= bestDistance)
                    {
                        best = n;
                        bestDistance = d;
                    }
                }

                kind = best != Entity.Null ? HoverKind.NodeNearEnd : HoverKind.RoadNoNode;
                return best;
            }

            kind = HoverKind.Other;
            return Entity.Null;
        }

        private bool IsNode(Entity e) => e != Entity.Null && EntityManager.Exists(e) && EntityManager.HasComponent<Node>(e) && !EntityManager.HasComponent<Edge>(e) && !EntityManager.HasComponent<Temp>(e);

        private static string Describe(NodeSkip skip)
        {
            switch (skip)
            {
                case NodeSkip.NotNode:
                    return Mod.Text("not a node", "노드가 아님");
                case NodeSkip.Owned:
                    return Mod.Text("belongs to a building lot", "건물 부지 소유 노드");
                case NodeSkip.Elevated:
                    return Mod.Text("elevated or tunnel node", "고가·터널 노드");
                case NodeSkip.NoRoad:
                    return Mod.Text("no connected road", "연결된 도로 없음");
                case NodeSkip.OwnedRoad:
                    return Mod.Text("connected to a building lot road", "건물 부지 도로와 연결됨");
                case NodeSkip.ElevatedRoad:
                    return Mod.Text("connected to an elevated or tunnel road", "고가·터널 도로와 연결됨");
                case NodeSkip.FlatJunction:
                    return Mod.Text("the game keeps this junction flat (roundabout, level crossing)", "게임이 평평하게 두는 교차로(회전교차로·건널목 등)");
                default:
                    return string.Empty;
            }
        }

        private void UpdateSelectionState()
        {
            var edit = new NodeEdit(EntityManager);
            int ready = 0;
            string skipText = string.Empty;
            foreach (var n in m_Selected)
            {
                if (edit.IsEditableNode(n, out NodeSkip skip))
                {
                    ready++;
                }
                else if (skipText.Length == 0)
                {
                    skipText = Describe(skip);
                }
            }

            ReadyCount = ready;
            SkipText = skipText;
        }

        /// <summary>선택한 노드 가운데 편집할 수 있는 것. 부족하면 이유를 패널에 알린다.</summary>
        private List<Entity> EditableSelection(NodeEdit edit, int required)
        {
            if (m_Selected.Count < required)
            {
                if (required > 1)
                {
                    Note("Constant slope needs 2 or more nodes (clicked in order)", "일정 경사에는 노드 2개 이상이 필요합니다(지나갈 순서대로 클릭)", true);
                }
                else
                {
                    Note("Select a node first", "먼저 노드를 클릭해 고르세요", true);
                }

                return null;
            }

            var list = new List<Entity>();
            string reason = string.Empty;
            foreach (var n in m_Selected)
            {
                if (edit.IsEditableNode(n, out NodeSkip skip))
                {
                    list.Add(n);
                }
                else
                {
                    reason = Describe(skip);
                    Mod.log.Info($"{toolID}: 제외 {n.Index} ({skip})");
                }
            }

            if (list.Count < required)
            {
                Note($"Not enough editable nodes: {reason}", $"편집할 수 있는 노드가 부족합니다: {reason}", true);
                return null;
            }

            return list;
        }

        /// <summary>되돌리기 기록에 넣는다. 바뀐 것이 없으면(record == null) 알리고 false.</summary>
        private bool Push(EditRecord record)
        {
            if (record == null)
            {
                Note("Nothing changed: it is already like that", "바뀐 것이 없습니다. 이미 그 상태입니다.");
                return false;
            }

            m_History.Add(record);
            while (m_History.Count > kHistory)
            {
                m_History.RemoveAt(0);
            }

            return true;
        }

        private void Raise(float dy)
        {
            var edit = new NodeEdit(EntityManager);
            var nodes = EditableSelection(edit, 1);
            if (nodes == null)
            {
                return;
            }

            foreach (var n in nodes)
            {
                edit.Shift(n, dy);
            }

            if (!Push(edit.Commit($"높이 {dy:+0.0;-0.0}m x{nodes.Count}")))
            {
                return;
            }

            int skipped = m_Selected.Count - nodes.Count;
            string skippedEn = skipped > 0 ? $", {skipped} skipped" : string.Empty;
            string skippedKo = skipped > 0 ? $", {skipped}개 제외" : string.Empty;
            Note($"Moved {nodes.Count} node(s) by {dy:+0.0;-0.0} m{skippedEn}", $"노드 {nodes.Count}개를 {dy:+0.0;-0.0} m 옮겼습니다{skippedKo}");
        }

        /// <summary>
        /// 선택한 교차로를 기반 높이맵(도로를 놓기 전의 지형)에 맞춘 평면에 붙인다.
        /// tiltReach가 있으면(시험) 저장 데이터를 맞춘 뒤 교차로 형상도 폭 방향까지 그 평면으로 기울이고,
        /// 그 값(0~1)만큼의 범위로 연결 도로에 이어 준다.
        /// </summary>
        private void FitToTerrain(float strength, float? tiltReach)
        {
            bool tilt = tiltReach.HasValue;
            var edit = new NodeEdit(EntityManager);
            var nodes = EditableSelection(edit, 1);
            if (nodes == null)
            {
                return;
            }

            var frame = HeightmapAccess.GetFrame(m_Terrain);
            int done = 0;
            int limited = 0;
            float steepest = 0f;
            float largest = 0f;
            string reason = string.Empty;
            var tilts = new List<(Entity node, float2 gradient)>();
            foreach (var n in nodes)
            {
                if (!edit.IsFittableNode(n, out NodeSkip skip))
                {
                    reason = Describe(skip);
                    Mod.log.Info($"{toolID}: 지형 붙이기 제외 {n.Index} ({skip})");
                    continue;
                }

                float3 position = EntityManager.GetComponentData<Node>(n).m_Position;
                float radius = edit.FitRadius(n);
                if (!frame.TryGetRegion(position.xz - radius, position.xz + radius, out int x, out int y, out int w, out int h)
                    || !HeightmapAccess.TryRead(m_Terrain, x, y, w, h, out ushort[] data)
                    || !PlaneFit.TryFit(frame, x, y, w, h, data, position.xz, radius, out GroundPlane plane))
                {
                    reason = Mod.Text("could not read the terrain", "지형을 읽지 못했습니다");
                    Mod.log.Warn($"{toolID}: 지형 붙이기 실패 {n.Index} (반경 {radius:0.0} m)");
                    continue;
                }

                float2 gradient = plane.Gradient;
                float slope = math.length(gradient);
                float limit = edit.MaxSlope(n);
                if (slope > limit)
                {
                    gradient *= limit / slope;
                    limited++;
                }

                Mod.log.Info(
                    $"{toolID}: 지형 붙이기 노드 {n.Index} 반경 {radius:0.0} m, 표본 {plane.Samples}, 지형 경사 {slope * 100f:0.0}% (제한 {(limit < float.MaxValue ? $"{limit * 100f:0}%" : "없음")}), " +
                    $"오르막 방향({gradient.x:0.000},{gradient.y:0.000}), 평면 − 노드 높이 {plane.Height - position.y:+0.00;-0.00} m, 평면과 지형 최대 차 {plane.MaxResidual:0.00} m" +
                    edit.DescribeFit(n, plane.Height, gradient));

                largest = math.max(largest, edit.FitToPlane(n, plane.Height, gradient, strength));
                steepest = math.max(steepest, math.length(gradient));
                tilts.Add((n, gradient));
                done++;
            }

            if (done == 0)
            {
                Note($"Nothing fitted: {reason}", $"붙이지 못했습니다: {reason}", true);
                return;
            }

            var record = edit.Commit(tilt ? $"통째로 기울이기 x{done}" : $"지형 붙이기 x{done}");
            if (tilt)
            {
                foreach (var (n, gradient) in tilts)
                {
                    var wanted = new JunctionTilt { Gradient = gradient, Reach = tiltReach.Value };
                    bool had = m_Tilt.TryGet(n, out JunctionTilt previous);
                    if (had && previous.Same(wanted))
                    {
                        continue;
                    }

                    record = record ?? new EditRecord { Label = $"통째로 기울이기 x{done}" };
                    record.Tilts.Add((n, had, previous));
                    m_Tilt.Set(n, wanted);
                    edit.Touch(n);
                }
            }

            if (record == null)
            {
                Note(
                    $"Nothing changed: already matches the terrain slope ({steepest * 100f:0.0}%)",
                    $"바뀐 것이 없습니다. 이미 지형 경사({steepest * 100f:0.0}%)와 같습니다.");
                return;
            }

            Push(record);
            int skipped = m_Selected.Count - done;
            // 교차로 높이 변화와 진입 경사의 이동은 크기가 많이 다르므로, 먼 제어점 값임을 알 수 있게 적는다.
            string en = tilt
                ? $"Tilted {done} junction(s) at {steepest * 100f:0.0}%, reach {tiltReach.Value * 100f:0}% (test: not saved, gone after reload)"
                : $"Fitted {done} node(s): slope {steepest * 100f:0.0}%, road shape moved up to {largest:0.00} m (away from the junction)";
            string ko = tilt
                ? $"교차로 {done}개를 {steepest * 100f:0.0}%로 통째로 기울였습니다, 범위 {tiltReach.Value * 100f:0}% (시험: 저장되지 않아 다시 불러오면 풀립니다)"
                : $"노드 {done}개를 지형에 붙였습니다: 경사 {steepest * 100f:0.0}%, 도로 모양 기준점 최대 {largest:0.00} m 이동(교차로에서 떨어진 곳)";
            if (limited > 0)
            {
                en += " (limited to the road's maximum slope)";
                ko += " (도로 최대 경사로 제한)";
            }

            if (skipped > 0)
            {
                en += $", {skipped} skipped";
                ko += $", {skipped}개 제외";
            }

            Note(en, ko);
        }

        /// <summary>
        /// 선택한 노드의 기울임을 풀고 형상·차선을 게임이 다시 계산하게 한다.
        /// 기울이지 않은 노드도 다시 계산시킨다(기울인 채 저장한 세이브에서 차선이 어긋난 곳을 고치는 용도).
        /// </summary>
        private void Untilt()
        {
            if (m_Selected.Count == 0)
            {
                Note("Select a node first", "먼저 노드를 클릭해 고르세요", true);
                return;
            }

            var edit = new NodeEdit(EntityManager);
            var record = new EditRecord { Label = "기울임 풀기" };
            foreach (var n in m_Selected)
            {
                if (m_Tilt.TryGet(n, out JunctionTilt current))
                {
                    record.Tilts.Add((n, true, current));
                    m_Tilt.Remove(n);
                }

                edit.Touch(n);
            }

            if (record.Tilts.Count > 0)
            {
                Push(record);
                Note($"Removed the tilt of {record.Tilts.Count} junction(s)", $"교차로 {record.Tilts.Count}개의 기울임을 풀었습니다");
            }
            else
            {
                Note($"Recalculated {m_Selected.Count} node(s) (none was tilted)", $"기울인 곳은 없었고, 노드 {m_Selected.Count}개를 다시 계산했습니다");
            }
        }

        private void ConstantSlope()
        {
            var edit = new NodeEdit(EntityManager);
            var nodes = EditableSelection(edit, 2);
            if (nodes == null)
            {
                return;
            }

            if (!edit.ConstantSlope(nodes, out int edges))
            {
                edit.Discard();
                Note("No road path found between the selected nodes", "고른 노드를 잇는 도로 경로를 찾지 못했습니다", true);
                return;
            }

            if (!Push(edit.Commit($"일정 경사 도로 {edges}개")))
            {
                return;
            }

            Note($"Constant slope over {edges} road segment(s)", $"도로 {edges}개 구간을 일정한 경사로 맞췄습니다");
        }

        private void Undo()
        {
            if (m_History.Count == 0)
            {
                Note("Nothing to undo", "되돌릴 기록이 없습니다", true);
                return;
            }

            var record = m_History[m_History.Count - 1];
            m_History.RemoveAt(m_History.Count - 1);
            var edit = new NodeEdit(EntityManager);
            edit.Undo(record);
            foreach (var (node, had, previous) in record.Tilts)
            {
                if (had)
                {
                    m_Tilt.Set(node, previous);
                }
                else
                {
                    m_Tilt.Remove(node);
                }

                edit.Touch(node);
            }

            Mod.log.Info($"{toolID}: 되돌린 기록 {record.Label}");
            Note($"Heights restored ({m_History.Count} more to undo)", $"높이를 되돌렸습니다 (남은 기록 {m_History.Count}개)");
        }

        private void DrawOverlay()
        {
            var buffer = m_Overlay.GetBuffer(out JobHandle dependency);
            dependency.Complete();
            var selected = new Color(0.31f, 0.76f, 0.97f, 0.95f);
            var selectedFill = new Color(0.31f, 0.76f, 0.97f, 0.25f);
            var link = new Color(0.31f, 0.76f, 0.97f, 0.6f);

            for (int i = 0; i < m_Selected.Count; i++)
            {
                float3 p = EntityManager.GetComponentData<Node>(m_Selected[i]).m_Position;
                buffer.DrawCircle(selected, selectedFill, 0.4f, OverlayRenderSystem.StyleFlags.Projected, new float2(0f, 1f), p, 5f);
                if (i > 0)
                {
                    float3 q = EntityManager.GetComponentData<Node>(m_Selected[i - 1]).m_Position;
                    buffer.DrawLine(link, link, 0f, OverlayRenderSystem.StyleFlags.Projected, new Line3.Segment(q, p), 0.8f, new float2(0f));
                }
            }

            if (m_Hover != Entity.Null && !m_Selected.Contains(m_Hover))
            {
                float3 p = EntityManager.GetComponentData<Node>(m_Hover).m_Position;
                var white = new Color(1f, 1f, 1f, 0.8f);
                buffer.DrawCircle(white, new Color(1f, 1f, 1f, 0.12f), 0.3f, OverlayRenderSystem.StyleFlags.Projected, new float2(0f, 1f), p, 4f);
            }

            m_Overlay.AddBufferWriter(default);
        }
    }
}
