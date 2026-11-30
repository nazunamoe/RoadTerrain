using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Unity.Entities;

namespace RoadTerrain
{
    public class Mod : IMod
    {
        public static ILog log = LogManager.GetLogger(nameof(RoadTerrain)).SetShowsErrorsInUI(false);

        public static Setting Options { get; private set; }

        public static bool IsKorean => GameManager.instance?.localizationManager?.activeLocaleId == "ko-KR";

        /// <summary>게임 언어에 맞는 문구.</summary>
        public static string Text(string en, string ko) => IsKorean ? ko : en;

        private LocaleSource m_En;
        private LocaleSource m_Ko;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"{nameof(RoadTerrain)} {typeof(Mod).Assembly.GetName().Version} loading");

            Options = new Setting(this);
            Options.RegisterInOptionsUI();
            m_En = new LocaleSource(Options, false);
            m_Ko = new LocaleSource(Options, true);
            GameManager.instance.localizationManager.AddSource("en-US", m_En);
            GameManager.instance.localizationManager.AddSource("ko-KR", m_Ko);
            // 단축키는 설정을 불러오기 전에 등록해야 저장된 변경이 적용된다(공식 템플릿 순서).
            Options.RegisterKeyBindings();
            AssetDatabase.global.LoadSettings(nameof(RoadTerrain), Options, new Setting(this));

            updateSystem.UpdateAt<ConformTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NodeTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<PanelUISystem>(SystemUpdatePhase.UIUpdate);
            // 게임의 도로 형상 계산 바로 뒤(차선 계산 앞)에서 기울인 교차로의 높이를 다시 쓴다.
            updateSystem.UpdateAfter<JunctionTiltSystem, Game.Net.GeometrySystem>(SystemUpdatePhase.Modification4);
            // 설정의 `모든 기울임 풀기`는 형상 계산보다 앞에서 처리한다.
            updateSystem.UpdateAt<TiltResetSystem>(SystemUpdatePhase.Modification1);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                var tools = world.GetExistingSystemManaged<Game.Tools.ToolSystem>();
                if (tools != null && tools.activeTool is PanelTool)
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
}
