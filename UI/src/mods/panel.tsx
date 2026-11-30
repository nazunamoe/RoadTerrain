import { useValue } from "cs2/api";
import { Scrollable } from "cs2/ui";
import { actions, MODE_CONFORM, MODE_NODES, MODE_NONE, PanelState, parseState, stateBinding } from "mods/bindings";
import { TextKey, T } from "mods/texts";
import { Segmented, Stepper, useDraggable } from "mods/ui-parts";
import styles from "./panel.module.scss";

const PANEL_WIDTH = 360;
/** 본문의 최대 높이(rem). 화면이 낮아도 창이 넘치지 않게 하고 스크롤한다. */
const BODY_MAX = 620;
const POS_KEY = "roadTerrain.panelPos";
const DEFAULT_POS = { x: 12, y: 120 };
/** TerrainCore.SlopeShape.Angle */
const SHAPE_ANGLE = 3;

type Tr = (key: TextKey) => string;

function StatusCard({ state, t }: { state: PanelState; t: Tr }) {
    const stats: [TextKey, number][] = [
        ["selected", state.selected],
        ["ready", state.ready],
        ["undoCount", state.undo],
    ];
    return (
        <div className={styles.card}>
            <div className={styles.stats}>
                {stats.map(([key, value]) => (
                    <div key={key} className={styles.stat}>
                        <div className={styles.statValue}>{value}</div>
                        <div className={styles.statLabel}>{t(key)}</div>
                    </div>
                ))}
            </div>
            <div className={`${styles.pointer} ${state.hoverSelectable ? styles.pointerOn : ""}`}>{`${t("pointer")}: ${state.hover}`}</div>
            {state.status !== "" && <div className={state.statusWarn ? styles.warning : styles.status}>{state.status}</div>}
            {state.skip !== "" && <div className={styles.warning}>{`${t("skipped")}: ${state.skip}`}</div>}
        </div>
    );
}

function Button({ label, onClick, disabled, primary }: { label: string; onClick: () => void; disabled?: boolean; primary?: boolean }) {
    return (
        <button className={`${styles.button} ${primary ? styles.primary : ""} ${disabled ? styles.disabled : ""}`} disabled={disabled} onClick={onClick}>
            {label}
        </button>
    );
}

function ConformActions({ state, t }: { state: PanelState; t: Tr }) {
    return (
        <div className={styles.actions}>
            <div className={styles.buttonRow}>
                <Button primary label={t("apply")} disabled={state.ready === 0} onClick={actions.apply} />
            </div>
            <div className={styles.buttonRow}>
                <Button label={t("undo")} disabled={state.undo === 0} onClick={actions.undo} />
                <Button label={t("clear")} disabled={state.selected === 0} onClick={actions.clear} />
            </div>
        </div>
    );
}

function NodeActions({ state, t }: { state: PanelState; t: Tr }) {
    const none = state.ready === 0;
    const step = `${state.heightStep} m`;
    return (
        <div className={styles.actions}>
            <div className={styles.buttonRow}>
                <Button primary label={`${t("raise")} +${step}`} disabled={none} onClick={actions.raise} />
                <Button primary label={`${t("lower")} -${step}`} disabled={none} onClick={actions.lower} />
            </div>
            <div className={styles.buttonRow}>
                <Button label={t("smooth")} disabled={none} onClick={actions.smooth} />
                <Button label={t("slope")} disabled={state.ready < 2} onClick={actions.slope} />
            </div>
            <div className={styles.buttonRow}>
                <Button primary label={t("tilt")} disabled={none} onClick={actions.tilt} />
                <Button label={t("untilt")} disabled={state.selected === 0} onClick={actions.untilt} />
            </div>
            <div className={styles.help}>{t("tiltNote")}</div>
            <div className={styles.buttonRow}>
                <Button label={t("undo")} disabled={state.undo === 0} onClick={actions.undo} />
                <Button label={t("clear")} disabled={state.selected === 0} onClick={actions.clear} />
            </div>
        </div>
    );
}

