using Colossal.IO.AssetDatabase;
using Game;
using Game.Input;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using TerrainCore;
using Unity.Entities;
using Unity.Mathematics;

namespace RoadTerrain
{
    [FileLocation(nameof(RoadTerrain))]
    [SettingsUITabOrder(kTerrainTab, kNodeTab)]
    [SettingsUIGroupOrder(kTerrainKeyGroup, kShapeGroup, kNodeKeyGroup, kEditGroup)]
    [SettingsUIShowGroupName(kTerrainKeyGroup, kShapeGroup, kNodeKeyGroup, kEditGroup)]
    [SettingsUIKeyboardAction(kToggleConformAction, ActionType.Button, usages: new[] { Usages.kDefaultUsage, Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kApplyAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kConformUndoAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kToggleNodesAction, ActionType.Button, usages: new[] { Usages.kDefaultUsage, Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kRaiseAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kLowerAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kSmoothAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kSlopeAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kNodeUndoAction, ActionType.Button, usages: new[] { Usages.kToolUsage })]
    public class Setting : ModSetting
    {
        public const string kTerrainTab = "Terrain";
        public const string kNodeTab = "Nodes";
        public const string kTerrainKeyGroup = "TerrainKeys";
        public const string kShapeGroup = "Shape";
        public const string kNodeKeyGroup = "NodeKeys";
        public const string kEditGroup = "Edit";

        public const string kToggleConformAction = "ToggleConform";
        public const string kApplyAction = "ApplyConform";
        public const string kConformUndoAction = "UndoConform";
        public const string kToggleNodesAction = "ToggleNodes";
        public const string kRaiseAction = "RaiseNodes";
        public const string kLowerAction = "LowerNodes";
        public const string kSmoothAction = "SmoothNodes";
        public const string kSlopeAction = "SlopeNodes";
        public const string kNodeUndoAction = "UndoNodes";

        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        // ---- 지형 맞춤: 단축키 ----

        [SettingsUIKeyboardBinding(BindingKeyboard.T, kToggleConformAction, ctrl: true, shift: true)]
        [SettingsUISection(kTerrainTab, kTerrainKeyGroup)]
        public ProxyBinding ToggleConformBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Enter, kApplyAction)]
        [SettingsUISection(kTerrainTab, kTerrainKeyGroup)]
        public ProxyBinding ApplyBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Z, kConformUndoAction, shift: true)]
        [SettingsUISection(kTerrainTab, kTerrainKeyGroup)]
        public ProxyBinding ConformUndoBinding { get; set; }

        // ---- 지형 맞춤: 모양 (패널에서도 바꾼다. 범위는 아래 Set* 와 같아야 한다) ----

        /// <summary>도로 가장자리 바깥으로 지형을 도로 높이에 그대로 맞추는 폭(m).</summary>
        [SettingsUISlider(min = 0, max = 10, step = 0.5f, unit = "floatSingleFraction")]
        [SettingsUISection(kTerrainTab, kShapeGroup)]
        public float Margin { get; set; }

        /// <summary>그 바깥으로 원래 지형과 이어주는 폭(m). 비탈 모양이 각도면 최대 폭.</summary>
        [SettingsUISlider(min = 0, max = 60, step = 1f, unit = "floatSingleFraction")]
        [SettingsUISection(kTerrainTab, kShapeGroup)]
        public float Falloff { get; set; }

        [SettingsUISection(kTerrainTab, kShapeGroup)]
        public SlopeShape Shape { get; set; }

        /// <summary>비탈면 각도(도). 비탈 모양이 각도일 때만 쓴다.</summary>
        [SettingsUISlider(min = 5, max = 60, step = 5, unit = "integer")]
        [SettingsUISection(kTerrainTab, kShapeGroup)]
        public int SlopeAngle { get; set; }

        [SettingsUISection(kTerrainTab, kShapeGroup)]
        public CutFillMode Mode { get; set; }

        /// <summary>기반 높이맵을 도로면보다 낮춰 두는 양(m). TODO(검증 필요): 인게임에서 적정값 확인.</summary>
        [SettingsUISlider(min = 0, max = 1, step = 0.05f, unit = "floatSingleFraction")]
        [SettingsUISection(kTerrainTab, kShapeGroup)]
        public float SurfaceOffset { get; set; }

        // ---- 노드 높이: 단축키 ----

        [SettingsUIKeyboardBinding(BindingKeyboard.N, kToggleNodesAction, ctrl: true, shift: true)]
        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public ProxyBinding ToggleNodesBinding { get; set; }

        // Ctrl을 붙인다: PageUp/PageDown은 Move It의 올리기·내리기 키라 습관이 겹친다.
        [SettingsUIKeyboardBinding(BindingKeyboard.PageUp, kRaiseAction, ctrl: true)]
        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public ProxyBinding RaiseBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.PageDown, kLowerAction, ctrl: true)]
        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public ProxyBinding LowerBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Home, kSmoothAction, ctrl: true)]
        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public ProxyBinding SmoothBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.End, kSlopeAction, ctrl: true)]
        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public ProxyBinding SlopeBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.X, kNodeUndoAction, shift: true)]
        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public ProxyBinding NodeUndoBinding { get; set; }

        [SettingsUISection(kNodeTab, kNodeKeyGroup)]
        public bool ResetBindings
        {
            set => ResetKeyBindings();
        }

        // ---- 노드 높이: 편집 ----

        /// <summary>한 번에 올리거나 내리는 높이(m).</summary>
        [SettingsUISlider(min = 0.1f, max = 5f, step = 0.1f, unit = "floatSingleFraction")]
        [SettingsUISection(kNodeTab, kEditGroup)]
        public float HeightStep { get; set; }

        /// <summary>
        /// 지형 경사에 붙이기 강도. 1이면 도로가 지형 경사 그대로 교차로를 드나든다.
        /// (이름의 "Smooth"는 저장된 설정 파일과 이어지도록 남겨 둔 것. SmoothBinding·kSmoothAction도 같다.)
        /// </summary>
        [SettingsUISlider(min = 0.1f, max = 1f, step = 0.05f, unit = "floatSingleFraction")]
        [SettingsUISection(kNodeTab, kEditGroup)]
        public float SmoothStrength { get; set; }

        /// <summary>통째로 기울이기(시험)가 연결 도로로 이어지는 범위(%). 100이면 교차로 쪽 절반, 200이면 도로 전체에 걸쳐 풀린다.</summary>
        [SettingsUISlider(min = 0, max = 200, step = 25, unit = "percentage")]
        [SettingsUISection(kNodeTab, kEditGroup)]
        public int TiltReach { get; set; }

        /// <summary>이번에 불러온 뒤 기울인 교차로를 모두 푼다. 세이브를 배포하거나 모드 없이 열기 전에 쓴다.</summary>
        [SettingsUIButton]
        [SettingsUIConfirmation]
        [SettingsUIDisableByCondition(typeof(Setting), nameof(NotInGame))]
        [SettingsUISection(kNodeTab, kEditGroup)]
        public bool UntiltAll
        {
            set => World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TiltResetSystem>()?.Request();
        }

        public static bool NotInGame() => GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game;

        // ---- 패널에서 바꿀 때: 설정 화면의 범위·단계에 맞춰 자른다 ----

        public void SetMargin(float v) => Margin = Snap(v, 0f, 10f, 0.5f);

        public void SetFalloff(float v) => Falloff = Snap(v, 0f, 60f, 1f);

        public void SetSlopeAngle(float v) => SlopeAngle = (int)Snap(v, 5f, 60f, 5f);

        public void SetSurfaceOffset(float v) => SurfaceOffset = Snap(v, 0f, 1f, 0.05f);

        public void SetHeightStep(float v) => HeightStep = Snap(v, 0.1f, 5f, 0.1f);

        public void SetSmoothStrength(float v) => SmoothStrength = Snap(v, 0.1f, 1f, 0.05f);

        public void SetTiltReach(float v) => TiltReach = (int)Snap(v, 0f, 200f, 25f);

        private static float Snap(float v, float min, float max, float step) => math.clamp(math.round(v / step) * step, min, max);

        public ConformParams ToParams() => new ConformParams
        {
            Margin = Margin,
            Falloff = Falloff,
            SurfaceOffset = SurfaceOffset,
            Shape = Shape,
            Angle = SlopeAngle,
            Mode = Mode,
        };

        public override void SetDefaults()
        {
            var d = ConformParams.Default;
            Margin = d.Margin;
            Falloff = d.Falloff;
            SurfaceOffset = d.SurfaceOffset;
            Shape = d.Shape;
            SlopeAngle = (int)d.Angle;
            Mode = d.Mode;
            HeightStep = 0.5f;
            SmoothStrength = 1f;
            TiltReach = 100;
        }
    }
}
