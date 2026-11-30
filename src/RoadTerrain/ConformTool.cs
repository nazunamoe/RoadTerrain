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

namespace RoadTerrain
{
    /// <summary>
    /// 도로 구간 선택형 도구(지형 맞춤). 도로를 클릭해 고르고 적용하면 주변 기반 높이맵을 도로 높이에 맞춘다.
    /// 지면 도로만 대상이다: 고가·터널(Elevation 또는 합성 플래그)은 처음부터 제외한다.
    /// </summary>
    public partial class ConformTool : PanelTool
    {
        public override string toolID => "RoadTerrain.Conform";

        private enum Skip
        {
            None,
            NotRoad,
            Elevated,
            NoComposition,
        }

        private TerrainSystem m_Terrain;
        private WaterSystem m_Water;
        private OverlayRenderSystem m_Overlay;

        private readonly HashSet<Entity> m_Selected = new HashSet<Entity>();
        private readonly TerrainUndo m_Undo = new TerrainUndo(10);
        private Entity m_Hover;
        private bool m_ApplyRequested;
        private ProxyAction m_ApplyKey;
        private ProxyAction m_UndoKey;

        public override int SelectedCount => m_Selected.Count;

        public override int UndoCount => m_Undo.Count;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Water = World.GetOrCreateSystemManaged<WaterSystem>();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
        }

