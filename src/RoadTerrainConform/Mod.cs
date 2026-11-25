using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using TerrainCore;
using Unity.Entities;

namespace RoadTerrainConform
{
    public class Mod : IMod
    {
        public static ILog log = LogManager.GetLogger(nameof(RoadTerrainConform)).SetShowsErrorsInUI(false);

        public static Setting Options { get; private set; }

        private LocaleSource m_En;
        private LocaleSource m_Ko;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"{nameof(RoadTerrainConform)} {typeof(Mod).Assembly.GetName().Version} loading");

            Options = new Setting(this);
            Options.RegisterInOptionsUI();
            m_En = new LocaleSource(Options, false);
            m_Ko = new LocaleSource(Options, true);
            GameManager.instance.localizationManager.AddSource("en-US", m_En);
            GameManager.instance.localizationManager.AddSource("ko-KR", m_Ko);
            // 단축키는 설정을 불러오기 전에 등록해야 저장된 변경이 적용된다(공식 템플릿 순서).
            Options.RegisterKeyBindings();
            AssetDatabase.global.LoadSettings(nameof(RoadTerrainConform), Options, new Setting(this));

            updateSystem.UpdateAt<ConformTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<ConformControlSystem>(SystemUpdatePhase.UIUpdate);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                var tools = world.GetExistingSystemManaged<Game.Tools.ToolSystem>();
                if (tools != null && tools.activeTool is ConformTool)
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

    /// <summary>설정 화면 문구 (영어/한국어).</summary>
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

            d[s.GetSettingsLocaleID()] = "Road Terrain Conform";
            d[s.GetOptionTabLocaleID(Setting.kTab)] = ko ? "지형 맞춤" : "Conform";
            d[s.GetOptionGroupLocaleID(Setting.kKeyGroup)] = ko ? "단축키" : "Shortcuts";
            d[s.GetOptionGroupLocaleID(Setting.kShapeGroup)] = ko ? "맞춤 모양" : "Shape";
            d[s.GetOptionGroupLocaleID(Setting.kActionGroup)] = ko ? "실행" : "Actions";

            Opt(nameof(Setting.ToggleBinding), "Toggle tool", "Turns the conform tool on or off.", "도구 켜기/끄기", "지형 맞춤 도구를 켜거나 끕니다.");
            Opt(nameof(Setting.ApplyBinding), "Apply to selection", "Conforms the terrain around the selected roads (tool must be on).", "선택한 도로에 적용", "선택한 도로 주변 지형을 맞춥니다(도구가 켜져 있을 때).");
            Opt(nameof(Setting.UndoBinding), "Undo last conform", "Restores the terrain from before the last conform. Remembers the last 10; lost when the game closes.", "마지막 맞춤 되돌리기", "마지막 맞춤 이전의 지형으로 되돌립니다. 최근 10개까지 기억하며 게임을 끄면 사라집니다.");
            Opt(nameof(Setting.ResetBindings), "Reset shortcuts", "Back to the defaults: Ctrl+Shift+T, Enter, Shift+Z.", "단축키 초기화", "기본값(Ctrl+Shift+T, Enter, Shift+Z)으로 되돌립니다.");
            d[s.GetBindingKeyLocaleID(Setting.kToggleAction)] = ko ? "지형 맞춤 도구 켜기/끄기" : "Toggle conform tool";
            d[s.GetBindingKeyLocaleID(Setting.kApplyAction)] = ko ? "지형 맞춤 적용" : "Apply conform";
            d[s.GetBindingKeyLocaleID(Setting.kUndoAction)] = ko ? "지형 맞춤 되돌리기" : "Undo conform";
            d[s.GetBindingMapLocaleID()] = "Road Terrain Conform";

            Opt(nameof(Setting.Margin), "Flat margin (m)", "Terrain this far beyond the road edge is set exactly to the road height.", "평평한 여유 폭 (m)", "도로 가장자리 바깥으로 이만큼은 지형을 도로 높이에 그대로 맞춥니다.");
            Opt(nameof(Setting.Falloff), "Blend width (m)", "Beyond the flat margin, the terrain blends back to the original over this distance.", "이어주는 폭 (m)", "평평한 여유 폭 바깥으로, 이 거리에 걸쳐 원래 지형과 부드럽게 이어줍니다.");
            Opt(nameof(Setting.Shape), "Slope shape", "Smooth: eased curve. Linear: straight ramp. Steep: half the blend width.", "비탈 모양", "완만: 부드러운 곡선. 직선: 곧은 비탈. 급경사: 이어주는 폭을 절반으로 줄입니다.");
            d[s.GetEnumValueLocaleID(SlopeShape.Smooth)] = ko ? "완만" : "Smooth";
            d[s.GetEnumValueLocaleID(SlopeShape.Linear)] = ko ? "직선" : "Linear";
            d[s.GetEnumValueLocaleID(SlopeShape.Steep)] = ko ? "급경사" : "Steep";
            Opt(nameof(Setting.Mode), "Cut / fill", "Both: dig and fill. Cut only: only lower terrain. Fill only: only raise terrain.", "깎기 / 채우기", "둘 다: 깎고 채웁니다. 깎기만: 지형을 낮추기만 합니다. 채우기만: 지형을 높이기만 합니다.");
            d[s.GetEnumValueLocaleID(CutFillMode.Both)] = ko ? "둘 다" : "Both";
            d[s.GetEnumValueLocaleID(CutFillMode.CutOnly)] = ko ? "깎기만" : "Cut only";
            d[s.GetEnumValueLocaleID(CutFillMode.FillOnly)] = ko ? "채우기만" : "Fill only";
            Opt(nameof(Setting.SurfaceOffset), "Base below road surface (m)", "The base terrain is set this far below the road surface so the road's own edge drawing decides the final edge.", "도로면 아래로 낮추는 양 (m)", "기반 지형을 도로면보다 이만큼 낮춰, 도로 자체의 가장자리 처리가 최종 모양을 정하게 합니다.");

            Opt(nameof(Setting.ActivateTool), "Activate tool", "Close the menu afterwards. Left click roads to select or deselect them, Enter applies, right click clears the selection (or leaves the tool when nothing is selected).", "도구 켜기", "누른 뒤 메뉴를 닫으세요. 도로를 왼쪽 클릭해 선택/해제하고, Enter로 적용하며, 오른쪽 클릭은 선택을 비웁니다(선택이 없으면 도구를 끕니다).");
            Opt(nameof(Setting.UndoLast), "Undo last conform", "Restores the terrain from before the last conform.", "마지막 맞춤 되돌리기", "마지막 맞춤 이전의 지형으로 되돌립니다.");

            return d;
        }

        public void Unload()
        {
        }
    }
}
