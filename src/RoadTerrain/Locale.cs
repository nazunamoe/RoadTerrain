using System.Collections.Generic;
using Colossal;
using TerrainCore;

namespace RoadTerrain
{
    /// <summary>설정 화면 문구 (영어/한국어). 게임 내 패널의 문구는 UI/src/mods/texts.ts에 있다.</summary>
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

            void Key(string action, string en, string kr) => d[s.GetBindingKeyLocaleID(action)] = ko ? kr : en;

            d[s.GetSettingsLocaleID()] = "Road Terrain";
            d[s.GetBindingMapLocaleID()] = "Road Terrain";
            d[s.GetOptionTabLocaleID(Setting.kTerrainTab)] = ko ? "지형 맞춤" : "Terrain";
            d[s.GetOptionTabLocaleID(Setting.kNodeTab)] = ko ? "노드 높이" : "Nodes";
            d[s.GetOptionGroupLocaleID(Setting.kTerrainKeyGroup)] = ko ? "단축키" : "Shortcuts";
            d[s.GetOptionGroupLocaleID(Setting.kShapeGroup)] = ko ? "맞춤 모양" : "Shape";
            d[s.GetOptionGroupLocaleID(Setting.kNodeKeyGroup)] = ko ? "단축키" : "Shortcuts";
            d[s.GetOptionGroupLocaleID(Setting.kEditGroup)] = ko ? "편집" : "Editing";

            // ---- 지형 맞춤 ----
            Opt(nameof(Setting.ToggleConformBinding), "Open terrain tool", "Opens or closes the panel on the terrain tab.", "지형 맞춤 켜기/끄기", "지형 맞춤 패널을 열거나 닫습니다.");
            Opt(nameof(Setting.ApplyBinding), "Apply to selection", "Conforms the terrain around the selected roads.", "선택한 도로에 적용", "선택한 도로 주변 지형을 맞춥니다.");
            Opt(nameof(Setting.ConformUndoBinding), "Undo last conform", "Restores the terrain from before the last conform. Remembers the last 10; lost when the game closes.", "마지막 맞춤 되돌리기", "마지막 맞춤 이전의 지형으로 되돌립니다. 최근 10개까지 기억하며 게임을 끄면 사라집니다.");
            Key(Setting.kToggleConformAction, "Toggle terrain tool", "지형 맞춤 켜기/끄기");
            Key(Setting.kApplyAction, "Apply conform", "지형 맞춤 적용");
            Key(Setting.kConformUndoAction, "Undo conform", "지형 맞춤 되돌리기");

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

            // ---- 노드 높이 ----
            Opt(nameof(Setting.ToggleNodesBinding), "Open node tool", "Opens or closes the panel on the node tab.", "노드 높이 켜기/끄기", "노드 높이 패널을 열거나 닫습니다.");
            Opt(nameof(Setting.RaiseBinding), "Raise selected nodes", "Raises the selected nodes by the height step.", "선택 노드 올리기", "선택한 노드를 단계 높이만큼 올립니다.");
            Opt(nameof(Setting.LowerBinding), "Lower selected nodes", "Lowers the selected nodes by the height step.", "선택 노드 내리기", "선택한 노드를 단계 높이만큼 내립니다.");
            Opt(nameof(Setting.SmoothBinding), "Smooth entry", "Eases the roads leaving the selected nodes so they start level at the node (removes the bump where a slope meets a flat junction).", "진입 구간 다듬기", "선택한 노드에서 나가는 도로가 노드에서 수평으로 출발하도록 완만하게 합니다(경사로가 평평한 교차로를 만나는 턱을 없앱니다).");
            Opt(nameof(Setting.SlopeBinding), "Constant slope", "Sets a constant slope along the road from the first selected node to the last selected node.", "일정 경사", "처음 고른 노드에서 마지막 고른 노드까지 도로를 따라 경사가 일정하도록 맞춥니다.");
            Opt(nameof(Setting.NodeUndoBinding), "Undo last node edit", "Restores the heights from before the last edit. Remembers the last 20; lost when the game closes.", "마지막 편집 되돌리기", "마지막 편집 이전의 높이로 되돌립니다. 최근 20개까지 기억하며 게임을 끄면 사라집니다.");
            Opt(nameof(Setting.ResetBindings), "Reset all shortcuts", "Back to the defaults, for both tabs.", "단축키 모두 초기화", "두 탭의 단축키를 모두 기본값으로 되돌립니다.");
            Key(Setting.kToggleNodesAction, "Toggle node tool", "노드 높이 켜기/끄기");
            Key(Setting.kRaiseAction, "Raise nodes", "노드 올리기");
            Key(Setting.kLowerAction, "Lower nodes", "노드 내리기");
            Key(Setting.kSmoothAction, "Smooth entry", "진입 구간 다듬기");
            Key(Setting.kSlopeAction, "Constant slope", "일정 경사");
            Key(Setting.kNodeUndoAction, "Undo node edit", "노드 편집 되돌리기");

            Opt(nameof(Setting.HeightStep), "Height step (m)", "How much one press raises or lowers the selected nodes.", "높이 단계 (m)", "한 번 누를 때 선택 노드를 올리거나 내리는 높이입니다.");
            Opt(nameof(Setting.SmoothStrength), "Smoothing strength", "1 makes the roads leave the node completely level; lower values ease them only partly.", "다듬기 강도", "1이면 도로가 노드에서 완전히 수평으로 출발합니다. 낮을수록 조금만 완만해집니다.");

            return d;
        }

        public void Unload()
        {
        }
    }
}
