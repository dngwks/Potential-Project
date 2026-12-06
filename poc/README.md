# G1-A/B 읽기 전용 PoC

[설계와 통과 기준](../docs/12_G1_VALIDATION_DESIGN.md) · [이전 G1 실측 기록](../docs/G1_RESULT.md)

## 빌드와 오프라인 검증

프로젝트 루트에서 `.env.example`을 `.env`로 복사하고 `FM_ROOT`에 설치 폴더의 전체 경로를 지정한 뒤 PowerShell 7로 실행한다.

```powershell
& ./poc/build.ps1 -Test
```

PowerShell의 Roslyn과 설치된 FM의 .NET 6 및 인터롭을 읽어 `poc/out/PotentialProject.G1.dll`을 컴파일한다. 합성 테스트에서 게임 DLL을 로드하지 않는다. 설치 폴더는 `-FmRoot`, 프로세스의 `FM_ROOT`, 프로젝트 루트의 `.env` 순으로 읽는다. 게임이나 타 모드 바이너리를 산출물에 포함하지 않는다. [BuildGuard.cs](BuildGuard.cs)는 FM 27.1.1/Steam 26797085의 기존 모듈·인터롭 해시 7개 및 인터롭 지문을 확인한다. 실제 로드 모듈의 대응 확인은 런타임 후속 검증 항목이다.

`-Test`는 컴파일 후 IL2CPP 등록 경계도 정적으로 검사한다. Unity 컴포넌트는 `Update`와 `OnDestroy`를 노출하고 CLR 전용 `Attach`는 `HideFromIl2Cpp`로 등록에서 제외한다. G1 실행 로직은 일반 CLR 클래스에 둔다. 실제 등록 로그와 생명주기 호출은 런타임에서 별도로 검증해야 한다.

## 구성과 승인 후 실행 절차

DLL 설치와 게임 실행에는 별도 승인이 필요하다. 승인된 복제본과 기존 모드 구성으로 시작한다. 원본·복제본 해시와 구성 기준선을 기록하고, 게임 설치 밖의 로컬 실행 폴더를 프로세스 환경 변수 `POTENTIAL_PROJECT_G1`로 넘긴다. 해당 폴더에 `g1-run.json`을 준비한다.

A의 최소 설정은 `{"Track":"A","GameDate":"2027-06-21"}`이다. `Record` 변화, 로딩 화면, Unity 활성 장면과 월드 준비를 후보로 관찰한다. FM 성공 이벤트에 대한 새 런타임 구독이나 E3 발행 경로를 추가하지 않았다. 기존 E2 판정은 유지한다.

B 설정은 `Track=B`, `GameDate`, `Mode=Wait` 또는 `Immediate`, `RosterPath`, `ReferenceContext`, `Target`을 요구한다. 아래 JSON은 **입력 형태 예시**이며, 날짜 외 값은 실행 전에 승인된 복제본에서 확인해 입력한다. `ClubId: null`, `BirthDate: null` 상태에서는 실행 구성이 거부된다.

```json
{
  "Track": "B",
  "GameDate": "2027-06-21",
  "Mode": "Wait",
  "RosterPath": "team.Players",
  "ReferenceContext": "screen_assisted",
  "Target": { "Uid": 2000386941, "ClubId": null, "BirthDate": null },
  "Selection": null
}
```

- 우선 대상은 치그와다 `2000386941`와 포터 `2000407543`이다. 한 세션에 한 명을 지정하고 승인된 구단 ID 또는 생년월일을 독립 대조값으로 입력한다. 다른 대조군은 사용자 승인 후 `AlternateControlApproved: true`와 실제 확인된 UID·신원으로만 설정한다. 승인되지 않은 UID는 자동 대체하지 않는다.
- 허용된 세계 경로 후보는 `game.GameCurrentManager.Team.Players`다. 화면 보조 후보는 `team.Players`, `team.SquadPlayers`, `match.MatchHumanTeam.SquadPlayers`, `match.HomeTeam.Players`, `match.AwayTeam.Players`다. 어느 것도 현재 PoC에서 실측으로 입증되지 않았다. `match.*` 후보를 확인하려고 경기를 시작하거나 월드 가드를 바꾸지 않는다. 읽기 경로를 선택하는 설정은 게임 UI를 열거나 변경하지 않는다. `world_available`, `screen_assisted`, `profile_assisted`는 구분된 운영자 표지로 저장하며, 두 보조 문맥은 진단 전용이다.
- 실제 실행이 승인되면 기존 환경의 FM 메인 메뉴에서 시작 로그를 확인한다. 승인된 복제본에서 날짜와 정상 응답을 확인한 뒤, 화면 보조 대조가 필요한 경우에만 승인된 팀 선수단 화면을 한 번 열고 그 문맥을 유지한다. `Ctrl+Shift+F7`을 한 번 누른다. 기존 Dynamic PA 정산 단축키 F8은 사용하지 않는다. 날짜 진행·저장·설정 변경은 별도 승인 사항이다.