function ConformSettings({ state, t }: { state: PanelState; t: Tr }) {
    const byAngle = state.shape === SHAPE_ANGLE;
    return (
        <div className={styles.card}>
            <div className={styles.heading}>{t("settings")}</div>
            <Stepper label={t("margin")} value={state.margin} unit="m" step={0.5} onChange={actions.setMargin} />
            <Stepper label={t(byAngle ? "maxWidth" : "falloff")} value={state.falloff} unit="m" step={1} onChange={actions.setFalloff} />
            <Stepper label={t("surfaceOffset")} value={state.surfaceOffset} unit="m" step={0.05} onChange={actions.setSurfaceOffset} />
            <div className={styles.label}>{t("shape")}</div>
            <Segmented
                value={state.shape}
                onChange={actions.setShape}
                // 값은 TerrainCore.SlopeShape 순서와 같아야 한다.
                options={[
                    { value: 0, label: t("smoothShape") },
                    { value: 1, label: t("linearShape") },
                    { value: 2, label: t("steepShape") },
                    { value: SHAPE_ANGLE, label: t("angleShape") },
                ]}
            />
            {byAngle && (
                <>
                    <Stepper label={t("slopeAngle")} value={state.slopeAngle} unit="°" step={5} onChange={actions.setSlopeAngle} />
                    <div className={styles.help}>{t("angleNote")}</div>
                </>
            )}
            <div className={styles.label}>{t("cutFill")}</div>
            <Segmented
                value={state.cutFill}
                onChange={actions.setCutFill}
                // 값은 TerrainCore.CutFillMode 순서와 같아야 한다.
                options={[
                    { value: 0, label: t("both") },
                    { value: 1, label: t("cutOnly") },
                    { value: 2, label: t("fillOnly") },
                ]}
            />
        </div>
    );
}

function NodeSettings({ state, t }: { state: PanelState; t: Tr }) {
    return (
        <div className={styles.card}>
            <div className={styles.heading}>{t("settings")}</div>
            <Stepper label={t("heightStep")} value={state.heightStep} unit="m" step={0.1} onChange={actions.setHeightStep} />
            <Stepper label={t("smoothStrength")} value={state.smoothStrength} unit="" step={0.05} onChange={actions.setSmoothStrength} />
            <Stepper label={t("tiltReach")} value={state.tiltReach} unit="%" step={25} onChange={actions.setTiltReach} />
            <div className={styles.help}>{t("tiltReachNote")}</div>
        </div>
    );
}

export const Panel = () => {
    const state = parseState(useValue(stateBinding));
    const { pos, onHandleDown, reset } = useDraggable(POS_KEY, DEFAULT_POS, PANEL_WIDTH);

    if (state.mode === MODE_NONE) {
        return null;
    }

    const t: Tr = (key) => T[key][state.ko ? 1 : 0];
    const nodes = state.mode === MODE_NODES;

    return (
        <div className={styles.window} style={{ left: `${pos.x}px`, top: `${pos.y}px`, width: `${PANEL_WIDTH}rem` }}>
            <div className={styles.titleBar} onMouseDown={onHandleDown}>
                <div className={styles.title}>Road Terrain</div>
                <button className={styles.titleButton} onMouseDown={(e) => e.stopPropagation()} onClick={reset}>
                    {t("resetPos")}
                </button>
                <button className={styles.titleButton} onMouseDown={(e) => e.stopPropagation()} onClick={actions.close}>
                    {t("close")}
                </button>
            </div>

            <Scrollable className={styles.body} style={{ maxHeight: `${BODY_MAX}rem` }} vertical>
                <Segmented
                    value={state.mode}
                    onChange={actions.setMode}
                    options={[
                        { value: MODE_CONFORM, label: t("tabConform") },
                        { value: MODE_NODES, label: t("tabNodes") },
                    ]}
                />
                <div className={styles.help}>{t(nodes ? "helpNodes" : "helpConform")}</div>
                <StatusCard state={state} t={t} />
                {nodes ? <NodeActions state={state} t={t} /> : <ConformActions state={state} t={t} />}
                {nodes ? <NodeSettings state={state} t={t} /> : <ConformSettings state={state} t={t} />}
            </Scrollable>
        </div>
    );
};
