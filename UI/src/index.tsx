import { ModRegistrar } from "cs2/modding";
import { Panel } from "mods/panel";
import { ToolbarButton } from "mods/toolbar-button";

const register: ModRegistrar = (moduleRegistry) => {
    // 게임 화면 왼쪽 위의 버튼. 패널은 두 도구 중 하나가 켜져 있을 때만 보인다.
    moduleRegistry.append("GameTopLeft", ToolbarButton);
    moduleRegistry.append("Game", Panel);
};

export default register;
