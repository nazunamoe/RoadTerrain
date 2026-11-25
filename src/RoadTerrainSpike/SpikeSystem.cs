using System.Collections.Generic;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RoadTerrainSpike
{
    /// <summary>
    /// 0단계 시험(스파이크) 시스템. 도로 합성(composition)의 TerrainComposition 값을 런타임에 바꿔서
    /// 지형 덧그리기가 어떻게 달라지는지 확인한다. 세이브에는 아무것도 남지 않는다(합성은 불러올 때마다 다시 만들어짐).
    /// 옵션 화면의 버튼이 요청 플래그만 세우고, 실제 작업은 Modification1 단계에서 메인 스레드로 처리한다.
    /// </summary>
    public partial class SpikeSystem : GameSystemBase
    {
        private EntityQuery m_CompositionQuery;
        private EntityQuery m_EdgeQuery;
        private EntityQuery m_NodeQuery;
        private PrefabSystem m_PrefabSystem;

        // 원래 값. 합성 엔티티 -> 처음 본 TerrainComposition (없던 것은 hadComponent=false)
        private readonly Dictionary<Entity, (TerrainComposition value, bool hadComponent)> m_Original = new();

        private bool m_ApplyRequested;
        private bool m_ResetRequested;
        private bool m_DumpRequested;

        public void RequestApply() => m_ApplyRequested = true;
        public void RequestReset() => m_ResetRequested = true;
        public void RequestDump() => m_DumpRequested = true;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            // 합성 엔티티는 Prefab/Disabled 태그가 붙어 있을 수 있어서 옵션을 넓게 준다. TODO(검증 필요): 실제로 필요한지.
            m_CompositionQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<NetCompositionData>() },
                Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities,
            });
            m_EdgeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<EdgeGeometry>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Updated>() },
            });
            m_NodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<NodeGeometry>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Updated>() },
            });
        }

        protected override void OnUpdate()
        {
            if (!m_ApplyRequested && !m_ResetRequested && !m_DumpRequested)
            {
                return;
            }

            CompleteDependency();
            bool apply = m_ApplyRequested;
            bool reset = m_ResetRequested;
            bool dump = m_DumpRequested;
            m_ApplyRequested = m_ResetRequested = m_DumpRequested = false;

            if (dump)
            {
                Dump();
            }

            if (reset)
            {
                Restore();
                MarkRoadsUpdated();
            }
            else if (apply)
            {
                Apply();
                MarkRoadsUpdated();
            }
        }

        private void Apply()
        {
            var s = Mod.Options;
            var entities = m_CompositionQuery.ToEntityArray(Allocator.Temp);
            int changed = 0;
            int added = 0;
            for (int i = 0; i < entities.Length; i++)
            {
                Entity e = entities[i];
                bool has = EntityManager.HasComponent<TerrainComposition>(e);
                if (!has && !s.AddToAllCompositions)
                {
                    continue;
                }

                if (!m_Original.ContainsKey(e))
                {
                    m_Original[e] = has ? (EntityManager.GetComponentData<TerrainComposition>(e), true) : (default, false);
                }

                if (!has)
                {
                    EntityManager.AddComponentData(e, default(TerrainComposition));
                    added++;
                }

                TerrainComposition v = m_Original[e].value;
                v.m_MinHeightOffset += s.MinHeightDelta;
                v.m_MaxHeightOffset += s.MaxHeightDelta;
                v.m_ClipHeightOffset += s.ClipHeightDelta;
                v.m_WidthOffset += s.WidthOffsetDelta;
                EntityManager.SetComponentData(e, v);
                changed++;
            }

            entities.Dispose();
            Mod.log.Info($"[Spike] 적용: 합성 {changed}개 수정 (새로 붙인 것 {added}개). min+{s.MinHeightDelta} max+{s.MaxHeightDelta} clip+{s.ClipHeightDelta} width+{s.WidthOffsetDelta}");
        }

        private void Restore()
        {
            int n = 0;
            foreach (var kv in m_Original)
            {
                if (EntityManager.Exists(kv.Key) && EntityManager.HasComponent<TerrainComposition>(kv.Key))
                {
                    // 새로 붙인 것은 0(기본값)으로 돌린다. 컴포넌트를 떼지는 않는다(0이면 붙이지 않은 것과 같다).
                    EntityManager.SetComponentData(kv.Key, kv.Value.value);
                    n++;
                }
            }

            Mod.log.Info($"[Spike] 원래대로: 합성 {n}개 복원");
        }

        /// <summary>모든 도로(엣지·노드)에 Updated를 붙여 지형 덧그리기를 다시 하게 한다. 큰 도시에서는 느리니 시험용 세이브에서만 쓸 것.</summary>
        private void MarkRoadsUpdated()
        {
            int edges = m_EdgeQuery.CalculateEntityCount();
            int nodes = m_NodeQuery.CalculateEntityCount();
            EntityManager.AddComponent<Updated>(m_EdgeQuery);
            EntityManager.AddComponent<Updated>(m_NodeQuery);
            Mod.log.Info($"[Spike] Updated 표시: 엣지 {edges}개, 노드 {nodes}개");
        }

        private void Dump()
        {
            var entities = m_CompositionQuery.ToEntityArray(Allocator.Temp);
            int withTerrain = 0;
            Mod.log.Info($"[Spike] ---- 합성 덤프 시작 (전체 {entities.Length}개) ----");
            for (int i = 0; i < entities.Length; i++)
            {
                Entity e = entities[i];
                if (!EntityManager.HasComponent<TerrainComposition>(e))
                {
                    continue;
                }

                withTerrain++;
                var c = EntityManager.GetComponentData<NetCompositionData>(e);
                var t = EntityManager.GetComponentData<TerrainComposition>(e);
                string name = "?";
                if (EntityManager.HasComponent<PrefabRef>(e))
                {
                    try { name = m_PrefabSystem.GetPrefabName(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab); } catch { }
                }

                Mod.log.Info(
                    $"[Spike] #{e.Index} {name} width={c.m_Width:F1} gen={c.m_Flags.m_General} L={c.m_Flags.m_Left} R={c.m_Flags.m_Right} " +
                    $"edgeH=({c.m_EdgeHeights.x:F2},{c.m_EdgeHeights.y:F2},{c.m_EdgeHeights.z:F2},{c.m_EdgeHeights.w:F2}) surfH=[{c.m_SurfaceHeight.min:F2},{c.m_SurfaceHeight.max:F2}] " +
                    $"| widthOff=({t.m_WidthOffset.x:F2},{t.m_WidthOffset.y:F2}) clip=({t.m_ClipHeightOffset.x:F2},{t.m_ClipHeightOffset.y:F2}) " +
                    $"min=({t.m_MinHeightOffset.x:F2},{t.m_MinHeightOffset.y:F2},{t.m_MinHeightOffset.z:F2}) max=({t.m_MaxHeightOffset.x:F2},{t.m_MaxHeightOffset.y:F2},{t.m_MaxHeightOffset.z:F2})");
            }

            Mod.log.Info($"[Spike] ---- 덤프 끝: TerrainComposition 있는 합성 {withTerrain}개 ----");
            entities.Dispose();
        }
    }
}
