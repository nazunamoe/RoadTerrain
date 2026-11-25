using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Colossal.Localization;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;

namespace RoadTerrainSpike
{
    public class Mod : IMod
    {
        public static ILog log = LogManager.GetLogger(nameof(RoadTerrainSpike)).SetShowsErrorsInUI(false);

        public static Setting Options { get; private set; }

        private LocaleSource m_En;
        private LocaleSource m_Ko;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"{nameof(RoadTerrainSpike)} loading");

            Options = new Setting(this);
            Options.RegisterInOptionsUI();
            m_En = new LocaleSource(Options, false);
            m_Ko = new LocaleSource(Options, true);
            GameManager.instance.localizationManager.AddSource("en-US", m_En);
            GameManager.instance.localizationManager.AddSource("ko-KR", m_Ko);
            AssetDatabase.global.LoadSettings(nameof(RoadTerrainSpike), Options, new Setting(this));

            updateSystem.UpdateAt<SpikeSystem>(SystemUpdatePhase.Modification1);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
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

    /// <summary>시험용 옵션 화면 문구 (영어/한국어).</summary>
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

            void Opt(string name, string en, string enDesc, string ko, string koDesc)
            {
                d[s.GetOptionLabelLocaleID(name)] = m_Ko ? ko : en;
                d[s.GetOptionDescLocaleID(name)] = m_Ko ? koDesc : enDesc;
            }

            d[s.GetSettingsLocaleID()] = "Road Terrain Spike";
            d[s.GetOptionTabLocaleID(Setting.kTab)] = m_Ko ? "시험" : "Spike";
            d[s.GetOptionGroupLocaleID(Setting.kValueGroup)] = m_Ko ? "값 (원래 값에 더함)" : "Values (added to the original)";
            d[s.GetOptionGroupLocaleID(Setting.kActionGroup)] = m_Ko ? "실행" : "Actions";

            Opt(nameof(Setting.MinHeightDelta), "Min height offset +", "Added to every road composition's m_MinHeightOffset (how far terrain may sit below the road surface). Meaning of the sign is what this test finds out.",
                "최소 높이 오프셋 +", "모든 도로 합성의 m_MinHeightOffset에 더합니다(지형이 도로면보다 얼마나 아래까지 허용되는지). 부호의 의미를 이 시험으로 확인합니다.");
            Opt(nameof(Setting.MaxHeightDelta), "Max height offset +", "Added to m_MaxHeightOffset (how far terrain may sit above the road surface).",
                "최대 높이 오프셋 +", "m_MaxHeightOffset에 더합니다(지형이 도로면보다 얼마나 위까지 허용되는지).");
            Opt(nameof(Setting.ClipHeightDelta), "Clip height offset +", "Added to m_ClipHeightOffset (both numbers).",
                "클립 높이 오프셋 +", "m_ClipHeightOffset(두 값 모두)에 더합니다.");
            Opt(nameof(Setting.WidthOffsetDelta), "Width offset +", "Added to m_WidthOffset (left and right).",
                "폭 오프셋 +", "m_WidthOffset(좌·우 모두)에 더합니다.");
            Opt(nameof(Setting.AddToAllCompositions), "Also roads without terrain data", "Adds the terrain data to compositions that have none, so the values apply to them too.",
                "지형 데이터 없는 도로에도 적용", "지형 데이터가 없는 합성에도 데이터를 붙여서 값이 적용되게 합니다.");
            Opt(nameof(Setting.ApplyNow), "Apply", "Writes the values and marks ALL roads as updated so the terrain is redrawn. Use a small test save: every road is recalculated.",
                "적용", "값을 쓰고 모든 도로에 갱신 표시를 해서 지형을 다시 그리게 합니다. 모든 도로가 다시 계산되니 작은 시험용 세이브에서 쓰세요.");
            Opt(nameof(Setting.ResetNow), "Restore original", "Puts the original values back and redraws.",
                "원래대로", "원래 값으로 되돌리고 다시 그립니다.");
            Opt(nameof(Setting.DumpNow), "Log current values", "Writes every composition's terrain values to the log (Logs/RoadTerrainSpike.log).",
                "현재 값을 로그로 남기기", "모든 합성의 지형 값을 로그에 남깁니다(Logs/RoadTerrainSpike.log).");

            return d;
        }

        public void Unload()
        {
        }
    }
}
