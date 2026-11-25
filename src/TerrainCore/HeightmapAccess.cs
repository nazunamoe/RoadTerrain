using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace TerrainCore
{
    /// <summary>
    /// 기반 높이맵(TerrainSystem.heightmap, 저장되는 쪽)을 읽고 쓰고 되돌린다.
    /// 목표 높이·되돌리기 기준은 항상 이 기반 높이맵에서 가져온다(GetHeightData()는 도로 덧그리기가 섞인 cascade라서 쓰지 않는다).
    /// 쓰기 순서는 TerrainSystem.ApplyBrush가 하는 후처리(수면 알림 → 영역 알림 → 최소/최대 갱신 → 비동기 읽기)를 그대로 따른다.
    /// </summary>
    public static class HeightmapAccess
    {
        public static HeightFrame GetFrame(TerrainSystem terrain)
        {
            var tex = terrain.heightmap;
            float2 hs = terrain.heightScaleOffset;
            return new HeightFrame
            {
                Width = tex.width,
                Height = tex.height,
                Offset = terrain.playableOffset,
                Size = terrain.playableArea,
                HeightScale = hs.x,
                HeightOffset = hs.y,
            };
        }

        /// <summary>텍셀 영역을 CPU로 읽는다(동기). 클릭으로 실행하는 도구용이다 — 자동 모드에서는 쓰지 말 것.</summary>
        public static bool TryRead(TerrainSystem terrain, int x, int y, int w, int h, out ushort[] data)
        {
            data = null;
            if (w <= 0 || h <= 0)
            {
                return false;
            }

            var request = AsyncGPUReadback.Request(terrain.heightmap, 0, x, w, y, h, 0, 1);
            request.WaitForCompletion();
            if (request.hasError)
            {
                return false;
            }

            var raw = request.GetData<ushort>();
            if (raw.Length < w * h)
            {
                return false;
            }

            data = new ushort[w * h];
            NativeArray<ushort>.Copy(raw, data, w * h);
            return true;
        }

        /// <summary>텍셀 영역에 높이를 덮어쓰고 게임에 알린다.</summary>
        public static void Write(TerrainSystem terrain, WaterSystem water, in HeightFrame frame, int x, int y, int w, int h, ushort[] data)
        {
            var tmp = new Texture2D(w, h, TextureFormat.R16, false, true);
            try
            {
                tmp.SetPixelData(data, 0);
                tmp.Apply(false);
                Graphics.CopyTexture(tmp, 0, 0, 0, 0, w, h, terrain.heightmap, 0, 0, x, y);
            }
            finally
            {
                UnityEngine.Object.Destroy(tmp);
            }

            Notify(terrain, water, frame, x, y, w, h);
        }

        /// <summary>ApplyBrush의 후처리 순서. 높이맵을 바꾼 뒤 반드시 호출한다. TODO(검증 필요): 인게임에서 수면·건물·덧그리기가 따라오는지.</summary>
        public static void Notify(TerrainSystem terrain, WaterSystem water, in HeightFrame frame, int x, int y, int w, int h)
        {
            float2 t = frame.TexelSize;
            var area = new Bounds2(frame.Offset + new float2(x, y) * t, frame.Offset + new float2(x + w, y + h) * t);
            water?.TerrainWillChangeFromBrush(area);
            terrain.OnAreaChanged(in area);
            terrain.UpdateMinMax(default(Brush), area);
            terrain.TriggerAsyncChange();
        }
    }

    /// <summary>변경 전 높이맵 조각(GPU 쪽에 보관). 메모리에만 있고 저장되지 않는다.</summary>
    public sealed class HeightSnapshot : IDisposable
    {
        public int X, Y, W, H;
        public string Label;
        private RenderTexture m_Texture;

        public static HeightSnapshot Capture(TerrainSystem terrain, int x, int y, int w, int h, string label)
        {
            var rt = new RenderTexture(w, h, 0, GraphicsFormat.R16_UNorm)
            {
                hideFlags = HideFlags.HideAndDontSave,
                name = "TerrainCoreSnapshot",
            };
            rt.Create();
            Graphics.CopyTexture(terrain.heightmap, 0, 0, x, y, w, h, rt, 0, 0, 0, 0);
            return new HeightSnapshot { X = x, Y = y, W = w, H = h, Label = label, m_Texture = rt };
        }

        public void Restore(TerrainSystem terrain, WaterSystem water, in HeightFrame frame)
        {
            Graphics.CopyTexture(m_Texture, 0, 0, 0, 0, W, H, terrain.heightmap, 0, 0, X, Y);
            HeightmapAccess.Notify(terrain, water, frame, X, Y, W, H);
        }

        public void Dispose()
        {
            if (m_Texture != null)
            {
                m_Texture.Release();
                UnityEngine.Object.Destroy(m_Texture);
                m_Texture = null;
            }
        }
    }

    /// <summary>되돌리기 기록. 최근 몇 개만 보관한다(오래된 것은 버림).</summary>
    public sealed class TerrainUndo
    {
        private readonly List<HeightSnapshot> m_Stack = new List<HeightSnapshot>();
        private readonly int m_Capacity;

        public TerrainUndo(int capacity = 10)
        {
            m_Capacity = capacity;
        }

        public int Count => m_Stack.Count;

        public string TopLabel => m_Stack.Count > 0 ? m_Stack[m_Stack.Count - 1].Label : string.Empty;

        public void Push(HeightSnapshot snapshot)
        {
            m_Stack.Add(snapshot);
            while (m_Stack.Count > m_Capacity)
            {
                m_Stack[0].Dispose();
                m_Stack.RemoveAt(0);
            }
        }

        public bool Pop(TerrainSystem terrain, WaterSystem water)
        {
            if (m_Stack.Count == 0)
            {
                return false;
            }

            var top = m_Stack[m_Stack.Count - 1];
            m_Stack.RemoveAt(m_Stack.Count - 1);
            top.Restore(terrain, water, HeightmapAccess.GetFrame(terrain));
            top.Dispose();
            return true;
        }

        /// <summary>새 게임을 불러올 때: 다른 도시의 기록은 의미가 없다.</summary>
        public void Clear()
        {
            for (int i = 0; i < m_Stack.Count; i++)
            {
                m_Stack[i].Dispose();
            }

            m_Stack.Clear();
        }
    }
}
