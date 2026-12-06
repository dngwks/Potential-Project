# G1 P1 읽기 전용 PoC

[검증 설계](../docs/12_G1_VALIDATION_DESIGN.md) · [기존 실측](../docs/G1_RESULT.md) · [FM 기술 레퍼런스](../docs/FM_TECHNICAL_REFERENCE.md)

## 로컬 빌드

PowerShell 7에서 `& ./poc/build.ps1 -Test`를 실행한다. 빌드는 FM 경로를 `-FmRoot`, 프로세스 `FM_ROOT`, 프로젝트 루트 `.env` 순으로 확인한다. 합성 검사는 게임 어셈블리를 실행하지 않는다. 컴파일된 IL에서 Unity 등록 경계와 P1 경로의 P0·P2 호출 차단을 검사한다. 출력 DLL은 `poc/out/`에 둔다.

## 별도 승인 이후 실행

FM 27.1.1/Steam 26797085와 기존 해시 검사를 통과해야 초기화한다. 승인된 DLL 하나를 임시 설치하고, 기존 환경에서 FM 메인 메뉴의 G1 P1 준비 로그를 확인한다. 게임 설치 밖의 로컬 실행 디렉터리를 `POTENTIAL_PROJECT_G1`로 넘기고 해당 디렉터리의 `g1-run.json`을 다음과 같이 구성한다.

```json
{"Track":"P1","GameDate":"2027-06-21"}
```

원본과 승인된 복제본의 해시를 확인한 후 복제본만 불러온다. 2027-06-21의 안정된 GameWorld에서 엑서터 1군 선수단 화면을 한 번 연다. 선수단에서 치그와다가 표시되는지 확인하고 프로필을 열지 않은 채 `Ctrl+Shift+F7`을 한 번 입력한다. 날짜 진행, 저장, F8, 설정 변경, 다른 화면으로 전환은 피한다. 이상 응답이나 실패 시 재시도 없이 중단한다. 결과 확보 후 저장 없이 FM과 Steam을 종료하고 승인된 DLL만 제거한 뒤 환경을 대조한다.

## P1 대조와 결과

선수는 치그와다, UID 2000386941, 생년월일 2007-10-15로 고정한다. `Wait` 모드, `screen_assisted`, `team.Players`만 사용한다. P1은 전역 명단 키의 실제 IList를 관찰하고, 명단 키 상대의 0부터 시작하는 숫자 세그먼트에서 같은 FM 객체를 반환하는지 확인한다. 상대 Bind 시그니처는 확인했으며 화면 명단의 노출, 숫자 행 키 해석 및 실제 선수 필드 형식은 미검증이다.

원래 행 키에서 `UniqueId`와 `DateOfBirth`를 비교한 후 동일 참조를 자체 루트 `person`에 게시하고 readback 및 두 신원 필드를 다시 확인한다. 두 FM 참조 단계가 확인된 경우에만 별도 자체 루트에서 `PersonReference(Int32)`를 대조한다. 결과 JSON은 `Original`, `Transferred`, `Constructed`를 별도로 보존한다. 최대 128행, 준비·읽기당 6 대기 프레임 및 250ms, 전체 15초를 적용한다. 동기 호출이나 복원 중 해당 시간은 강제 선점할 수 없다. 세계, 명단 객체, 행 객체와 같은 길이의 요소 교체를 확인한다. 예상 UID와 다른 명단 행은 스캔 집계만 남기며, 목표값과 생년월일이 불일치하거나 이전·생성 참조가 다른 신원을 반환하면 그 경로에서 중단한다.

`diagnostic-only/`의 `potentialproject.g1.diagnostic/4`는 `diagnostic_only/source_unverified`다. P2 호출은 차단되며 G1-A E2, G1-C 미통과 상태는 기존 기록을 따른다.
