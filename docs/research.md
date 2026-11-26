# 0단계 조사 보고서 — 도로·노드 지형 맞춤 / 노드 높이 조절

- 조사일: 2026-11-25
- 대상 게임: Cities: Skylines II **1.6.4f1** (`Game.dll` 2026-11-11 빌드), Unity 2022.3.62f2, Entities 1.3.10
- 방법: `ilspycmd 9.1.0.7988`로 `Game.dll`을 `decomp/Game/`에 디컴파일(저장소에서 제외됨, 커밋 금지)해서 읽음.
- 표기: 코드를 직접 읽어 확인한 것은 사실로 적고, 확인하지 못한 것은 `TODO(검증 필요)`로 표시한다. 인용은 `파일:줄`(디컴파일 기준)이다.

---

## 0. 한 줄 요약

1. **도로는 기본 높이맵을 건드리지 않는다.** 도로 주변 지형 변형은 렌더링 단계에서 "캐스케이드" 텍스처에 덧그려진다. 그래서 `TerrainHeightData`(CPU 높이)는 도로 반영 후의 값이다. 이 점을 모르면 Undo와 높이 계산이 틀어진다.
2. 모드 A는 **(a) 기본 높이맵에 굽기**와 **(b) 덧그리기 데이터 조정**, 두 갈래가 가능하다. 장단이 크게 달라서 선택이 필요하다(8장).
3. 모드 B 1단계(노드 높이·경사 편집)는 바닐라 저장 데이터(`Node`, `Curve`)를 바꾸는 방식으로 가능하다. **2·3단계(노드 기울이기)는 형상 계산 시스템(`GeometrySystem`) 안쪽에서 일어나는 일이라 끼워 넣을 자리가 없어 보이며, 별도 시험(스파이크)이 필요하다.**
4. 환경은 이미 준비되어 있다(Visual Studio 없이 .NET SDK 9 + 공식 툴체인으로 빌드 중인 BlockBuilder가 있음).

---

## 1. 환경 확인

| 항목 | 상태 | 비고 |
|---|---|---|
| CS2 설치 | OK | `C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II`, 버전 1.6.4f1 (1097.158a) |
| .NET SDK | OK | 9.0.321 (런타임 8/9/10 설치됨) |
| 공식 모딩 툴체인 | OK | 환경변수 `CSII_*` 설정됨. `Mod.props`/`Mod.targets`가 `…\.cache\Modding`에 있음 |
| Visual Studio | **없음 (불필요)** | `vswhere`에 안 잡히지만, 같은 툴체인으로 `D:\claude_mod2\BlockBuilder`가 이미 빌드·배포됨 |
| 모드 템플릿 | 기존 프로젝트로 대체 | `BlockBuilder.csproj`가 `Mod.props` import 구조의 실제 예 |
| 디컴파일러 | 이번에 설치 | `dotnet tool install -g ilspycmd --version 9.1.0.7988` (최신판은 SDK 10을 요구해 설치 실패) |

