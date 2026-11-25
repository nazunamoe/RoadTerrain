using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using TerrainCore;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace RoadTerrainConform
{
    /// <summary>
    /// 도로 구간 선택형 도구(모드 A 1단계). 도로를 클릭해 고르고 Enter로 적용하면 주변 기반 높이맵을 도로 높이에 맞춘다.
    /// 지면 도로만 대상이다: 고가·터널(Elevation 또는 합성 플래그)은 처음부터 제외한다.
    /// </summary>
    public partial class ConformTool : ToolBaseSystem
    {
        public override string toolID => "RoadTerrainConform.Tool";

        public override PrefabBase GetPrefab() => null;

        public override bool TrySetPrefab(PrefabBase prefab) => false;

        private TerrainSystem m_Terrain;
        private WaterSystem m_Water;
        private OverlayRenderSystem m_Overlay;

        private readonly HashSet<Entity> m_Selected = new HashSet<Entity>();
        private readonly TerrainUndo m_Undo = new TerrainUndo(10);
        private Entity m_Hover;
        private bool m_UndoRequested;
        private ProxyAction m_ApplyKey;
        private ProxyAction m_UndoKey;
        private string m_LastSkipReason = string.Empty;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Water = World.GetOrCreateSystemManaged<WaterSystem>();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
        }

        public void Activate()
        {
            m_ToolSystem.activeTool = this;
        }

        public void RequestUndo() => m_UndoRequested = true;

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            secondaryApplyAction.shouldBeEnabled = true;
            var options = Mod.Options;
            if (options != null)
            {
                m_ApplyKey = options.GetAction(Setting.kApplyAction);
                m_UndoKey = options.GetAction(Setting.kUndoAction);
                if (m_ApplyKey != null)
                {
                    m_ApplyKey.shouldBeEnabled = true;
                }

                if (m_UndoKey != null)
                {
                    m_UndoKey.shouldBeEnabled = true;
                }
            }

            Mod.log.Info($"conform: 도구 시작 (선택 {m_Selected.Count}개, 되돌리기 {m_Undo.Count}개)");
        }

        protected override void OnStopRunning()
        {
            applyAction.shouldBeEnabled = false;
            secondaryApplyAction.shouldBeEnabled = false;
            if (m_ApplyKey != null)
            {
                m_ApplyKey.shouldBeEnabled = false;
            }

            if (m_UndoKey != null)
            {
                m_UndoKey.shouldBeEnabled = false;
            }

            m_Hover = Entity.Null;
            base.OnStopRunning();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            // 다른 도시의 선택·되돌리기 기록은 의미가 없다.
            m_Selected.Clear();
            m_Undo.Clear();
            m_Hover = Entity.Null;
        }

        protected override void OnDestroy()
        {
            m_Undo.Clear();
            base.OnDestroy();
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

            PruneSelection();

            // 마우스 아래 도로
            m_Hover = Entity.Null;
            bool overUi = Game.Input.InputManager.instance != null && Game.Input.InputManager.instance.mouseOverUI;
            if (!overUi && GetRaycastResult(out Entity hit, out RaycastHit _) && IsRoadEdge(hit))
            {
                m_Hover = hit;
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

            if (m_ApplyKey != null && m_ApplyKey.WasPressedThisFrame())
            {
                ApplySelection(options);
            }

            if (m_UndoRequested || (m_UndoKey != null && m_UndoKey.WasPressedThisFrame()))
            {
                m_UndoRequested = false;
                UndoLast();
            }

            DrawOverlay(options);
            return inputDeps;
        }

        private void PruneSelection()
        {
            if (m_Selected.Count == 0)
            {
                return;
            }

            var gone = new List<Entity>();
            foreach (var e in m_Selected)
            {
                if (!EntityManager.Exists(e) || !EntityManager.HasComponent<Curve>(e) || EntityManager.HasComponent<Deleted>(e))
                {
                    gone.Add(e);
                }
            }

            foreach (var e in gone)
            {
                m_Selected.Remove(e);
            }
        }

        private bool IsRoadEdge(Entity e)
        {
            return e != Entity.Null && EntityManager.Exists(e)
                && EntityManager.HasComponent<Edge>(e) && EntityManager.HasComponent<Curve>(e)
                && EntityManager.HasComponent<Road>(e) && !EntityManager.HasComponent<Temp>(e)
                && !EntityManager.HasComponent<Owner>(e); // 건물 부지 안 도로는 부지가 높이를 정한다
        }

        /// <summary>
        /// 도로 한 구간의 중심선 표본을 만든다. 지면 도로가 아니면 false(이유는 reason).
        /// 높이는 도로 곡선(Curve)의 값, 폭은 합성(NetCompositionData.m_Width)의 값이다.
        /// </summary>
        private bool TryBuildPath(Entity edge, out PathSample[] path, out Bezier4x3 curve, out float width, out string reason)
        {
            path = null;
            curve = default;
            width = 0f;
            reason = string.Empty;
            if (!IsRoadEdge(edge))
            {
                reason = "도로가 아님";
                return false;
            }

            if (EntityManager.HasComponent<Elevation>(edge))
            {
                float2 el = EntityManager.GetComponentData<Elevation>(edge).m_Elevation;
                if (math.any(math.abs(el) > 0.5f))
                {
                    reason = "고가/터널/경사 구간";
                    return false;
                }
            }

            if (!EntityManager.HasComponent<Composition>(edge))
            {
                reason = "합성 정보 없음";
                return false;
            }

            Entity composition = EntityManager.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !EntityManager.HasComponent<NetCompositionData>(composition))
            {
                reason = "합성 정보 없음";
                return false;
            }

            var data = EntityManager.GetComponentData<NetCompositionData>(composition);
            if ((data.m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) != 0)
            {
                reason = "고가/터널 합성";
                return false;
            }

            curve = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            width = data.m_Width;
            float length = MathUtils.Length(curve);
            int count = math.clamp((int)math.ceil(length / 4f) + 1, 3, 96);
            path = new PathSample[count];
            for (int i = 0; i < count; i++)
            {
                float3 pos = MathUtils.Position(curve, i / (float)(count - 1));
                path[i] = new PathSample { Pos = pos.xz, Y = pos.y, HalfWidth = width * 0.5f };
            }

            return true;
        }

        private void ApplySelection(Setting options)
        {
            if (m_Selected.Count == 0)
            {
                Mod.log.Info("conform: 선택한 도로가 없음");
                return;
            }

            var paths = new List<PathSample[]>();
            int skipped = 0;
            foreach (var e in m_Selected)
            {
                if (TryBuildPath(e, out var path, out _, out _, out string reason))
                {
                    paths.Add(path);
                }
                else
                {
                    skipped++;
                    Mod.log.Info($"conform: 제외 {e.Index} ({reason})");
                }
            }

            if (paths.Count == 0)
            {
                Mod.log.Info($"conform: 적용할 지면 도로가 없음 (제외 {skipped}개)");
                return;
            }

            var p = options.ToParams();
            var frame = HeightmapAccess.GetFrame(m_Terrain);
            if (!Conformer.GetWorldBounds(paths, p, out float2 min, out float2 max)
                || !frame.TryGetRegion(min, max, out int x, out int y, out int w, out int h))
            {
                Mod.log.Info("conform: 높이맵 범위 밖");
                return;
            }

            if (!HeightmapAccess.TryRead(m_Terrain, x, y, w, h, out ushort[] data))
            {
                Mod.log.Warn("conform: 높이맵 읽기 실패 — 아무것도 바꾸지 않음");
                return;
            }

            // 되돌리기용 조각은 쓰기 전에 기반 높이맵에서 떠 둔다(cascade가 아님).
            var snapshot = HeightSnapshot.Capture(m_Terrain, x, y, w, h, $"{paths.Count}개 도로");
            int changed = Conformer.Apply(frame, x, y, w, h, data, paths, p);
            if (changed == 0)
            {
                snapshot.Dispose();
                Mod.log.Info("conform: 바뀐 텍셀 없음 (이미 맞춰져 있음)");
                return;
            }

            m_Undo.Push(snapshot);
            HeightmapAccess.Write(m_Terrain, m_Water, frame, x, y, w, h, data);
            Mod.log.Info($"conform: 적용 — 도로 {paths.Count}개(제외 {skipped}), 영역 {w}x{h} 텍셀, 바뀐 텍셀 {changed}, 되돌리기 {m_Undo.Count}개");
            m_Selected.Clear();
        }

        private void UndoLast()
        {
            if (m_Undo.Pop(m_Terrain, m_Water))
            {
                Mod.log.Info($"conform: 되돌림 (남은 기록 {m_Undo.Count}개)");
            }
            else
            {
                Mod.log.Info("conform: 되돌릴 기록이 없음");
            }
        }

        private void DrawOverlay(Setting options)
        {
            var buffer = m_Overlay.GetBuffer(out JobHandle dependency);
            dependency.Complete();
            var p = options.ToParams();
            float reach = (p.Margin + p.Falloff) * 2f;

            var fillOuter = new Color(0.31f, 0.76f, 0.97f, 0.12f);
            var lineInner = new Color(0.31f, 0.76f, 0.97f, 0.85f);
            var skipColor = new Color(0.95f, 0.45f, 0.35f, 0.7f);
            var hoverColor = new Color(1f, 1f, 1f, 0.6f);

            foreach (var e in m_Selected)
            {
                if (TryBuildPath(e, out _, out var curve, out float width, out string reason))
                {
                    // 영향 범위(옅게) + 도로 폭(진하게)
                    buffer.DrawCurve(fillOuter, fillOuter, 0f, OverlayRenderSystem.StyleFlags.Projected, curve, width + reach, new float2(0f));
                    buffer.DrawCurve(lineInner, lineInner, 0f, OverlayRenderSystem.StyleFlags.Projected, curve, width, new float2(0f));
                }
                else
                {
                    var c = EntityManager.GetComponentData<Curve>(e).m_Bezier;
                    buffer.DrawCurve(skipColor, skipColor, 0f, OverlayRenderSystem.StyleFlags.Projected, c, 4f, new float2(0f));
                    if (reason != m_LastSkipReason)
                    {
                        m_LastSkipReason = reason;
                        Mod.log.Info($"conform: 선택됐지만 적용 불가 ({reason})");
                    }
                }
            }

            if (m_Hover != Entity.Null && !m_Selected.Contains(m_Hover))
            {
                var c = EntityManager.GetComponentData<Curve>(m_Hover).m_Bezier;
                buffer.DrawCurve(hoverColor, hoverColor, 0f, OverlayRenderSystem.StyleFlags.Projected, c, 3f, new float2(0f));
            }

            m_Overlay.AddBufferWriter(default);
        }
    }

    /// <summary>켜기/끄기 단축키 처리. 도구가 꺼져 있어도 키를 받아야 해서 도구 밖에 둔다.</summary>
    public partial class ConformControlSystem : Game.GameSystemBase
    {
        private ProxyAction m_ToggleAction;
        private ToolSystem m_ToolSystem;
        private ConformTool m_Tool;
        private DefaultToolSystem m_Default;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Tool = World.GetOrCreateSystemManaged<ConformTool>();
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
