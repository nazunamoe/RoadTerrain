using System;
using System.Globalization;
using System.Text;
using Colossal.UI.Binding;
using Game;
using Game.Input;
using Game.SceneFlow;
using Game.UI;
using TerrainCore;

namespace RoadTerrain
{
    /// <summary>
    /// 게임 내 React 패널(UI/src)과의 연결. 패널은 상태 JSON 하나를 읽고 트리거를 부른다.
    /// 설정의 원본은 <see cref="Setting"/>이고, 편집은 도구가 자기 OnUpdate에서 한다. 켜기/끄기 단축키도 여기서 받는다.
    /// </summary>
    public partial class PanelUISystem : UISystemBase
    {
        private const string kGroup = "roadTerrain"; // UI/src/mods/bindings.ts의 GROUP과 같아야 한다
        private const int kNone = 0;
        private const int kConform = 1;
        private const int kNodes = 2;

        private ValueBinding<string> m_State;
        private ConformTool m_Conform;
        private NodeTool m_Nodes;
        private ProxyAction m_ToggleConform;
        private ProxyAction m_ToggleNodes;
        private int m_LastMode = kConform; // 툴바 버튼은 마지막에 쓴 탭을 연다
        private int m_LoggedMode = kNone;

        public override GameMode gameMode => GameMode.Game;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Conform = World.GetOrCreateSystemManaged<ConformTool>();
            m_Nodes = World.GetOrCreateSystemManaged<NodeTool>();

            AddBinding(m_State = new ValueBinding<string>(kGroup, "state", "{}"));

            AddBinding(new TriggerBinding(kGroup, "toggle", () =>
            {
                if (ActiveTool != null)
                {
                    ActiveTool.Deactivate();
                }
                else
                {
                    Open(m_LastMode);
                }
            }));
            AddBinding(new TriggerBinding(kGroup, "close", () => ActiveTool?.Deactivate()));
            AddBinding(new TriggerBinding<int>(kGroup, "setMode", Open));
            AddBinding(new TriggerBinding(kGroup, "undo", () => ActiveTool?.RequestUndo()));
            AddBinding(new TriggerBinding(kGroup, "clear", () => ActiveTool?.RequestClear()));

            AddBinding(new TriggerBinding(kGroup, "apply", () => WhenActive(m_Conform, m_Conform.RequestApply)));
            AddBinding(new TriggerBinding(kGroup, "raise", () => WhenActive(m_Nodes, m_Nodes.RequestRaise)));
            AddBinding(new TriggerBinding(kGroup, "lower", () => WhenActive(m_Nodes, m_Nodes.RequestLower)));
            AddBinding(new TriggerBinding(kGroup, "smooth", () => WhenActive(m_Nodes, m_Nodes.RequestSmooth)));
            AddBinding(new TriggerBinding(kGroup, "slope", () => WhenActive(m_Nodes, m_Nodes.RequestSlope)));
            AddBinding(new TriggerBinding(kGroup, "tilt", () => WhenActive(m_Nodes, m_Nodes.RequestTilt)));
            AddBinding(new TriggerBinding(kGroup, "untilt", () => WhenActive(m_Nodes, m_Nodes.RequestUntilt)));

            AddBinding(new TriggerBinding<float>(kGroup, "setMargin", v => Edit(o => o.SetMargin(v))));
            AddBinding(new TriggerBinding<float>(kGroup, "setFalloff", v => Edit(o => o.SetFalloff(v))));
            AddBinding(new TriggerBinding<float>(kGroup, "setSlopeAngle", v => Edit(o => o.SetSlopeAngle(v))));
            AddBinding(new TriggerBinding<float>(kGroup, "setSurfaceOffset", v => Edit(o => o.SetSurfaceOffset(v))));
            AddBinding(new TriggerBinding<int>(kGroup, "setShape", v => Edit(o =>
            {
                if (Enum.IsDefined(typeof(SlopeShape), (SlopeShape)v))
                {
                    o.Shape = (SlopeShape)v;
                }
            })));
            AddBinding(new TriggerBinding<int>(kGroup, "setCutFill", v => Edit(o =>
            {
                if (Enum.IsDefined(typeof(CutFillMode), (CutFillMode)v))
                {
                    o.Mode = (CutFillMode)v;
                }
            })));
            AddBinding(new TriggerBinding<float>(kGroup, "setHeightStep", v => Edit(o => o.SetHeightStep(v))));
            AddBinding(new TriggerBinding<float>(kGroup, "setSmoothStrength", v => Edit(o => o.SetSmoothStrength(v))));
            AddBinding(new TriggerBinding<float>(kGroup, "setTiltReach", v => Edit(o => o.SetTiltReach(v))));
        }