작업 폴더는 `D:\claude_mod2\RoadTerrain\`로 정했다(같은 부모 아래 BlockBuilder, NodeSmoother가 이미 있어서 `D:\claude_mod2` 자체를 저장소로 쓰지 않았다).

---

## 2. 지형 높이맵

### 2.1 높이맵이 두 벌이다 (가장 중요)

`Game.Simulation.TerrainSystem` (`Game.Simulation/TerrainSystem.cs`)

| 이름 | 종류 | 내용 | 저장 |
|---|---|---|---|
| `m_Heightmap` (공개 프로퍼티 `heightmap`, `Texture`) | GPU RenderTexture (R16_UNorm) | **순수 지형.** 지형 브러시가 여기에 쓴다 | **세이브에 저장됨** (`SerializeHeightmap`, 3057줄, `Serialize` 3079줄) |
| `m_HeightmapCascade` | GPU 텍스처 배열 | 순수 지형 + **도로·건물 부지·지역의 보정을 덧그린 결과** | 저장 안 됨(매번 다시 그림) |
| `m_CPUHeights` | `NativeArray<ushort>` | **캐스케이드의 `baseLod`를 GPU에서 비동기 읽기**한 것 (3624줄, 3672줄) | 저장 안 됨 |

- `GetHeightData()`(2615줄)가 돌려주는 `TerrainHeightData`는 `m_CPUHeights`를 감싼 것이므로 **도로 보정이 이미 들어 있다.**
- 해상도: `kDefaultHeightmapWidth = 4096`(2292줄). 맵 크기 14336 m → **텍셀 하나가 약 3.5 m**. 높이 범위 `heightScale` 기본 4096 m / 65536단계 → **높이 단위 약 0.0625 m**.
  - 도로 폭이 8~20 m이므로 도로 폭 안에 텍셀이 2~6개뿐이다. 높이맵에 굽는 방식은 "도로 가장자리에 정확히 맞춘다"가 불가능하고, 완만한 비탈을 만드는 용도에 맞다.
- 월드맵(배경 지형) `worldHeightmap`은 별개이고, 브러시는 `m_WorldMapEditable`에도 쓴다. 이 모드가 월드맵까지 써야 하는지는 `TODO(검증 필요)`.

> **규칙 (설계에 반영):** 지형 높이를 읽어서 Undo 스냅샷이나 목표 높이 계산에 쓸 때는 `GetHeightData()`가 아니라 **`heightmap` 텍스처(기본 높이맵)에서 직접 읽어야 한다.** `GetHeightData()` 값을 높이맵에 쓰면 도로 보정이 기본 지형에 영구히 구워진다.

### 2.2 높이맵을 쓰는 공식 경로

`TerrainSystem.ApplyBrush(TerraformingType type, Bounds2 area, Brush brush, Texture texture)` (3968줄, 공개)

- 내부에서 `ApplyToTerrain`(3741줄)이 **컴퓨트 셰이더 `m_AdjustTerrainCS`** 의 커널을 실행한다. 커널: Shift / Level / Slope / Soften(블러 두 번 후 평균).
- `TerraformingType`: `Shift, Level, Soften, Slope` (`Game.Prefabs/TerraformingType.cs`).
- 브러시 데이터 `Game.Tools.Brush`: `m_Tool, m_Position, m_Target, m_Start, m_Angle, m_Size, m_Strength, m_Opacity`.
  - `Level`: `m_Target.y` 하나를 목표 높이로 사용.
  - `Slope`: `m_Start`→`m_Target` 두 점의 높이로 **직선 비탈**을 만든다(도로를 따라 비탈 만들기에 쓸 수 있음).
  - `texture`는 브러시 모양 마스크다.
- `ApplyBrush` 앞뒤 처리: `m_WaterSystem.TerrainWillChangeFromBrush(area)` → 셰이더 실행 → `UpdateMinMax(brush, area)` → `TriggerAsyncChange()` (CPU 높이 다시 읽기 요청).
- 강도는 프레임 시간(`Time.unscaledDeltaTime`, 0.05~1로 clamp)에 비례한다. **한 번 호출로 목표 높이에 정확히 도달시키는 용도로 설계된 게 아니라, 마우스를 누르고 있는 동안 점진적으로 변하는 용도다.** 정밀하게 맞추려면 여러 번 호출하거나 `m_Strength`를 조절해야 한다. `TODO(검증 필요)`: 한 번에 목표 높이에 닿게 하는 강도 값.
- 그 밖의 공개 메서드: `PreviewBrush`(빈 함수), `OnAreaChanged(in Bounds2)`, `UpdateMinMax`, `TriggerAsyncChange`, `ReplaceHeightmap(Texture2D)`(맵 전체 교체, 물 시스템 초기화까지 함 → 부분 수정에는 부적합).

### 2.3 직접 쓰기 경로 (브러시를 거치지 않을 때)

`heightmap`은 공개이므로 영역을 직접 쓸 수는 있다. 단 브러시가 해 주던 일을 직접 해야 한다.

1. 쓰기 전: `WaterSystem.TerrainWillChangeFromBrush(area)` 상당 호출 (공개 여부 `TODO(검증 필요)`).
2. 텍스처에 쓰기: 같은 포맷(R16_UNorm)의 임시 텍스처에 CPU 계산 결과를 올린 뒤 `CopyTexture`로 영역 복사. 컴퓨트 셰이더는 에셋 번들로 따로 실어야 해서 피한다.
3. 쓴 뒤: `OnAreaChanged(area)`, `UpdateMinMax(…, area)`, `TriggerAsyncChange()`.
   - `m_LastWrite`가 private이라 직접 쓰면 0으로 남고, 그러면 `OnHeightsChanged`(3663줄)가 **맵 전체**(4096²)를 다시 읽는다. 동작은 하지만 비싸다.
4. Undo: 쓰기 전에 같은 영역을 `heightmap`(기본 높이맵)에서 `CopyTexture` 또는 `AsyncGPUReadback`으로 저장해 두었다가 같은 방법으로 되돌린다.

두 경로(브러시 호출 / 직접 쓰기)를 정리하면:

| | 브러시 호출 (`ApplyBrush`) | 직접 쓰기 |
|---|---|---|
| 물·최소최대 갱신 | 자동 | 직접 호출해야 함 |
| 목표 높이 정밀도 | 낮음(점진적), 비탈은 직선뿐 | **높음**(CPU에서 원하는 곡선) |
| 비탈 모양(smoothstep 등) | 마스크 텍스처로 근사 | 자유 |
| 전체 맵 재읽기 | 영역 한정 | 비용이 클 수 있음 |
| 게임 업데이트에 의한 파손 위험 | 낮음 | 중간(내부 호출 순서 의존) |

### 2.4 높이 샘플링

- `TerrainUtils`(`Game.Simulation/TerrainUtils.cs`): `ToHeightmapSpace / ToWorldSpace`, `GetBounds`, `GetHeightRange` 등. 샘플링은 `TerrainHeightData` 위에서 동작한다 → **도로 보정 포함 높이** (2.1의 규칙 참고).
- 기본 높이맵 값을 CPU에서 쓰려면 `heightmap`을 `AsyncGPUReadback`으로 직접 읽는 코드가 필요하다(비동기, 1~수 프레임 지연).

---

## 3. 도로가 지형을 바꾸는 방식

### 3.1 데이터 흐름

```
프리팹 NetTerrainPiece (m_WidthOffset, m_ClipHeightOffset, m_MinHeightOffset, m_MaxHeightOffset)
   └─ NetInitializeSystem(1457줄)이 NetTerrainData 컴포넌트로 변환
        └─ NetCompositionSystem(319줄)이 한 합성(composition)에 속한 조각들을 합쳐 TerrainComposition 으로 집계
             └─ TerrainSystem.CullRoadsJob.AddEdge/AddNode/AddSegment(1020~1578줄)가 LaneSection 목록을 만든다
                  └─ DrawHeightAdjustments(4780줄)가 캐스케이드에 덧그린다 (레인 메시 인스턴스, GPU)
