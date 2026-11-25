using Colossal.IO.AssetDatabase;
using Game.Input;
using Game.Modding;
using Game.Settings;
using TerrainCore;
using Unity.Entities;

namespace RoadTerrainConform
{
    [FileLocation(nameof(RoadTerrainConform))]
    [SettingsUITabOrder(kTab)]
    [SettingsUIGroupOrder(kKeyGroup, kShapeGroup, kActionGroup)]
    [SettingsUIShowGroupName(kKeyGroup, kShapeGroup, kActionGroup)]
    [SettingsUIKeyboardAction(kToggleAction, ActionType.Button, usages: new[] { Usages.kDefaultUsage, Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kApplyAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kUndoAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    public class Setting : ModSetting
    {
        public const string kTab = "Main";
        public const string kKeyGroup = "Keys";
        public const string kShapeGroup = "Shape";
        public const string kActionGroup = "Actions";
        public const string kToggleAction = "ToggleConform";
        public const string kApplyAction = "ApplyConform";
        public const string kUndoAction = "UndoConform";

        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        // ---- 단축키 (모두 설정 화면에서 바꿀 수 있다) ----

        [SettingsUIKeyboardBinding(BindingKeyboard.T, kToggleAction, ctrl: true, shift: true)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding ToggleBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Enter, kApplyAction)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding ApplyBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Z, kUndoAction, shift: true)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding UndoBinding { get; set; }

        [SettingsUISection(kTab, kKeyGroup)]
        public bool ResetBindings
        {
            set => ResetKeyBindings();
        }

        // ---- 맞춤 모양 ----

        /// <summary>도로 가장자리 바깥으로 지형을 도로 높이에 그대로 맞추는 폭(m).</summary>
        [SettingsUISlider(min = 0, max = 10, step = 0.5f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kShapeGroup)]
        public float Margin { get; set; }

        /// <summary>그 바깥으로 원래 지형과 이어주는 폭(m).</summary>
        [SettingsUISlider(min = 0, max = 60, step = 1f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kShapeGroup)]
        public float Falloff { get; set; }

        [SettingsUISection(kTab, kShapeGroup)]
        public SlopeShape Shape { get; set; }

        [SettingsUISection(kTab, kShapeGroup)]
        public CutFillMode Mode { get; set; }

        /// <summary>기반 높이맵을 도로면보다 낮춰 두는 양(m). TODO(검증 필요): 인게임에서 적정값 확인.</summary>
        [SettingsUISlider(min = 0, max = 1, step = 0.05f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kShapeGroup)]
        public float SurfaceOffset { get; set; }

        // ---- 실행 ----

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool ActivateTool
        {
            set => World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<ConformTool>()?.Activate();
        }

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool UndoLast
        {
            set => World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<ConformTool>()?.RequestUndo();
        }

        public ConformParams ToParams() => new ConformParams
        {
            Margin = Margin,
            Falloff = Falloff,
            SurfaceOffset = SurfaceOffset,
            Shape = Shape,
            Mode = Mode,
        };

        public override void SetDefaults()
        {
            var d = ConformParams.Default;
            Margin = d.Margin;
            Falloff = d.Falloff;
            SurfaceOffset = d.SurfaceOffset;
            Shape = d.Shape;
            Mode = d.Mode;
        }
    }
}
