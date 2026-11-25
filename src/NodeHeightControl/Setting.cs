using Colossal.IO.AssetDatabase;
using Game.Input;
using Game.Modding;
using Game.Settings;
using Unity.Entities;

namespace NodeHeightControl
{
    [FileLocation(nameof(NodeHeightControl))]
    [SettingsUITabOrder(kTab)]
    [SettingsUIGroupOrder(kKeyGroup, kEditGroup, kActionGroup)]
    [SettingsUIShowGroupName(kKeyGroup, kEditGroup, kActionGroup)]
    [SettingsUIKeyboardAction(kToggleAction, ActionType.Button, usages: new[] { Usages.kDefaultUsage, Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kRaiseAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kLowerAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kSmoothAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kSlopeAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kUndoAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    public class Setting : ModSetting
    {
        public const string kTab = "Main";
        public const string kKeyGroup = "Keys";
        public const string kEditGroup = "Edit";
        public const string kActionGroup = "Actions";
        public const string kToggleAction = "ToggleNodes";
        public const string kRaiseAction = "RaiseNodes";
        public const string kLowerAction = "LowerNodes";
        public const string kSmoothAction = "SmoothNodes";
        public const string kSlopeAction = "SlopeNodes";
        public const string kUndoAction = "UndoNodes";

        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        [SettingsUIKeyboardBinding(BindingKeyboard.N, kToggleAction, ctrl: true, shift: true)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding ToggleBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.PageUp, kRaiseAction)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding RaiseBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.PageDown, kLowerAction)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding LowerBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Home, kSmoothAction)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding SmoothBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.End, kSlopeAction)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding SlopeBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.X, kUndoAction, shift: true)]
        [SettingsUISection(kTab, kKeyGroup)]
        public ProxyBinding UndoBinding { get; set; }

        [SettingsUISection(kTab, kKeyGroup)]
        public bool ResetBindings
        {
            set => ResetKeyBindings();
        }

        /// <summary>키 한 번에 올리거나 내리는 높이(m).</summary>
        [SettingsUISlider(min = 0.1f, max = 5f, step = 0.1f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kEditGroup)]
        public float HeightStep { get; set; }

        /// <summary>진입 구간 다듬기 강도. 1이면 노드에서 완전히 수평으로 출발한다.</summary>
        [SettingsUISlider(min = 0.1f, max = 1f, step = 0.05f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kEditGroup)]
        public float SmoothStrength { get; set; }

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool ActivateTool
        {
            set => World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<NodeTool>()?.Activate();
        }

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool UndoLast
        {
            set => World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<NodeTool>()?.RequestUndo();
        }

        public override void SetDefaults()
        {
            HeightStep = 0.5f;
            SmoothStrength = 1f;
        }
    }
}