```

- `NetTerrainData`와 `TerrainComposition`은 필드가 동일하다: `float2 m_WidthOffset, float2 m_ClipHeightOffset, float3 m_MinHeightOffset, float3 m_MaxHeightOffset`.
- **합성(composition)은 도로 종류 + 상태 조합마다 하나씩이고 같은 조합이 공유된다.** 따라서 이 데이터로는 "도로 종류별" 조정은 되어도 "이 구간만" 조정은 안 된다.

### 3.2 `AddSegment`가 하는 일 (1396줄)

- 도로 형상(`Segment`의 좌·우 베지어 곡선, `EdgeGeometry`/`EdgeNodeGeometry`에서 옴)을 그대로 `LaneSection`에 담는다.
- 지면 높이 기준값: `NetCompositionData.m_EdgeHeights`, `m_SurfaceHeight`. 여기에 `TerrainComposition.m_Min/MaxHeightOffset`을 더해 `m_MinOffset`/`m_MaxOffset`(지형이 도로면보다 **얼마나 아래/위까지** 허용되는지)를 만든다. 클립 높이는 `m_ClipOffset`.
- **영향 폭 `m_WidthOffset = NetUtils.GetTerrainSmoothingWidth(net)` (`Game.Net/NetUtils.cs:941`): 일반 도로 8 m, 수로 20 m, 활주로 100 m로 하드코딩.** 프리팹 값이 아니다. Burst로 컴파일되는 작업 안에서 호출되므로 런타임에 값을 바꾸기 어렵다(Harmony 패치도 Burst 때문에 부적합). 즉 **"보정 폭을 넓히기"는 덧그리기 쪽으로는 불가능하다.**
- 도로 종류별 분기:
  - 지면 도로: `GeometryFlags.FlattenTerrain`(=`ShiftTerrain`) / `ClipTerrain` 플래그로 처리 여부 결정(`NetInitializeSystem`에서 도로 종류별로 설정, 1951·2031·2102줄 등).
  - 고가(`Elevated`)/터널(`Tunnel`)/`Raised`/`Lowered`/`LowTransition`/`HighTransition` 구간: 별도 분기로 최소·최대 허용 높이와 클립을 다르게 준다. **지면↔고가·터널 전환 구간을 게임이 이미 구분해 처리한다**(`AddNode` 1176줄 이하).
- 노드(`AddNode`): `EdgeNodeGeometry`의 `m_Left/m_Right/m_Middle`을 조각으로 나눠 그린다. `m_MiddleRadius > 0`(둥근 교차로 중심부)이면 다르게 처리. 고아 노드(`Orphan`)는 원 모양 4조각(`AddOrphans`).

### 3.3 이 구조가 사용자 증상과 어떻게 이어지는지 (추정)

"경사지 도로 가장자리와 지형 사이 높이 차 때문에 지형이 비쳐 보이거나 끊겨 보이는" 증상은, 위 구조에서 **도로 가장자리에서 8 m 안에 지형이 `m_MinOffset~m_MaxOffset` 허용 범위로 끌려오는데, 경사가 가파르면 8 m 안에서 다 못 맞추고 경계에 단차가 남는 것**으로 설명될 수 있다. 다만 실제 맞춤은 레인 머티리얼 셰이더에서 일어나고 셰이더는 에셋 번들 안에 있어 이번에 디컴파일로 확인하지 못했다. → **`TODO(검증 필요)`: 인게임에서 경사·허용 오프셋을 바꿔 가며 확인하는 소규모 시험이 필요하다.**

---

## 4. 도로 네트워크 구조

| 컴포넌트 (`Game.Net`) | 필드 | 설명 |
|---|---|---|
| `Node` | `m_Position`(float3), `m_Rotation` | 노드 엔티티. **저장됨** |
| `Curve` | `m_Bezier`(Bezier4x3), `m_Length` | 엣지(세그먼트)의 중심선. **저장됨**(`m_Length`는 불러올 때 계산) |
| `Edge` | `m_Start`, `m_End`(Entity) | 엣지가 잇는 두 노드 |
| `ConnectedEdge`(버퍼) | | 노드에 붙은 엣지 목록 |
| `Elevation` | `float2 m_Elevation` | 엣지 양 끝의 지면 위/아래 높이. **저장됨** |
| `Composition` | `m_Edge, m_StartNode, m_EndNode`(Entity) | 이 엣지가 쓰는 합성 엔티티(프리팹 쪽) |
| `EdgeGeometry` | `m_Start, m_End`(Segment), `m_Bounds` | **계산 결과.** 저장 안 됨(`IEmptySerializable`) |
| `StartNodeGeometry`/`EndNodeGeometry` | `EdgeNodeGeometry m_Geometry` | **계산 결과.** 엣지 끝의 노드 쪽 형상 |
| `NodeGeometry` | `m_Bounds, m_Position, m_Flatness, m_Offset` | **계산 결과.** 노드 높이 보정값 |
| `Segment` | `m_Left, m_Right`(Bezier4x3), `m_Length`(float2) | 도로 한 조각의 좌·우 가장자리 곡선 |
| `EdgeNodeGeometry` | `m_Left, m_Right`(Segment), `m_Middle`, `m_MiddleRadius`, `m_SyncVertexTargets*` | 노드 쪽 모서리·중앙 형상 |

`NetCompositionData`(프리팹): `m_Width, m_EdgeHeights, m_SurfaceHeight, m_HeightRange, m_NodeOffset, m_Flags(General/Left/Right)` 등. 노드 사이의 폭·보도 구성 차이는 합성이 서로 다른 것으로 나타난다.

### 4.1 형상 계산 시스템 (`Game.Net.GeometrySystem`)

- 갱신 단계 `SystemUpdatePhase.Modification4`, `NetCompositionSystem` 직후(`SystemOrder.cs:148,150`).
- 두 단계 Burst 작업: **① 노드 형상** → **② 엣지 형상**(`CalculateEdgeGeometryJob`, 186줄).
- **① 노드 높이** (`GeometrySystem.cs` 100~175줄): 붙은 엣지들의 시작 접선 y값을 평균해 `NodeGeometry.m_Position`을 만든다. 로터리/건널목/고정 노드 크기는 `m_Flatness = 1`(수평), 그 외는 0. `m_Offset`은 노드와 평균 사이의 차이.
- **② 엣지 끝 높이**: `LimitHeightDelta(…, nodeGeometry.m_Flatness)`(385·390·400·407줄)가 `Flatness`와 접선 기울기로 엣지 끝의 좌우 높이 차를 제한한다.
- 즉 **노드 형상은 매 갱신마다 `Curve`/`Node`/합성에서 처음부터 다시 계산되고, 계산 중간에 끼어들 틈이 코드상 없다.** (같은 시스템 안에서 ①→②가 이어서 실행됨)

**정정 (2026-11-26, 코드 다시 확인):**
- 지면 도로(`SmoothElevation` 없음)는 `m_Position` = 노드 높이이고, 가까운 제어점의 거리 역수 가중 평균과의 차의 절반이 `m_Offset`이 된다(T자에서 기울기를 일부 상쇄할 수 있음). `SmoothElevation` 도로는 `m_Position`이 노드 높이와 평균의 중간이다.
- `LimitHeightDelta`의 보정량은 `Flatness`를 곱해 적용한다. 즉 **`Flatness` = 0인 일반 교차로는 평평하게 강제되지 않는다.** 노드 높이와 제어점 y(입력)를 바꾸면 교차로가 길이 방향으로 기울 수 있다.
- 도로 가장자리는 중심선을 xz로만 밀어 만든다(`NetUtils.OffsetCurveLeftSmooth`). 폭 방향 기울기는 입력만으로는 만들 수 없다.
- 이웃한 도로 끝 모서리의 높이 차는 `FlattenNodeGeometryJob`이 최대 경사로 제한한다.

### 4.2 노드 높이를 결정하는 입력

`Node.m_Position.y`, 각 엣지 `Curve.m_Bezier`의 제어점 `y`, `Elevation`, 합성 플래그. 모두 **바닐라 세이브 형식에 들어 있는 값**이다.

---

## 5. 변경 감지와 갱신 순서

- 태그 컴포넌트 `Game.Common.Created`, `Updated`, `BatchesUpdated`, `Deleted`(모두 크기 0). **한 프레임 동안만 붙어 있다가 정리된다** → 감지 시스템은 매 프레임 돌아야 한다.
- 임시 미리보기는 `Game.Tools.Temp` 엔티티. 도구가 확정하면 `ApplyNetSystem`(`ApplyTool` 단계, `SystemOrder.cs:716`)이 Temp를 원본에 반영한다. **자동 모드는 `Temp`가 없는 엣지/노드에 붙은 `Created`/`Updated`만 처리해야 한다.** (`TODO(검증 필요)`: 확정 직후 `Updated`가 원본 엔티티에 정확히 몇 프레임 붙는지)
- `GeometrySystem`은 `EdgeGeometry`/`NodeGeometry` + `Updated` 쿼리로 대상을 고른다(`GeometrySystem.cs:3380`).
- 단계 순서(`SystemOrder.cs`): `GroundHeightSystem`(Modification2) → `CompositionSelectSystem`(Mod3) → `NetCompositionSystem`, `GeometrySystem`, `LaneSystem`(Mod4) → `SecondaryLaneSystem`(Mod4B) → `Net.SearchSystem`, `Net.InitializeSystem`(Mod5) → ... → `ModificationEnd`.
- 모드가 시스템을 넣는 방법: `updateSystem.UpdateAt<T>(phase)` / `UpdateBefore<T>(phase)` / `UpdateAfter<T>(phase)` (BlockBuilder `Mod.cs`에서 이미 사용 중).
- `TerrainSystem`은 `m_RoadsChanged` 쿼리(2799줄)로 도로 변경을 감지해 캐스케이드를 다시 그린다(4188줄). **우리가 높이맵을 바꾸면 이미 있는 이 경로가 도로 덧그리기를 자동으로 다시 한다.** 단 높이맵 변경 후 `OnAreaChanged`로 영역을 알려야 한다.

---

## 6. 차선·소품이 형상을 따라가는 방식

- `LaneSystem`(Modification4)은 `EdgeGeometry`, `StartNodeGeometry`, `EndNodeGeometry`와 `Curve`를 **둘 다** 읽는다(`LaneSystem.cs` 2770·4887~4893·5219줄 등). 차선은 형상(좌·우 가장자리 곡선)을 기준으로 만들어진다.
- `SubObjectSystem`(Modification2B)이 도로에 붙는 소품을 만든다. `EdgeGeometry`를 읽는 곳이 있다(`Game.Objects/SubObjectSystem.cs:2505`). `TODO(검증 필요)`: 노드의 소품·데칼·가로등이 `NodeGeometry`/`EdgeNodeGeometry` 변화에 어떻게 반응하는지(`SubObjectSystem`은 `GeometrySystem`보다 앞 단계라 형상 변경 후 재배치가 일어나는지 확인 필요).
- 결론: **바닐라 입력(`Curve`, `Node`)을 바꾸고 `Updated`를 붙이면 형상·차선·소품이 게임의 정상 경로로 다시 계산된다.** 반면 `GeometrySystem` 출력(`EdgeGeometry` 등)을 사후에 덮어쓰면 차선·소품이 따라올 보장이 없다(`LaneSystem`이 같은 단계에서 같은 시스템 뒤에 바로 이어지므로 `UpdateAfter<GeometrySystem>`/`UpdateBefore<LaneSystem>`로 사이에 넣는 것은 가능해 보이나, 이후 단계의 재계산·`Updated` 전파와 충돌할 위험이 크다).

---

## 7. 도구(Tool)와 UI

게임 코드 쪽:
- `Game.Tools.ToolBaseSystem` 상속(`toolID`, `GetPrefab`, `TrySetPrefab`, `InitializeRaycast`, `OnUpdate`, `GetAvailableSnapMask`). 도구 시스템은 `ToolUpdate` 단계에 등록. `NetToolSystem`, `DefaultToolSystem`, `BulldozeToolSystem`이 참고 대상.
- 레이캐스트: `ToolRaycastSystem.typeMask`에 `Game.Common.TypeMask.Net`(=8)을 주면 도로를 집는다. 지형은 `TypeMask.Terrain`. `GetRaycastResult(out ControlPoint)`로 결과 획득.
- 하이라이트·미리보기: `OverlayRenderSystem`의 `DrawLine/DrawCircle`(`StyleFlags.Projected`) 등. 또는 엔티티에 `Highlighted` 태그를 주는 방식(`TODO(검증 필요)`).

**내 프로젝트(BlockBuilder)에서 이미 검증된 구조를 재사용할 수 있다** (타인 코드가 아님):
- `BuilderTool : ObjectToolBaseSystem` — 도구 등록·레이캐스트·오버레이 그리기
- `BuilderUISystem` + `UI/`(React/webpack) — 툴바 버튼과 패널
- `BuilderUndo` — 되돌리기 구조
- `Setting`/`BuilderLocale` — 옵션 화면·단축키·en-US/ko-KR 로컬라이징

---

## 8. 설계 가능성 판정

### 8.1 모드 A — Road Terrain Conform

| 방식 | 내용 | 가능성 | 장점 | 한계 |
|---|---|---|---|---|
| **A-a. 기본 높이맵에 굽기** | 도로 주변 일정 폭의 기본 지형을 도로 높이로 맞춘다 (2.2/2.3 경로) | 가능 | 모드를 지워도 결과가 세이브에 남음(원칙 5와 일치). 폭·비탈 모양 자유 | 텍셀 3.5 m라 도로 가장자리에 정확히 맞추지는 못함. 지형 자체를 영구 수정하므로 Undo가 필수. 한 번에 목표 높이에 닿는 쓰기는 직접 쓰기 경로가 필요 |
| **A-b. 덧그리기 데이터 조정** | `NetTerrainData`/`TerrainComposition`의 오프셋을 도로 종류별로 바꾼다 | 부분 가능 | 세이브에 아무것도 안 남음. 지형은 안 바뀜 | **도로 종류 단위로만** 조정(구간·노드 개별 불가). **영향 폭 8 m는 하드코딩이라 못 바꿈.** 합성 재계산 방법 `TODO(검증 필요)`. 증상의 원인이 정말 이쪽인지 먼저 시험 필요 |

요구 기능별 판정(A-a 기준):

| 요구 | 판정 |
|---|---|
| 도로 세그먼트 선택 도구, 미리보기, 확정 | 가능 (BlockBuilder 구조 재사용) |
| 꺾임·종류 전환 노드: 앞뒤 폭·영향 범위 점진 혼합 | 가능. `EdgeNodeGeometry`와 `Segment`의 실제 폭을 읽어 계산 |
| 교차로: 끝부분을 하나의 다각형으로 합쳐 보정 | 가능. `EdgeNodeGeometry.m_Left/m_Right/m_Middle` 사용 |
| 지면↔고가·터널 구분 | 가능. 합성 플래그(`Elevated`, `Tunnel`, `Raised`, `Lowered`, `Low/HighTransition`)로 구분 |
| 보호 영역(건물·물·다른 네트워크) | 건물 부지: 게임 쪽 `BuildingUtils.LotInfo`/`CullBuildingLotsJob` 참고(`TerrainSystem.cs:772`). 물: `WaterSystem.GetSurfaceData`(792줄). 다른 네트워크: `Game.Net.SearchSystem`. 모두 접근 방법은 있고 세부는 `TODO(검증 필요)` |
| Undo | 가능. 기본 높이맵 영역을 쓰기 전에 저장 (2.1 규칙) |
| 자동 모드 | 가능. 5장 방식 |
| 성능 | 계산은 CPU Burst/Job, GPU 반영은 영역 한정으로 가능. 직접 쓰기에서 전체 맵 재읽기 비용은 측정 필요 |

### 8.2 모드 B — Node Height & Slope Control

| 단계 | 내용 | 가능성 | 근거와 위험 |
|---|---|---|---|
| 1단계 | 진입 구간 다듬기(2026-11-26 "지형 경사에 붙이기"로 대체), 노드 높이 직접 조절, 노드 사이 일정 경사 | **가능** | `Node.m_Position.y`, `Curve.m_Bezier` 제어점 y, `Elevation`을 바꾸고 `Updated`를 붙이면 형상·차선·소품이 게임 경로로 재계산된다 (6장). 결과는 바닐라 저장 형식 |
| 2단계 | 연결 2개 노드를 주변 경사에 맞게 기울이기 | **불확실 — 스파이크 필요** | 노드 높이·평탄도는 `GeometrySystem` 내부에서 매번 계산되고(4.1) 끼어들 지점이 없다. 입력(곡선 제어점)을 조정해 간접적으로 기울이는 방법이 우선 후보이고, 효과가 충분한지는 시험해야 안다 |
| 3단계 | 교차로 기울이기 | **길이 방향은 가능해 보임(시험 대기), 폭 방향은 불확실** | 2026-11-26 정정(4.1): 처음에는 "불가능에 가까움"으로 판단했으나 지나쳤다. 입력(`Node` y, 가까운 제어점 y)을 지형 평면에 맞추면 일반 교차로는 따라 기울 수 있다(구현함). 폭 방향 기울기까지 필요하면 `GeometrySystem` 결과를 `LaneSystem` 앞에서 고치는 후처리가 필요하고, 이는 시험(스파이크) 대상이다 |

**세이브 안전성과의 긴장:** 모드 B 1단계가 바꾸는 값(`Node`, `Curve`, `Elevation`)은 바닐라 컴포넌트라 모드를 지워도 **그대로 남는다**(원칙 5의 "기본 형태로 돌아간다"와는 달리 "편집된 도로가 그대로 유지된다"). 세이브가 깨지지는 않지만 되돌려지지는 않는다. 모드 B 전용 데이터(커스텀 컴포넌트)는 1단계에는 필요 없다.

---

## 9. 확인하지 못한 것 (`TODO(검증 필요)` 모음)

1. 도로 덧그리기 셰이더가 `m_Min/MaxOffset`, `m_ClipOffset`, 영향 폭 8 m를 구체적으로 어떻게 쓰는지 (셰이더는 에셋 번들에 있음) → 인게임 시험으로 확인.
2. 사용자 증상의 실제 원인이 3.3의 추정이 맞는지.
3. `ApplyBrush` 한 번 호출로 목표 높이에 정확히 닿게 하는 `Brush.m_Strength` 값, 그리고 `m_WorldMapEditable`(월드맵)까지 써야 하는지.
4. 직접 쓰기 경로에서 `WaterSystem.TerrainWillChangeFromBrush` 등 물 시스템 호출의 공개 여부.
5. `NetTerrainData` 값을 런타임에 바꿨을 때 `TerrainComposition`이 다시 집계되는 방법(`NetCompositionSystem`을 다시 트리거하는 법).
6. 확정된 도로 엔티티에 `Updated`가 붙는 정확한 시점과 프레임 수, `Temp` 엔티티와의 구분.
7. 노드 소품·데칼이 노드 형상 변화에 따라 재배치되는지(`SubObjectSystem` 반응).
8. 도로 하이라이트 방식(엔티티 `Highlighted` 태그 vs `OverlayRenderSystem`만 사용).
9. 기본 높이맵 `heightmap`을 CPU로 읽는 비동기 읽기의 지연과 비용.
10. 모드 A·B 동시 설치 시 서로의 변경을 감지하는 방식(직접 의존 없이): 높이맵 `OnAreaChanged`/`Updated` 태그 관찰이 후보이며 `TODO(검증 필요)`.

---

## 10. 설계 조정 제안과 결정이 필요한 질문

→ 채팅 보고에 정리했다 (아래 요약).

1. **모드 A를 (a) 높이맵 굽기로 갈지, (b) 덧그리기 조정으로 갈지, (c) 먼저 소규모 시험 후 결정할지.**
2. **높이맵 쓰기 방식**을 브러시 호출(안전·거침)로 할지, 직접 쓰기(정밀·내부 의존)로 할지.
3. **모드 B 2·3단계**: 3단계는 보류(제안), 2단계는 스파이크 후 판단.
4. **모드 B 편집 결과가 모드 제거 후에도 남는 것**을 허용할지.
5. `NodeSmoother/SPEC.md`(2026-11-22 구상)와 모드 B가 겹친다. 모드 B로 흡수할지, 별도로 둘지.
6. 저장소 위치: `D:\claude_mod2\RoadTerrain\` 확정 여부, 이후 프로젝트 이름.
