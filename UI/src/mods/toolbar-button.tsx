import { useValue } from "cs2/api";
import { FloatingButton } from "cs2/ui";
import { actions, MODE_NONE, parseState, stateBinding } from "mods/bindings";

/** 게임에 들어 있는 아이콘 (Cities2_Data/Content/Game/UI/Media). */
const ICON = "Media/Game/Icons/TerrainHeight.svg";

export const ToolbarButton = () => {
    const state = parseState(useValue(stateBinding));
    return <FloatingButton src={ICON} selected={state.mode !== MODE_NONE} tooltipLabel="Road Terrain" onSelect={actions.toggle} />;
};
