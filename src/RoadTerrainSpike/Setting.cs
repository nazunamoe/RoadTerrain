using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;
using Unity.Entities;

namespace RoadTerrainSpike
{
    [FileLocation(nameof(RoadTerrainSpike))]
    [SettingsUITabOrder(kTab)]
    [SettingsUIGroupOrder(kValueGroup, kActionGroup)]
    [SettingsUIShowGroupName(kValueGroup, kActionGroup)]
    public class Setting : ModSetting
    {
        public const string kTab = "Spike";
        public const string kValueGroup = "Values";
        public const string kActionGroup = "Actions";

        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        // 슬라이더 값은 "원래 값에 더하는 양(m)"이다. 단위/부호 의미는 인게임 시험으로 확인하는 중. TODO(검증 필요)
        [SettingsUISlider(min = -30, max = 30, step = 0.5f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kValueGroup)]
        public float MinHeightDelta { get; set; }

        [SettingsUISlider(min = -30, max = 30, step = 0.5f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kValueGroup)]
        public float MaxHeightDelta { get; set; }

        [SettingsUISlider(min = -30, max = 30, step = 0.5f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kValueGroup)]
        public float ClipHeightDelta { get; set; }

        [SettingsUISlider(min = -10, max = 10, step = 0.5f, unit = "floatSingleFraction")]
        [SettingsUISection(kTab, kValueGroup)]
        public float WidthOffsetDelta { get; set; }

        /// <summary>TerrainComposition이 없는 합성에도 붙여서 값을 적용한다.</summary>
        [SettingsUISection(kTab, kValueGroup)]
        public bool AddToAllCompositions { get; set; }

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool ApplyNow
        {
            set => Spike()?.RequestApply();
        }

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool ResetNow
        {
            set => Spike()?.RequestReset();
        }

        [SettingsUIButton]
        [SettingsUISection(kTab, kActionGroup)]
        public bool DumpNow
        {
            set => Spike()?.RequestDump();
        }

        private static SpikeSystem Spike() =>
            World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<SpikeSystem>();

        public override void SetDefaults()
        {
            MinHeightDelta = 0f;
            MaxHeightDelta = 0f;
            ClipHeightDelta = 0f;
            WidthOffsetDelta = 0f;
            AddToAllCompositions = true;
        }
    }
}