## 실험 진행과 중단

1. **실험 0**은 확인된 세계·예상 날짜에서만 시작한다. 자체 상수 Set 키의 readback과 상대 Bind/Get 값이 일치하고, 존재하지 않는 경로가 구분되어야 1로 간다.
2. **실험 1**은 승인된 후보 명단 하나에서 선수 한 명을 식별한다. 명단 준비에는 기존 6프레임/250ms와 128행 상한을 적용하고, 신원 탐색은 최대 15초다. 반환 UID와 독립 신원이 모두 맞아야 2를 시작한다.
3. **실험 2**는 별도 루트에 동일인의 숫자 UID 생성 참조를 바인딩한다. FM 제공 참조와 같은 모드·한도로 비교한다. 미준비·타임아웃 또는 직접 경로의 readback 불일치가 발생해도 FM 참조와 그 월드가 유효하면 3이 가능하다. 다른 UID, 무효 키, 신원 불일치, 정리 실패 또는 문맥 전환에서는 중단한다.
4. **실험 3**을 하려면 `Selection`에 독립 확인한 `CompetitionId`, `SeasonYear`, `StageId`, `ClubId`, `Appearances`, `Goals`, `Assists`를 넣는다. 생략하면 2까지의 신원 진단으로 완료한다. 현재 시즌에서 후보 대회 행이 하나이고 시즌·구단·스테이지가 일치할 때 기본 출전·득점·도움을 대조한다. 이후 실제 분 후보, 분 값이 반환되면 xA·xGP 후보 순으로 읽는다. 범위 불명이나 기준값 불일치에서 후속 필드를 중단한다. 후보 분 및 고급 지표는 원천과 단위를 검증하기 전 후보 상태를 유지한다. 과거 커리어 리더는 유지했지만 이 초기 실험은 이력을 읽지 않는다.

모든 단계에서 공통 빌드·해시, 월드 연속성과 종료 직전 검증을 유지한다. 키와 Set 결과, readback, 관리 null과 TypedValue.IsNull, 타입, 콜백 순서·관측 프레임·시간, Unbind와 Remove의 성공 또는 실패를 기록한다. 콜백 프레임은 메인 스레드의 최근 프레임 표지이며 콜백에서 엔진 값을 조회하지 않는다. 콜백 및 반환 값의 실제 계약은 FM 실측 대상이다. 예외·예상하지 못한 오류 또는 게임 불안정이 발생하면 반복하지 않는다. 종료 후 임시 DLL의 경로·해시를 확인해 제거하고 원본·복제본 및 모드 구성을 대조한다.

## 출력과 성능

`diagnostic-only/`의 `potentialproject.g1.diagnostic/3`은 `diagnostic_only/source_unverified`로 기록한다. 새로운 출력은 구형 JSONL용 `compare.ps1`의 입력으로 사용하지 않는다. 선수 경과, 논리 조회 수, 대기 프레임, 최대 단계·필드 읽기 시간, 월드 관찰과 프레임 시간을 분리한다. 동일 모드로 FM과 UID 참조를 대조하며, 즉시와 대기의 차이는 별도의 승인된 실행에서 동일 문맥으로 비교한다. 작은 표본과 실패한 요청 시간은 성공 조회 성능과 구분한다. 이 결과는 G1-C나 평가·정산 입력으로 승격되지 않는다.