        public void RequestApply() => m_ApplyRequested = true;

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            m_ApplyKey = EnableKey(Setting.kApplyAction);
            m_UndoKey = EnableKey(Setting.kConformUndoAction);
            Mod.log.Info($"{toolID}: 도구 시작 (선택 {m_Selected.Count}개, 되돌리기 {m_Undo.Count}개)");
        }

        protected override void OnStopRunning()
        {
            DisableKeys(m_ApplyKey, m_UndoKey);
            m_ApplyRequested = false;
            m_Hover = Entity.Null;
            Mod.log.Info($"{toolID}: 도구 종료");
            base.OnStopRunning();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            // 다른 도시의 선택·되돌리기 기록은 의미가 없다.
            m_Selected.Clear();
            m_Undo.Clear();
            m_Hover = Entity.Null;
            ResetPanelState();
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
            bool overUi = MouseOverUI;
            if (!overUi && GetRaycastResult(out Entity hit, out RaycastHit _) && IsRoadEdge(hit))
            {
                m_Hover = hit;
            }

            UpdateHoverText();

            if (applyAction.WasPressedThisFrame() && !overUi)
            {
                if (m_Hover == Entity.Null)
                {
                    Note("No road here. Point at the middle of a road segment.", "여기에는 고를 도로가 없습니다. 도로 구간의 가운데를 가리키세요.", true);
                }
                else if (m_Selected.Remove(m_Hover))
                {
                    Note($"Road deselected ({m_Selected.Count} selected)", $"도로 선택 해제 (선택 {m_Selected.Count}개)");
                }
                else
                {
                    m_Selected.Add(m_Hover);
                    Note($"Road selected ({m_Selected.Count} selected)", $"도로 선택 (선택 {m_Selected.Count}개)");
                }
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

            if (Take(ref m_ApplyRequested) | Pressed(m_ApplyKey))
            {
                ApplySelection(options);
            }

            if (TakeUndoRequest() | Pressed(m_UndoKey))
            {
                UndoLast();
            }

            DrawOverlay(options);
            return inputDeps;
        }

        private void ClearSelection()
        {
            m_Selected.Clear();
            Note("Selection cleared", "선택을 비웠습니다");
        }

        private void UpdateHoverText()
        {
            HoverSelectable = false;
            if (m_Hover == Entity.Null)
            {
                HoverText = Mod.Text("nothing", "대상 없음");
            }
            else if (TryBuildPath(m_Hover, out _, out _, out _, out Skip skip))
            {
                HoverSelectable = true;
                HoverText = Mod.Text("road", "도로");
            }
            else
            {
                HoverSelectable = true;
                HoverText = Mod.Text("road - cannot be applied: ", "도로 - 적용 불가: ") + Describe(skip);
            }
        }

        private static string Describe(Skip skip)
        {
            switch (skip)
            {
                case Skip.NotRoad:
                    return Mod.Text("not a road", "도로가 아님");
                case Skip.Elevated:
                    return Mod.Text("elevated or tunnel", "고가·터널·경사 구간");
                case Skip.NoComposition:
                    return Mod.Text("no road data yet", "도로 정보 없음");
                default:
                    return string.Empty;
            }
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
        /// 도로 한 구간의 중심선 표본을 만든다. 지면 도로가 아니면 false(이유는 skip).
        /// 높이는 도로 곡선(Curve)의 값, 폭은 합성(NetCompositionData.m_Width)의 값이다.
        /// </summary>
        private bool TryBuildPath(Entity edge, out PathSample[] path, out Bezier4x3 curve, out float width, out Skip skip)
        {
            path = null;
            curve = default;
            width = 0f;
            skip = Skip.None;
            if (!IsRoadEdge(edge))
            {
                skip = Skip.NotRoad;
                return false;
            }

            if (EntityManager.HasComponent<Elevation>(edge))
            {
                float2 el = EntityManager.GetComponentData<Elevation>(edge).m_Elevation;
                if (math.any(math.abs(el) > 0.5f))
                {
                    skip = Skip.Elevated;
                    return false;
                }
            }

            if (!EntityManager.HasComponent<Composition>(edge))
            {
                skip = Skip.NoComposition;
                return false;
            }

            Entity composition = EntityManager.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !EntityManager.HasComponent<NetCompositionData>(composition))
            {
                skip = Skip.NoComposition;
                return false;
            }

            var data = EntityManager.GetComponentData<NetCompositionData>(composition);
            if ((data.m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) != 0)
            {
                skip = Skip.Elevated;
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
                Note("Select a road first", "먼저 도로를 클릭해 고르세요", true);
                return;
            }

            var paths = new List<PathSample[]>();
            int skipped = 0;
            string reason = string.Empty;
            foreach (var e in m_Selected)
            {
                if (TryBuildPath(e, out var path, out _, out _, out Skip skip))
                {
                    paths.Add(path);
                }
                else
                {
                    skipped++;
                    reason = Describe(skip);
                    Mod.log.Info($"{toolID}: 제외 {e.Index} ({skip})");
                }
            }

            if (paths.Count == 0)
            {
                Note($"None of the selected roads can be applied: {reason}", $"적용할 수 있는 지면 도로가 없습니다: {reason}", true);
                return;
            }

            var p = options.ToParams();
            var frame = HeightmapAccess.GetFrame(m_Terrain);
            if (!Conformer.GetWorldBounds(paths, p, out float2 min, out float2 max)
                || !frame.TryGetRegion(min, max, out int x, out int y, out int w, out int h))
            {
                Note("Outside the terrain heightmap", "지형 높이맵 범위 밖입니다", true);
                return;
            }

            if (!HeightmapAccess.TryRead(m_Terrain, x, y, w, h, out ushort[] data))
            {
                Note("Could not read the terrain. Nothing was changed.", "지형을 읽지 못했습니다. 아무것도 바꾸지 않았습니다.", true);
                return;
            }

            // 되돌리기용 조각은 쓰기 전에 기반 높이맵에서 떠 둔다(cascade가 아님).
            var snapshot = HeightSnapshot.Capture(m_Terrain, x, y, w, h, $"{paths.Count}개 도로");
            int changed = Conformer.Apply(frame, x, y, w, h, data, paths, p, out int unfinished);
            if (changed == 0)
            {
                snapshot.Dispose();
                Note("Nothing to change: the terrain already fits", "바꿀 것이 없습니다. 지형이 이미 맞춰져 있습니다.");
                return;
            }

            m_Undo.Push(snapshot);
            HeightmapAccess.Write(m_Terrain, m_Water, frame, x, y, w, h, data);
            string shape = p.Shape == SlopeShape.Angle ? $"각도 {p.Angle}°, 최대 폭 {p.Falloff} m, 덜 내려온 텍셀 {unfinished}" : $"{p.Shape}, 이어주는 폭 {p.Falloff} m";
            Mod.log.Info($"{toolID}: 영역 {w}x{h} 텍셀, 바뀐 텍셀 {changed}, 여유 폭 {p.Margin} m, {shape}, 되돌리기 {m_Undo.Count}개");
            string skippedEn = skipped > 0 ? $", {skipped} skipped ({reason})" : string.Empty;
            string skippedKo = skipped > 0 ? $", {skipped}개 제외({reason})" : string.Empty;
            string cutEn = unfinished > 0 ? ". The slope did not reach the ground within the max width: undo, then raise the max width or the angle" : string.Empty;
            string cutKo = unfinished > 0 ? ". 최대 폭 안에서 비탈이 지형에 닿지 못해 끝에 단차가 있습니다. 되돌린 뒤 최대 폭이나 각도를 키우세요" : string.Empty;
            Note($"Terrain fitted around {paths.Count} road(s){skippedEn}{cutEn}", $"도로 {paths.Count}개 주변 지형을 맞췄습니다{skippedKo}{cutKo}", unfinished > 0);
            m_Selected.Clear();
        }

        private void UndoLast()
        {
            if (m_Undo.Pop(m_Terrain, m_Water))
            {
                Note($"Terrain restored ({m_Undo.Count} more to undo)", $"지형을 되돌렸습니다 (남은 기록 {m_Undo.Count}개)");
            }
            else
            {
                Note("Nothing to undo", "되돌릴 기록이 없습니다", true);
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

            int ready = 0;
            string skipText = string.Empty;
            foreach (var e in m_Selected)
            {
                if (TryBuildPath(e, out _, out var curve, out float width, out Skip skip))
                {
                    ready++;
                    // 영향 범위(옅게) + 도로 폭(진하게)
                    buffer.DrawCurve(fillOuter, fillOuter, 0f, OverlayRenderSystem.StyleFlags.Projected, curve, width + reach, new float2(0f));
                    buffer.DrawCurve(lineInner, lineInner, 0f, OverlayRenderSystem.StyleFlags.Projected, curve, width, new float2(0f));
                }
                else
                {
                    var c = EntityManager.GetComponentData<Curve>(e).m_Bezier;
                    buffer.DrawCurve(skipColor, skipColor, 0f, OverlayRenderSystem.StyleFlags.Projected, c, 4f, new float2(0f));
                    if (skipText.Length == 0)
                    {
                        skipText = Describe(skip);
                    }
                }
            }

            ReadyCount = ready;
            SkipText = skipText;

            if (m_Hover != Entity.Null && !m_Selected.Contains(m_Hover))
            {
                var c = EntityManager.GetComponentData<Curve>(m_Hover).m_Bezier;
                buffer.DrawCurve(hoverColor, hoverColor, 0f, OverlayRenderSystem.StyleFlags.Projected, c, 3f, new float2(0f));
            }

            m_Overlay.AddBufferWriter(default);
        }
    }
}
