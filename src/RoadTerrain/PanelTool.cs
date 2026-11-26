using Game.Input;
using Game.Prefabs;
using Game.Tools;

namespace RoadTerrain
{
    /// <summary>
    /// 두 도구의 공통 부분: 패널에 보여 줄 상태(안내 문구·선택 수·마우스 대상)와 패널 버튼 요청.
    /// 패널 버튼은 여기에 요청만 남기고, 실제 편집은 도구가 자기 OnUpdate에서 한다.
    /// </summary>
    public abstract partial class PanelTool : ToolBaseSystem
    {
        private bool m_UndoRequested;
        private bool m_ClearRequested;

        public override PrefabBase GetPrefab() => null;

        public override bool TrySetPrefab(PrefabBase prefab) => false;

        /// <summary>마지막으로 한 일(패널에 표시). 비어 있으면 표시하지 않는다.</summary>
        public string Status { get; private set; } = string.Empty;

        public bool StatusIsWarning { get; private set; }

        /// <summary>마우스 아래에 있는 것의 설명(패널에 표시).</summary>
        public string HoverText { get; protected set; } = string.Empty;

        /// <summary>마우스 아래 것을 클릭해 고를 수 있는지.</summary>
        public bool HoverSelectable { get; protected set; }

        /// <summary>선택한 것 가운데 적용할 수 있는 개수.</summary>
        public int ReadyCount { get; protected set; }

        /// <summary>선택했지만 적용할 수 없는 것의 이유(첫 번째). 없으면 빈 문자열.</summary>
        public string SkipText { get; protected set; } = string.Empty;

        public abstract int SelectedCount { get; }

        public abstract int UndoCount { get; }

        public void Activate() => m_ToolSystem.activeTool = this;

        public void Deactivate()
        {
            if (m_ToolSystem.activeTool == this)
            {
                m_ToolSystem.activeTool = m_DefaultToolSystem;
            }
        }

        public bool IsActive => m_ToolSystem.activeTool == this;

        public void RequestUndo() => m_UndoRequested = true;

        public void RequestClear() => m_ClearRequested = true;

        protected bool TakeUndoRequest() => Take(ref m_UndoRequested);

        protected bool TakeClearRequest() => Take(ref m_ClearRequested);

        protected static bool Take(ref bool request)
        {
            bool value = request;
            request = false;
            return value;
        }

        protected static bool Pressed(ProxyAction action) => action != null && action.WasPressedThisFrame();

        protected static bool MouseOverUI => InputManager.instance != null && InputManager.instance.mouseOverUI;

        /// <summary>패널에 보여 주고 로그에도 남긴다.</summary>
        protected void Note(string en, string ko, bool warning = false)
        {
            Status = Mod.Text(en, ko);
            StatusIsWarning = warning;
            Mod.log.Info($"{toolID}: {ko}");
        }

        protected void ResetPanelState()
        {
            Status = string.Empty;
            StatusIsWarning = false;
            HoverText = string.Empty;
            HoverSelectable = false;
            ReadyCount = 0;
            SkipText = string.Empty;
        }

        protected ProxyAction EnableKey(string actionName)
        {
            var action = Mod.Options?.GetAction(actionName);
            if (action != null)
            {
                action.shouldBeEnabled = true;
            }

            return action;
        }

        protected static void DisableKeys(params ProxyAction[] actions)
        {
            foreach (var action in actions)
            {
                if (action != null)
                {
                    action.shouldBeEnabled = false;
                }
            }
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            secondaryApplyAction.shouldBeEnabled = true;
        }

        protected override void OnStopRunning()
        {
            applyAction.shouldBeEnabled = false;
            secondaryApplyAction.shouldBeEnabled = false;
            // 꺼진 뒤에 남은 요청이 다음에 켤 때 실행되면 안 된다.
            m_UndoRequested = false;
            m_ClearRequested = false;
            HoverText = string.Empty;
            HoverSelectable = false;
            base.OnStopRunning();
        }
    }
}
