/** 패널 문구: [영어, 한국어]. 상태 문구는 C# 쪽에서 언어에 맞춰 보낸다. */
export const T = {
    tabConform: ["Terrain", "지형 맞춤"],
    tabNodes: ["Node height", "노드 높이"],
    close: ["Close", "닫기"],
    resetPos: ["Reset position", "창 위치 되돌리기"],

    helpConform: [
        "Click roads to select them, then Apply. Right click clears the selection, or closes when nothing is selected.",
        "도로를 클릭해 고른 뒤 적용을 누르세요. 우클릭은 선택을 비우고, 선택이 없으면 닫습니다.",
    ],
    helpNodes: [
        "Click road ends or junctions to select them. For a constant slope, click them in order. Right click clears or closes.",
        "도로 끝이나 교차로를 클릭해 고르세요. 일정 경사는 지나갈 순서대로 클릭합니다. 우클릭은 비우기/닫기입니다.",
    ],

    selected: ["Selected", "선택"],
    ready: ["Can apply", "적용 가능"],
    undoCount: ["Undo steps", "되돌리기"],
    pointer: ["Pointer", "마우스"],
    skipped: ["Skipped", "제외되는 이유"],

    apply: ["Apply to selected roads", "선택한 도로에 적용"],
    undo: ["Undo", "되돌리기"],
    clear: ["Clear selection", "선택 비우기"],
    raise: ["Raise", "올리기"],
    lower: ["Lower", "내리기"],
    smooth: ["Fit to terrain slope", "지형 경사에 붙이기"],
    slope: ["Constant slope", "일정 경사"],
    tilt: ["Tilt whole junction (test)", "통째로 기울이기 (시험)"],
    untilt: ["Remove tilt", "기울임 풀기"],
    tiltNote: [
        "Test: tilts the junction across road widths too. The tilt is not saved. Remove it before saving the game.",
        "시험: 도로 폭 방향까지 교차로를 기울입니다. 기울임은 저장되지 않으니, 게임을 저장하기 전에 풀어 주세요.",
    ],

    settings: ["Settings", "설정"],
    margin: ["Flat margin", "평평한 여유 폭"],
    falloff: ["Blend width", "이어주는 폭"],
    shape: ["Slope shape", "비탈 모양"],
    smoothShape: ["Smooth", "완만"],
    linearShape: ["Linear", "직선"],
    steepShape: ["Steep", "급경사"],
    angleShape: ["Angle", "각도"],
    slopeAngle: ["Slope angle", "비탈 각도"],
    maxWidth: ["Max width", "최대 폭"],
    angleNote: [
        "The width follows the height difference. A tall slope needs a larger max width.",
        "비탈 폭은 높이 차에 따라 정해집니다. 높은 비탈은 최대 폭을 키워야 합니다.",
    ],
    cutFill: ["Cut / fill", "깎기 / 채우기"],
    both: ["Both", "둘 다"],
    cutOnly: ["Cut only", "깎기만"],
    fillOnly: ["Fill only", "채우기만"],
    surfaceOffset: ["Below road surface", "도로면 아래로"],
    heightStep: ["Height step", "높이 단계"],
    smoothStrength: ["Slope fit strength", "경사 붙이기 강도"],
    tiltReach: ["Tilt reach", "기울임 범위"],
    tiltReachNote: [
        "Relative to each road's length: 100% fades out over half the road, 200% over the whole road up to the next node. Press Tilt again to apply.",
        "도로 길이에 비례합니다. 100%는 도로 절반, 200%는 다음 노드까지 도로 전체에 걸쳐 풀립니다. 바꾼 뒤 기울이기를 다시 누르세요.",
    ],
};

export type TextKey = keyof typeof T;
