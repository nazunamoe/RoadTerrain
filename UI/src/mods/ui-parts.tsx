import { useCallback, useEffect, useRef, useState } from "react";
import styles from "./panel.module.scss";

export interface Position {
    x: number;
    y: number;
}

function loadPosition(key: string, fallback: Position): Position {
    try {
        const raw = window.localStorage?.getItem(key);
        return raw ? { ...fallback, ...JSON.parse(raw) } : fallback;
    } catch {
        return fallback;
    }
}

function savePosition(key: string, value: Position) {
    try {
        window.localStorage?.setItem(key, JSON.stringify(value));
    } catch {
        // 저장하지 못해도 패널은 동작한다.
    }
}

/** 제목 줄을 끌어 창을 옮긴다. 위치는 화면 안으로 제한하고 기억한다. */
export function useDraggable(storageKey: string, initial: Position, width: number) {
    const [pos, setPos] = useState<Position>(() => loadPosition(storageKey, initial));
    const drag = useRef<{ dx: number; dy: number } | null>(null);
    const latest = useRef(pos);
    latest.current = pos;

    const clamp = useCallback(
        (p: Position): Position => {
            const maxX = Math.max(0, window.innerWidth - Math.min(width, window.innerWidth));
            const maxY = Math.max(0, window.innerHeight - 48);
            return { x: Math.min(Math.max(0, p.x), maxX), y: Math.min(Math.max(0, p.y), maxY) };
        },
        [width]
    );

    useEffect(() => {
        const move = (e: MouseEvent) => {
            if (drag.current) {
                setPos(clamp({ x: e.clientX - drag.current.dx, y: e.clientY - drag.current.dy }));
            }
        };
        const up = () => {
            if (drag.current) {
                drag.current = null;
                savePosition(storageKey, latest.current);
            }
        };
        window.addEventListener("mousemove", move);
        window.addEventListener("mouseup", up);
        return () => {
            window.removeEventListener("mousemove", move);
            window.removeEventListener("mouseup", up);
        };
    }, [clamp, storageKey]);

    // 해상도가 바뀌어도 창이 화면 안에 있게 한다.
    useEffect(() => {
        const fix = () => setPos((p) => clamp(p));
        fix();
        window.addEventListener("resize", fix);
        return () => window.removeEventListener("resize", fix);
    }, [clamp]);

    const onHandleDown = (e: React.MouseEvent) => {
        if (e.button !== 0) {
            return;
        }
        drag.current = { dx: e.clientX - latest.current.x, dy: e.clientY - latest.current.y };
        e.preventDefault();
        e.stopPropagation();
    };

    const reset = () => {
        setPos(initial);
        savePosition(storageKey, initial);
    };

    return { pos, onHandleDown, reset };
}

export const Segmented = ({ options, value, onChange }: { options: { value: number; label: string }[]; value: number; onChange: (v: number) => void }) => (
    <div className={styles.segmented}>
        {options.map((o) => (
            <button key={o.value} className={`${styles.segment} ${o.value === value ? styles.segmentOn : ""}`} onClick={() => onChange(o.value)}>
                {o.label}
            </button>
        ))}
    </div>
);

/** 값의 범위와 단계 맞춤은 C# 쪽(Setting.Set*)에서 한다. */
export const Stepper = ({ label, value, unit, step, onChange }: { label: string; value: number; unit: string; step: number; onChange: (v: number) => void }) => (
    <div className={styles.stepper}>
        <div className={styles.stepperLabel}>{label}</div>
        <button className={styles.stepButton} onClick={() => onChange(value - step)}>
            -
        </button>
        <div className={styles.stepValue}>{unit ? `${value} ${unit}` : `${value}`}</div>
        <button className={styles.stepButton} onClick={() => onChange(value + step)}>
            +
        </button>
    </div>
);
