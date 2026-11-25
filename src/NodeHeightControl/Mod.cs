using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Unity.Entities;

namespace NodeHeightControl
{
    public class Mod : IMod
    {
        public static ILog log = LogManager.GetLogger(nameof(NodeHeightControl)).SetShowsErrorsInUI(false);

        public static Setting Options { get; private set; }

        private LocaleSource m_En;
        private LocaleSource m_Ko;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"{nameof(NodeHeightControl)} {typeof(Mod).Assembly.GetName().Version} loading");

            Options = new Setting(this);
            Options.RegisterInOptionsUI();
            m_En = new LocaleSource(Options, false);
            m_Ko = new LocaleSource(Options, true);
            GameManager.instance.localizationManager.AddSource("en-US", m_En);
            GameManager.instance.localizationManager.AddSource("ko-KR", m_Ko);
            Options.RegisterKeyBindings();
            AssetDatabase.global.LoadSettings(nameof(NodeHeightControl), Options, new Setting(this));

            updateSystem.UpdateAt<NodeTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NodeControlSystem>(SystemUpdatePhase.UIUpdate);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                var tools = world.GetExistingSystemManaged<Game.Tools.ToolSystem>();
                if (tools != null && tools.activeTool is NodeTool)
                {
                    tools.activeTool = world.GetOrCreateSystemManaged<Game.Tools.DefaultToolSystem>();
                }
            }

            if (m_En != null)
            {
                GameManager.instance.localizationManager.RemoveSource("en-US", m_En);
            }

            if (m_Ko != null)
            {
                GameManager.instance.localizationManager.RemoveSource("ko-KR", m_Ko);
            }

            Options?.UnregisterInOptionsUI();
            Options = null;
        }
    }

    internal class LocaleSource : IDictionarySource
    {
        private readonly Setting m_Setting;
        private readonly bool m_Ko;

        public LocaleSource(Setting setting, bool ko)
        {
            m_Setting = setting;
            m_Ko = ko;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            var d = new Dictionary<string, string>();
            var s = m_Setting;
            bool ko = m_Ko;

            void Opt(string name, string en, string enDesc, string kr, string krDesc)
            {
                d[s.GetOptionLabelLocaleID(name)] = ko ? kr : en;
                d[s.GetOptionDescLocaleID(name)] = ko ? krDesc : enDesc;
            }

            d[s.GetSettingsLocaleID()] = "Node Height Control";
            d[s.GetOptionTabLocaleID(Setting.kTab)] = ko ? "노드 높이" : "Nodes";
            d[s.GetOptionGroupLocaleID(Setting.kKeyGroup)] = ko ? "단축키" : "Shortcuts";
            d[s.GetOptionGroupLocaleID(Setting.kEditGroup)] = ko ? "편집" : "Editing";
            d[s.GetOptionGroupLocaleID(Setting.kActionGroup)] = ko ? "실행" : "Actions";

            Opt(nameof(Setting.ToggleBinding), "Toggle tool", "Turns the node height tool on or off.", "도구 켜기/끄기", "노드 높이 도구를 켜거나 끕니다.");
            Opt(nameof(Setting.RaiseBinding), "Raise selected nodes", "Raises the selected nodes by the height step.", "선택 노드 올리기", "선택한 노드를 단계 높이만큼 올립니다.");
            Opt(nameof(Setting.LowerBinding), "Lower selected nodes", "Lowers the selected nodes by the height step.", "선택 노드 내리기", "선택한 노드를 단계 높이만큼 내립니다.");
            Opt(nameof(Setting.SmoothBinding), "Smooth entry", "Eases the roads leaving the selected nodes so they start level at the node (removes the bump where a slope meets a flat junction).", "진입 구간 다듬기", "선택한 노드에서 나가는 도로가 노드에서 수평으로 출발하도록 완만하게 합니다(경사로가 평평한 교차로를 만나는 턱을 없앱니다).");
            Opt(nameof(Setting.SlopeBinding), "Constant slope", "Sets a constant slope along the road from the first selected node to the last selected node.", "일정 경사", "처음 고른 노드에서 마지막 고른 노드까지 도로를 따라 경사가 일정하도록 맞춥니다.");
            Opt(nameof(Setting.UndoBinding), "Undo last edit", "Restores the heights from before the last edit. Remembers the last 20; lost when the game closes.", "마지막 편집 되돌리기", "마지막 편집 이전의 높이로 되돌립니다. 최근 20개까지 기억하며 게임을 끄면 사라집니다.");
            Opt(nameof(Setting.ResetBindings), "Reset shortcuts", "Back to the defaults.", "단축키 초기화", "기본값으로 되돌립니다.");
            d[s.GetBindingKeyLocaleID(Setting.kToggleAction)] = ko ? "노드 높이 도구 켜기/끄기" : "Toggle node height tool";
            d[s.GetBindingKeyLocaleID(Setting.kRaiseAction)] = ko ? "노드 올리기" : "Raise nodes";
            d[s.GetBindingKeyLocaleID(Setting.kLowerAction)] = ko ? "노드 내리기" : "Lower nodes";
            d[s.GetBindingKeyLocaleID(Setting.kSmoothAction)] = ko ? "진입 구간 다듬기" : "Smooth entry";
            d[s.GetBindingKeyLocaleID(Setting.kSlopeAction)] = ko ? "일정 경사" : "Constant slope";
            d[s.GetBindingKeyLocaleID(Setting.kUndoAction)] = ko ? "노드 편집 되돌리기" : "Undo node edit";
            d[s.GetBindingMapLocaleID()] = "Node Height Control";

            Opt(nameof(Setting.HeightStep), "Height step (m)", "How much one key press raises or lowers the selected nodes.", "높이 단계 (m)", "키를 한 번 누를 때 선택 노드를 올리거나 내리는 높이입니다.");
            Opt(nameof(Setting.SmoothStrength), "Smoothing strength", "1 makes the roads leave the node completely level; lower values ease them only partly.", "다듬기 강도", "1이면 도로가 노드에서 완전히 수평으로 출발합니다. 낮을수록 조금만 완만해집니다.");

            Opt(nameof(Setting.ActivateTool), "Activate tool", "Close the menu afterwards. Left click nodes to select (the order matters for the constant slope). Right click clears the selection, or leaves the tool when nothing is selected.", "도구 켜기", "누른 뒤 메뉴를 닫으세요. 노드를 왼쪽 클릭해 고릅니다(일정 경사는 고른 순서가 중요합니다). 오른쪽 클릭은 선택을 비우고, 선택이 없으면 도구를 끕니다.");
            Opt(nameof(Setting.UndoLast), "Undo last edit", "Restores the heights from before the last edit.", "마지막 편집 되돌리기", "마지막 편집 이전의 높이로 되돌립니다.");

            return d;
        }

        public void Unload()
        {
        }
    }
}
