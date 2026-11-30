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
            Opt(nameof(Setting.Falloff), "Blend width (m)", "Beyond the flat margin, the terrain blends back to the original over this distance. With the Angle shape this is the maximum slope width.", "이어주는 폭 (m)", "평평한 여유 폭 바깥으로, 이 거리에 걸쳐 원래 지형과 부드럽게 이어줍니다. 비탈 모양이 각도면 비탈의 최대 폭입니다.");
            Opt(nameof(Setting.Shape), "Slope shape", "Smooth: eased curve. Linear: straight ramp. Steep: half the blend width. Angle: a slope face at a set angle.", "비탈 모양", "완만: 부드러운 곡선. 직선: 곧은 비탈. 급경사: 이어주는 폭을 절반으로 줄입니다. 각도: 정한 각도의 비탈면을 만듭니다.");
            d[s.GetEnumValueLocaleID(SlopeShape.Smooth)] = ko ? "완만" : "Smooth";
            d[s.GetEnumValueLocaleID(SlopeShape.Linear)] = ko ? "직선" : "Linear";
            d[s.GetEnumValueLocaleID(SlopeShape.Steep)] = ko ? "급경사" : "Steep";
            d[s.GetEnumValueLocaleID(SlopeShape.Angle)] = ko ? "각도" : "Angle";
            Opt(nameof(Setting.SlopeAngle), "Slope angle (degrees)", "Used by the Angle shape. The slope width follows the height difference, up to the blend width.", "비탈 각도 (도)", "비탈 모양이 각도일 때 씁니다. 비탈 폭은 높이 차에 따라 정해지며 이어주는 폭을 넘지 않습니다.");
            Opt(nameof(Setting.Mode), "Cut / fill", "Both: dig and fill. Cut only: only lower terrain. Fill only: only raise terrain.", "깎기 / 채우기", "둘 다: 깎고 채웁니다. 깎기만: 지형을 낮추기만 합니다. 채우기만: 지형을 높이기만 합니다.");
            d[s.GetEnumValueLocaleID(CutFillMode.Both)] = ko ? "둘 다" : "Both";
            d[s.GetEnumValueLocaleID(CutFillMode.CutOnly)] = ko ? "깎기만" : "Cut only";
            d[s.GetEnumValueLocaleID(CutFillMode.FillOnly)] = ko ? "채우기만" : "Fill only";
            Opt(nameof(Setting.SurfaceOffset), "Base below road surface (m)", "The base terrain is set this far below the road surface so the road's own edge drawing decides the final edge.", "도로면 아래로 낮추는 양 (m)", "기반 지형을 도로면보다 이만큼 낮춰, 도로 자체의 가장자리 처리가 최종 모양을 정하게 합니다.");

            // ---- 노드 높이 ----
            Opt(nameof(Setting.ToggleNodesBinding), "Open node tool", "Opens or closes the panel on the node tab.", "노드 높이 켜기/끄기", "노드 높이 패널을 열거나 닫습니다.");
            Opt(nameof(Setting.RaiseBinding), "Raise selected nodes", "Raises the selected nodes by the height step.", "선택 노드 올리기", "선택한 노드를 단계 높이만큼 올립니다.");
            Opt(nameof(Setting.LowerBinding), "Lower selected nodes", "Lowers the selected nodes by the height step.", "선택 노드 내리기", "선택한 노드를 단계 높이만큼 내립니다.");
            Opt(nameof(Setting.SmoothBinding), "Fit to terrain slope", "Moves the selected junctions onto the natural slope of the ground (the terrain before roads), and makes the connected roads enter at the same slope.", "지형 경사에 붙이기", "선택한 교차로를 원래 지형(도로를 놓기 전)의 경사에 맞추고, 연결된 도로가 같은 경사로 드나들게 합니다.");
            Opt(nameof(Setting.SlopeBinding), "Constant slope", "Sets a constant slope along the road from the first selected node to the last selected node.", "일정 경사", "처음 고른 노드에서 마지막 고른 노드까지 도로를 따라 경사가 일정하도록 맞춥니다.");
            Opt(nameof(Setting.NodeUndoBinding), "Undo last node edit", "Restores the heights from before the last edit. Remembers the last 20; lost when the game closes.", "마지막 편집 되돌리기", "마지막 편집 이전의 높이로 되돌립니다. 최근 20개까지 기억하며 게임을 끄면 사라집니다.");
            Opt(nameof(Setting.ResetBindings), "Reset all shortcuts", "Back to the defaults, for both tabs.", "단축키 모두 초기화", "두 탭의 단축키를 모두 기본값으로 되돌립니다.");
            Key(Setting.kToggleNodesAction, "Toggle node tool", "노드 높이 켜기/끄기");
            Key(Setting.kRaiseAction, "Raise nodes", "노드 올리기");
            Key(Setting.kLowerAction, "Lower nodes", "노드 내리기");
            Key(Setting.kSmoothAction, "Fit to terrain slope", "지형 경사에 붙이기");
            Key(Setting.kSlopeAction, "Constant slope", "일정 경사");
            Key(Setting.kNodeUndoAction, "Undo node edit", "노드 편집 되돌리기");

            Opt(nameof(Setting.HeightStep), "Height step (m)", "How much one press raises or lowers the selected nodes.", "높이 단계 (m)", "한 번 누를 때 선택 노드를 올리거나 내리는 높이입니다.");
            Opt(nameof(Setting.SmoothStrength), "Slope fit strength", "1 makes the roads enter the junction at the terrain's slope; lower values stay closer to their current slope. The junction height always follows the terrain.", "경사 붙이기 강도", "1이면 도로가 지형 경사 그대로 교차로를 드나듭니다. 낮을수록 지금 도로 경사에 가깝게 남깁니다. 교차로 높이는 항상 지형에 맞춥니다.");
            Opt(nameof(Setting.TiltReach), "Tilt reach (test)", "How far the whole-junction tilt carries into the connected roads. 100% fades out over the junction-side half of each road and 200% over the whole road, up to the next node; lower values fade out more sharply near the junction. Press Tilt again after changing it.", "기울임 범위 (시험)", "통째로 기울인 교차로가 연결 도로로 이어지는 범위입니다. 100%는 도로의 교차로 쪽 절반에, 200%는 다음 노드까지 도로 전체에 걸쳐 풀리고, 낮출수록 교차로 가까이에서 급하게 풀립니다. 바꾼 뒤에는 '통째로 기울이기'를 다시 누르세요.");

            Opt(nameof(Setting.UntiltAll), "Remove all tilts", "Removes every whole-junction tilt made since this city was loaded. Use it before saving a city you will share or open without this mod. Height, slope and terrain changes stay. It cannot find tilts that were saved earlier: select those junctions and press Remove tilt.", "모든 기울임 풀기", "이번에 도시를 불러온 뒤 통째로 기울인 교차로를 모두 풉니다. 세이브를 공유하거나 이 모드 없이 열 계획이면 저장하기 전에 누르세요. 높이·경사·지형 변경은 그대로 남습니다. 기운 채 저장했던 곳은 찾지 못하니, 그 교차로를 골라 '기울임 풀기'를 누르세요.");
            d[s.GetOptionWarningLocaleID(nameof(Setting.UntiltAll))] = ko
                ? "이번에 기울인 교차로를 모두 풉니다. 계속할까요?"
                : "Remove every tilt made since this city was loaded?";

            return d;
        }

        public void Unload()
        {
        }
    }
}