        private PanelTool ActiveTool => m_Conform.IsActive ? m_Conform : m_Nodes.IsActive ? (PanelTool)m_Nodes : null;

        private void Open(int mode)
        {
            if (GameManager.instance.gameMode != GameMode.Game)
            {
                return;
            }

            PanelTool tool = mode == kNodes ? (PanelTool)m_Nodes : m_Conform;
            tool.Activate();
        }

        private static void WhenActive(PanelTool tool, Action action)
        {
            if (tool.IsActive)
            {
                action();
            }
        }

        private static void Edit(Action<Setting> change)
        {
            var options = Mod.Options;
            if (options != null)
            {
                change(options);
                options.ApplyAndSave();
            }
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            var options = Mod.Options;
            if (options == null)
            {
                return;
            }

            HandleToggle(ref m_ToggleConform, Setting.kToggleConformAction, m_Conform);
            HandleToggle(ref m_ToggleNodes, Setting.kToggleNodesAction, m_Nodes);

            var tool = ActiveTool;
            int mode = tool == null ? kNone : tool == m_Nodes ? kNodes : kConform;
            if (mode != kNone)
            {
                m_LastMode = mode;
            }

            if (mode != m_LoggedMode)
            {
                m_LoggedMode = mode;
                Mod.log.Info($"panel: mode {mode}");
            }

            m_State.Update(BuildState(options, tool, mode));
        }

        private void HandleToggle(ref ProxyAction action, string name, PanelTool tool)
        {
            if (action == null)
            {
                action = Mod.Options.GetAction(name);
                if (action != null)
                {
                    action.shouldBeEnabled = true;
                }
            }

            if (action != null && action.WasPressedThisFrame() && GameManager.instance.gameMode == GameMode.Game)
            {
                if (tool.IsActive)
                {
                    tool.Deactivate();
                }
                else
                {
                    tool.Activate();
                }
            }
        }

        private static string BuildState(Setting o, PanelTool tool, int mode)
        {
            var json = new StringBuilder("{");
            Number(json, "mode", mode);
            Number(json, "ko", Mod.IsKorean ? 1 : 0);
            Number(json, "selected", tool?.SelectedCount ?? 0);
            Number(json, "ready", tool?.ReadyCount ?? 0);
            Number(json, "undo", tool?.UndoCount ?? 0);
            Number(json, "hoverSelectable", tool != null && tool.HoverSelectable ? 1 : 0);
            Number(json, "statusWarn", tool != null && tool.StatusIsWarning ? 1 : 0);
            Text(json, "hover", tool?.HoverText);
            Text(json, "status", tool?.Status);
            Text(json, "skip", tool?.SkipText);
            Number(json, "margin", o.Margin);
            Number(json, "falloff", o.Falloff);
            Number(json, "surfaceOffset", o.SurfaceOffset);
            Number(json, "shape", (int)o.Shape);
            Number(json, "slopeAngle", o.SlopeAngle);
            Number(json, "cutFill", (int)o.Mode);
            Number(json, "heightStep", o.HeightStep);
            Number(json, "smoothStrength", o.SmoothStrength);
            Number(json, "tiltReach", o.TiltReach);
            json.Length--; // 마지막 쉼표
            return json.Append('}').ToString();
        }

        private static void Number(StringBuilder json, string name, float value)
        {
            json.Append('"').Append(name).Append("\":").Append(value.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        }

        private static void Text(StringBuilder json, string name, string value)
        {
            json.Append('"').Append(name).Append("\":\"");
            foreach (char c in value ?? string.Empty)
            {
                if (c == '"' || c == '\\')
                {
                    json.Append('\\').Append(c);
                }
                else if (c < ' ')
                {
                    json.Append(' ');
                }
                else
                {
                    json.Append(c);
                }
            }

            json.Append("\",");
        }
    }
}
