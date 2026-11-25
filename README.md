# Road Terrain / Node Height (CS2 모드)

Cities: Skylines II용 모드 두 개와 공통 엔진.

- **Road Terrain Conform** (`src/RoadTerrainConform`): 도로 주변 지형을 도로 높이에 맞춰 경사지에서 지형이 비쳐 보이는 문제를 줄인다.
- **Node Height Control** (`src/NodeHeightControl`): 노드 높이를 올리고 내리고, 진입 구간을 다듬고, 노드 사이 경사를 일정하게 맞춘다.
- **TerrainCore** (`src/TerrainCore`): 공통 엔진. 소스를 공유해 각 모드 DLL에 포함한다(모드 간 런타임 의존 없음, ECS 타입 없음).
- `src/RoadTerrainSpike`: 개발용 시험 모드. 배포하지 않는다.

문서: `docs/research.md`(조사), `docs/design.md`(설계), `docs/test-checklist.md`(인게임 시험 목록), `docs/spike-test.md`.

## 빌드·설치
공식 모딩 툴체인과 `CSII_TOOLPATH` 환경 변수가 필요하다.
```
dotnet build src/RoadTerrainConform -c Release
dotnet build src/NodeHeightControl -c Release
```
빌드하면 `...\Colossal Order\Cities Skylines II\Mods\<모드 이름>`에 배포된다. 모드는 게임을 시작할 때만 읽히므로, 이미 켜져 있는 모드를 다시 배포하려면 게임을 끈 상태여야 한다.

## 세이브 안전성
- 지형 맞춤은 기반 높이맵에 남는다. 모드를 지워도 세이브는 정상이고 바뀐 지형이 유지된다.
- 노드 높이 편집은 게임이 저장하는 도로 데이터(노드 위치·곡선)만 바꾼다. 모드를 지워도 세이브가 유효하고 바뀐 높이가 유지된다.
- 되돌리기 기록은 메모리에만 있다(게임을 끄면 사라진다).

## 상태
각 단계는 인게임 시험을 거쳐 확정한다. 현재: 모드 A 1단계, 모드 B 1단계 구현(시험 대기).
