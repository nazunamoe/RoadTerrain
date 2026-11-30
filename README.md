# Road Terrain (CS2 모드)

Cities: Skylines II용 모드. 게임 내 패널 하나에 두 가지 도구가 있다.

- **지형 맞춤**: 도로 주변 지형을 도로 높이에 맞춰 경사지에서 지형이 비쳐 보이는 문제를 줄인다. 비탈 모양은 완만·직선·급경사, 또는 정한 `각도`의 비탈면(시험 대기)을 고른다.
- **노드 높이**: 노드 높이를 올리고 내리고, 교차로를 지형 경사에 붙이고, 노드 사이 경사를 일정하게 맞춘다.

**통째로 기울이기(시험)**: 도로 폭 방향까지 교차로를 지형 경사로 기울인다. `기울임 범위`(0~100%)로 연결 도로에서 기울임이 풀리는 길이를 고른다. 아직 시험 단계라 기울임은 저장되지 않으며, 게임을 저장하기 전에 `기울임 풀기`를 누른다.

경사지에서는 교차로를 먼저 지형 경사에 붙이고, 그다음에 지형 맞춤을 적용한다(지형 맞춤은 원래 지형을 바꾸므로 순서가 바뀌면 붙일 경사가 사라진다).

## 쓰는 법
게임 화면 왼쪽 위의 지형 높이 아이콘 버튼을 누르면 패널이 열린다. 탭에서 도구를 고르고, 도로나 노드를 클릭해 고른 뒤 패널의 버튼을 누른다.
단축키(옵션 > 모드 > Road Terrain에서 변경): 지형 맞춤 Ctrl+Shift+T, 적용 Enter, 되돌리기 Shift+Z / 노드 높이 Ctrl+Shift+N, 올리기·내리기 Ctrl+PageUp·Ctrl+PageDown, 지형 경사에 붙이기 Ctrl+Home, 일정 경사 Ctrl+End, 되돌리기 Shift+X.

## 구조
- `src/RoadTerrain`: 모드 본체. 도구 두 개(`ConformTool`, `NodeTool`), 패널 연결(`PanelUISystem`), 설정.
- `src/TerrainCore`: 지형 계산과 높이맵 읽기/쓰기(ECS 타입 없음). 모드 DLL에 소스로 포함한다.
- `UI`: React 패널.
- `src/RoadTerrainSpike`: 개발용 시험 모드. 배포하지 않는다.

문서: `docs/research.md`(조사), `docs/design.md`(설계), `docs/test-checklist.md`(인게임 시험 목록), `docs/spike-test.md`.

## 빌드·설치
공식 모딩 툴체인(`CSII_TOOLPATH` 환경 변수)과 Node.js가 필요하다.
```
cd UI && npm ci && cd ..
dotnet build src/RoadTerrain -c Release
```
빌드하면 DLL과 패널(`RoadTerrain.mjs`, `RoadTerrain.css`)이 `...\Colossal Order\Cities Skylines II\Mods\RoadTerrain`에 배포된다. `UI/node_modules`가 없으면 패널이 빠지고 빌드 경고가 난다. 모드는 게임을 시작할 때만 읽히므로, 다시 배포할 때는 게임을 끈 상태여야 한다.

예전의 `RoadTerrainConform`·`NodeHeightControl` 폴더가 `Mods`에 남아 있으면 함께 읽혀 단축키가 겹치므로 지운다.

## 세이브 안전성
- 지형 맞춤은 기반 높이맵에 남는다. 모드를 지워도 세이브는 정상이고 바뀐 지형이 유지된다.
- 노드 높이 편집은 게임이 저장하는 도로 데이터(노드 위치·곡선)만 바꾼다. 모드를 지워도 세이브가 유효하고 바뀐 높이가 유지된다.
- 되돌리기 기록은 메모리에만 있다(게임을 끄면 사라진다).

## 상태
각 단계는 인게임 시험을 거쳐 확정한다. 현재: 지형 맞춤 1단계(A-1), 노드 높이 1단계(B-1), 게임 내 패널 구현(시험 대기).
