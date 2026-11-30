using Game;

namespace RoadTerrain
{
    /// <summary>
    /// 설정 화면의 `모든 기울임 풀기`. 설정 화면에서는 요청만 남기고 여기서 처리한다.
    /// 게임의 도로 형상 계산(Modification4)보다 앞(Modification1)에서 Updated를 붙여야
    /// 같은 프레임에 형상과 차선이 원래대로 다시 계산된다. 그 뒤에 붙이면 기운 형상 위에 차선만 다시 만들어진다.
    /// 노드 도구는 설정 화면이 열려 있는 동안 돌지 않으므로 거치지 않는다.
    /// </summary>
    public partial class TiltResetSystem : GameSystemBase
    {
        private JunctionTiltSystem m_Tilt;
        private bool m_Requested;

        public void Request() => m_Requested = true;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tilt = World.GetOrCreateSystemManaged<JunctionTiltSystem>();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Requested = false;
        }

        protected override void OnUpdate()
        {
            if (!m_Requested)
            {
                return;
            }

            m_Requested = false;
            var nodes = m_Tilt.TiltedNodes();
            if (nodes.Length == 0)
            {
                // 목록은 이번에 불러온 뒤 기울인 것만 담는다.
                Mod.log.Info("모든 기울임 풀기: 이번에 기울인 교차로가 없습니다");
                return;
            }

            var edit = new NodeEdit(EntityManager);
            foreach (var node in nodes)
            {
                m_Tilt.Remove(node);
                edit.Touch(node);
            }

            Mod.log.Info($"모든 기울임 풀기: 교차로 {nodes.Length}개");
        }
    }
}
