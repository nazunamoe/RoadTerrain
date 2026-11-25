using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace NodeHeightControl
{
    /// <summary>
    /// 모드 B 1단계 도구: 노드를 클릭해 고르고, 높이 올리기/내리기, 진입 구간 다듬기, 일정 경사 맞추기를 한다.
    /// 지면 노드만 대상이다(고가·터널 제외).
    /// </summary>
    public partial class NodeTool : ToolBaseSystem
    {
        public override string toolID => "NodeHeightControl.Tool";

        public override PrefabBase GetPrefab() => null;

        public override bool TrySetPrefab(PrefabBase prefab) => false;

        private OverlayRenderSystem m_Overlay;
        private readonly List<Entity> m_Selected = new List<Entity>(); // 클릭한 순서가 곧 "시작→끝" 순서
        private readonly List<EditRecord> m_History = new List<EditRecord>();
        private Entity m_Hover;
        private ProxyAction m_RaiseKey, m_LowerKey, m_SmoothKey, m_SlopeKey, m_UndoKey;
        private bool m_UndoRequested;
        private const int kHistory = 20;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
        }

        public void Activate() => m_ToolSystem.activeTool = this;

        public void RequestUndo() => m_UndoRequested = true;

        private ProxyAction Key(Setting o, string name)
        {
            var a = o.GetAction(name);
            if (a != null)
            {
                a.shouldBeEnabled = true;
            }

            return a;
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            secondaryApplyAction.shouldBeEnabled = true;
            var o = Mod.Options;
            if (o != null)
            {
                m_RaiseKey = Key(o, Setting.kRaiseAction);
                m_LowerKey = Key(o, Setting.kLowerAction);
                m_SmoothKey = Key(o, Setting.kSmoothAction);
                m_SlopeKey = Key(o, Setting.kSlopeAction);
                m_UndoKey = Key(o, Setting.kUndoAction);
            }

            Mod.log.Info($"nodes: 도구 시작 (선택 {m_Selected.Count}개, 되돌리기 {m_History.Count}개)");
        }

        protected override void OnStopRunning()
        {
            applyAction.shouldBeEnabled = false;
            secondaryApplyAction.shouldBeEnabled = false;
            foreach (var a in new[] { m_RaiseKey, m_LowerKey, m_SmoothKey, m_SlopeKey, m_UndoKey })
            {
                if (a != null)
                {
                    a.shouldBeEnabled = false;
                }
            }

            m_Hover = Entity.Null;
            base.OnStopRunning();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Selected.Clear();
            m_History.Clear();
            m_Hover = Entity.Null;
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

            m_Hover = Entity.Null;
            bool overUi = Game.Input.InputManager.instance != null && Game.Input.InputManager.instance.mouseOverUI;
            if (!overUi && GetRaycastResult(out Entity hit, out RaycastHit info))
            {
                m_Hover = ResolveNode(hit, info);
            }

            if (applyAction.WasPressedThisFrame() && !overUi && m_Hover != Entity.Null)
            {
                if (!m_Selected.Remove(m_Hover))
                {
                    m_Selected.Add(m_Hover);
                }
            }

            if (secondaryApplyAction.WasPressedThisFrame())
            {
                if (m_Selected.Count > 0)
                {
                    m_Selected.Clear();
                }
                else
                {
                    m_ToolSystem.activeTool = m_DefaultToolSystem;
                    return inputDeps;
                }
            }

            if (Pressed(m_RaiseKey))
            {
                Raise(options.HeightStep);
            }

            if (Pressed(m_LowerKey))
            {
                Raise(-options.HeightStep);
            }

            if (Pressed(m_SmoothKey))
            {
                SmoothEntry(options.SmoothStrength);
            }

            if (Pressed(m_SlopeKey))
            {
                ConstantSlope();
            }

            if (m_UndoRequested || Pressed(m_UndoKey))
            {
                m_UndoRequested = false;
                Undo();
            }

            DrawOverlay();
            return inputDeps;
        }

        // 노드 영역을 가리키면 레이캐스트가 노드 엔티티를 돌려준다(확인: Game.Net.RaycastJobs). 도로 몸통을 가리키면 도로이므로, 끝 노드가 가까우면 그 노드로 본다.
        private Entity ResolveNode(Entity hit, RaycastHit info)
        {
            if (IsNode(hit))
            {
                return hit;
            }

            if (hit != Entity.Null && EntityManager.Exists(hit) && EntityManager.HasComponent<Edge>(hit))
            {
                var edge = EntityManager.GetComponentData<Edge>(hit);
                foreach (var n in new[] { edge.m_Start, edge.m_End })
                {
                    if (IsNode(n) && math.distance(EntityManager.GetComponentData<Node>(n).m_Position.xz, info.m_HitPosition.xz) <= 6f)
                    {
                        return n;
                    }
                }
            }

            return Entity.Null;
        }

        private static bool Pressed(ProxyAction a) => a != null && a.WasPressedThisFrame();

        private bool IsNode(Entity e) => e != Entity.Null && EntityManager.Exists(e) && EntityManager.HasComponent<Node>(e) && !EntityManager.HasComponent<Edge>(e) && !EntityManager.HasComponent<Temp>(e);

        private List<Entity> EditableSelection(NodeEdit edit)
        {
            var list = new List<Entity>();
            foreach (var n in m_Selected)
            {
                if (edit.IsEditableNode(n, out string reason))
                {
                    list.Add(n);
                }
                else
                {
                    Mod.log.Info($"nodes: 제외 {n.Index} ({reason})");
                }
            }

            return list;
        }

        private void Push(EditRecord record)
        {
            if (record == null)
            {
                return;
            }

            m_History.Add(record);
            while (m_History.Count > kHistory)
            {
                m_History.RemoveAt(0);
            }
        }

        private void Raise(float dy)
        {
            var edit = new NodeEdit(EntityManager);
            var nodes = EditableSelection(edit);
            if (nodes.Count == 0)
            {
                Mod.log.Info("nodes: 선택한 노드가 없음");
                return;
            }

            foreach (var n in nodes)
            {
                edit.Shift(n, dy);
            }

            Push(edit.Commit($"높이 {dy:+0.0;-0.0}m x{nodes.Count}"));
            Mod.log.Info($"nodes: 노드 {nodes.Count}개 높이 {dy:+0.0;-0.0} m (되돌리기 {m_History.Count}개)");
        }

        private void SmoothEntry(float strength)
        {
            var edit = new NodeEdit(EntityManager);
            var nodes = EditableSelection(edit);
            if (nodes.Count == 0)
            {
                Mod.log.Info("nodes: 선택한 노드가 없음");
                return;
            }

            foreach (var n in nodes)
            {
                edit.SmoothEntry(n, strength);
            }

            Push(edit.Commit($"진입 다듬기 x{nodes.Count}"));
            Mod.log.Info($"nodes: 노드 {nodes.Count}개 진입 구간 다듬기 (강도 {strength:0.00})");
        }

        private void ConstantSlope()
        {
            if (m_Selected.Count < 2)
            {
                Mod.log.Info("nodes: 일정 경사에는 노드 2개 이상 필요(고른 순서대로 경유)");
                return;
            }

            var edit = new NodeEdit(EntityManager);
            var nodes = EditableSelection(edit);
            if (nodes.Count < 2)
            {
                Mod.log.Info("nodes: 적용할 수 있는 노드가 2개 미만");
                return;
            }

            if (!edit.ConstantSlope(nodes, out int edges))
            {
                edit.Discard();
                Mod.log.Info("nodes: 두 노드를 잇는 도로 경로를 찾지 못함");
                return;
            }

            Push(edit.Commit($"일정 경사 도로 {edges}개"));
            Mod.log.Info($"nodes: 일정 경사 맞춤 — 도로 {edges}개 구간 (되돌리기 {m_History.Count}개)");
        }

        private void Undo()
        {
            if (m_History.Count == 0)
            {
                Mod.log.Info("nodes: 되돌릴 기록이 없음");
                return;
            }

            var record = m_History[m_History.Count - 1];
            m_History.RemoveAt(m_History.Count - 1);
            new NodeEdit(EntityManager).Undo(record);
            Mod.log.Info($"nodes: 되돌림 ({record.Label}, 남은 기록 {m_History.Count}개)");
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

    /// <summary>켜기/끄기 단축키 처리(도구가 꺼져 있어도 키를 받아야 해서 도구 밖에 둔다).</summary>
    public partial class NodeControlSystem : Game.GameSystemBase
    {
        private ProxyAction m_ToggleAction;
        private ToolSystem m_ToolSystem;
        private NodeTool m_Tool;
        private DefaultToolSystem m_Default;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Tool = World.GetOrCreateSystemManaged<NodeTool>();
            m_Default = World.GetOrCreateSystemManaged<DefaultToolSystem>();
        }

        protected override void OnUpdate()
        {
            var options = Mod.Options;
            if (options == null)
            {
                return;
            }

            if (m_ToggleAction == null)
            {
                m_ToggleAction = options.GetAction(Setting.kToggleAction);
                if (m_ToggleAction != null)
                {
                    m_ToggleAction.shouldBeEnabled = true;
                }
            }

            if (m_ToggleAction != null && m_ToggleAction.WasPressedThisFrame() && Game.SceneFlow.GameManager.instance.gameMode == Game.GameMode.Game)
            {
                if (m_ToolSystem.activeTool == m_Tool)
                {
                    m_ToolSystem.activeTool = m_Default;
                }
                else
                {
                    m_Tool.Activate();
                }
            }
        }
    }
}
