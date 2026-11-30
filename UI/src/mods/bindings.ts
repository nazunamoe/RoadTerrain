import { bindValue, trigger } from "cs2/api";

/** PanelUISystem.kGroup과 같아야 한다. */
const GROUP = "roadTerrain";

export const MODE_NONE = 0;
export const MODE_CONFORM = 1;
export const MODE_NODES = 2;

/** PanelUISystem.BuildState가 만드는 JSON. 참/거짓 값은 0/1로 온다. */
export interface PanelState {
    mode: number;
    ko: number;
    selected: number;
    ready: number;
    undo: number;
    hoverSelectable: number;
    statusWarn: number;
    hover: string;
    status: string;
    skip: string;
    margin: number;
    falloff: number;
    surfaceOffset: number;
    shape: number;
    slopeAngle: number;
    cutFill: number;
    heightStep: number;
    smoothStrength: number;
    tiltReach: number;
}

const EMPTY: PanelState = {
    mode: MODE_NONE,
    ko: 0,
    selected: 0,
    ready: 0,
    undo: 0,
    hoverSelectable: 0,
    statusWarn: 0,
    hover: "",
    status: "",
    skip: "",
    margin: 0,
    falloff: 0,
    surfaceOffset: 0,
    shape: 0,
    slopeAngle: 35,
    cutFill: 0,
    heightStep: 0.5,
    smoothStrength: 1,
    tiltReach: 100,
};

export const stateBinding = bindValue<string>(GROUP, "state", "{}");

export function parseState(json: string): PanelState {
    try {
        return { ...EMPTY, ...JSON.parse(json) };
    } catch {
        return EMPTY;
    }
}

const call = (name: string) => () => trigger(GROUP, name);
const send = (name: string) => (value: number) => trigger(GROUP, name, value);

export const actions = {
    toggle: call("toggle"),
    close: call("close"),
    setMode: send("setMode"),
    apply: call("apply"),
    undo: call("undo"),
    clear: call("clear"),
    raise: call("raise"),
    lower: call("lower"),
    smooth: call("smooth"),
    slope: call("slope"),
    tilt: call("tilt"),
    untilt: call("untilt"),
    setMargin: send("setMargin"),
    setFalloff: send("setFalloff"),
    setSurfaceOffset: send("setSurfaceOffset"),
    setShape: send("setShape"),
    setSlopeAngle: send("setSlopeAngle"),
    setCutFill: send("setCutFill"),
    setHeightStep: send("setHeightStep"),
    setSmoothStrength: send("setSmoothStrength"),
    setTiltReach: send("setTiltReach"),
};
