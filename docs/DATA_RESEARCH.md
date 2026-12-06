# Potential Project — FM27 데이터 사전 기술 조사

조사 기준일 2026-12-06 · 주 검증 세이브 엑서터 · 주요 화면의 게임 날짜 2027-06-21

## 1. 인수인계 요약

포텐 프로젝트는 Football Manager 2027에서 전 세계 평가 대상 유망주에게 동일한 평가 체계를 적용하는 독립 모드 구상이다. 선수별·대회별 시즌 누계를 FM에서 직접 확보하는 경로가 최우선이다. 플레이 구단의 경기 녹화는 표본 검증에 사용한다. 기존 Dynamic PA 규칙은 포텐 프로젝트의 평가 기준으로 채택하지 않았다.

| 우선순위 | 데이터 경로 | 현재 판단 |
|---|---|---|
| 1 | FM 선수 개인 `SeasonStats` | 서로 다른 활성 리그의 개인 화면에서 대회별 세부 지표를 확인했다. 기존 플러그인은 대회 행 일부를 읽는다. 임의 UID 조회, 실제 분, 고급 필드 전체, 일괄 수집은 미검증이다. |
| 2 | FM `CareerStats` | 시즌 갱신 뒤에도 일부 리그의 최근 과거 시즌 기록이 확인된다. 기존 플러그인이 커리어 행을 읽는 코드가 있다. 보존 범위와 원시 분모는 미검증이다. |
| 3 | FM 대회 `CompetitionStats` | 화면 수치의 비교 기준이다. 득점·도움의 반환 목록은 각각 100행이어서 리그 전체 분포의 기반으로 쓰기 어렵다. |
| 4 | Dynamic PA 클럽 시즌 스냅샷 | 일부 비활성 리그 소속 선수와 연결되는 출전시간·평점 기록이 있다. 범위가 맞는 클럽 단위 Lite 또는 시즌 전환 전 증거로 활용할 후보이다. |
| 검증 전용 | 일레븐폼 `.elvfm` | 선택한 경기의 값과 포지션을 대조한다. 일레븐폼 리그 스캐너 JSON은 필드 불일치가 확인되어 평가 입력에서 제외한다. |

**작업 경계.** 지금까지 ZIP·DLL 메타데이터와 IL·기존 설정/로그/데이터·제공 화면을 읽기 전용으로 분석했다. 이 연구에서 FM 실행, 설정 변경, 세이브 변경, PA 변경, 프로토타입 구현·설치는 진행하지 않았다. 다음 실제 설치 및 실행은 사용자 승인 이후에 진행한다. 기존 모드 소스의 재사용·재배포 권한은 확인되지 않았다.

**증거 구분.** 아래의 ‘정적 확인’은 코드 또는 메타데이터 관찰, ‘기록 확인’은 기존 출력이나 로그 관찰, ‘화면 확인’은 사용자 제공 캡처 관찰을 의미한다. 경로가 정적으로 확인돼도 현재 빌드에서 직접 실행해 검증한 것은 아니다.

## 2. 설치 환경과 빌드

- 로컬 Steam 라이브러리의 `steamapps\common\Football Manager 27` (이하 `<FM>`).
- Steam 앱 ID `4530370`. `<Steam 라이브러리>\steamapps\appmanifest_4530370.acf`에서 설치 빌드 ID `26797085` 확인.
- `<FM>\fm_Data\Plugins\x86_64\game_plugin.dll` 파일 버전 `27.1.1`, 406,938,072바이트. `<FM>\GameAssembly.dll`과 `<FM>\fm_Data\il2cpp_data\Metadata\global-metadata.dat`도 존재.
- 첨부 실행 로그 환경은 Windows x64, Unity `6000.3.18f1`, BepInEx `6.0.0-be.793`, .NET 런타임 `6.0.7`. Dynamic PA `1.2.10`. 과거 로그에서 모드가 선택한 레이아웃 이름은 `FM27 Steam 11-24`. 현재 Steam 빌드 ID, 파일 버전, 모드 내부 레이아웃 이름은 각기 다른 식별자이므로 실행 전 대응 관계를 검사한다.
- 생성된 인터롭은 `<FM>\BepInEx\interop\`에 있다. `assembly-hash.txt`와 대상 DLL의 해시를 조사 결과에 기록한다. 핵심 참조 후보는 `FM.UI.dll`, `FM.GamePlugin.dll`, `SI.Core.dll`, `SI.Bindable.dll`, `SI.Interop.dll`. 경기·포지션을 조사할 때는 `FM.Match.dll`, `SI.Match.dll`, `SI.MatchTypes.dll`을 추가한다. `FMGame.dll`, `FM.GameSimulation.dll`, `SI.Data.dll`도 설치에서 확인했다.

## 3. Dynamic PA 1.2.10

### 3.1 파일과 런타임 구조

초기 `엑서터_다이나믹pa.zip`은 엑서터 커리어 데이터 112개만 담고 있었다. 이후 `DynamicPA.zip`은 파일 131개로, Dynamic PA DLL 1개, Pretendard 두 폰트와 라이선스, 공용 `LogOutput.log`, 사용자 프리셋 문서 2개, 엑서터 커리어 112개, 등록만 있는 커리어 3개의 자료 12개를 담고 있다. 원본 소스와 FM 세이브는 동봉되지 않았다.

`DynamicPAPlugin`은 `BepInEx.Unity.IL2CPP.BasePlugin`, `DynamicPAUi`는 Unity `MonoBehaviour`다. 참조에는 .NET 6 계열, BepInEx Core/Unity IL2CPP, Il2CppInterop.Runtime, Il2Cppmscorlib, Unity Input System·UI Toolkit·IMGUI, System.Text.Json·압축 라이브러리가 있다. 실행 중 게임 데이터는 같은 프로세스의 네이티브 블록에서 읽는다.

| 기능 | 확인된 클래스와 동작 |
|---|---|
| 연결 | `Native.TryAttach`가 `game_plugin.dll`을 찾는다. `Layout`의 Steam/Xbox 프로필, `Native.CheckBuild`의 타임스탬프·타입/가상 테이블·코드 검사와 `AutoLocate.Find` 경로가 있다. `Native.VerifyAuto`는 선수 나이·CA/PA 등 범위를 확인한다. |
| 선수 조회 | `Native.ReadAll`이 선수 목록을 읽고 가상 함수 테이블로 객체 종류를 구분한다. `Native.ReadPlayer`가 32비트 UID, 생년월일, 각각 16비트 CA·PA를 읽는다. 중복·값 범위·목록 변경을 검사한다. 외부 기록의 키는 `uid + dob`다. `NameReader.Read`, `Policy.AgeOn`에서 이름과 연령을 구한다. |
| 구단·대회·포지션 | `ClubReader.ClubOf`는 구단 ID·이름을, `LeagueReader.Prepare/Membership`은 TEAM/CLUB/COMP 객체에서 소속 단서를 얻는다. `ClubReader.BestPosition`과 `LeagueReader.Position`은 적성 기반 대표 포지션/그룹이다. |
| 날짜와 정산 | `DynamicPAUi.Update → Poll → Native.DateRaw → Layout.DecodeDate`. 게임 모드·날짜·목록 변화를 확인한다. `Policy.NextDueFrom`과 `CheckDue`가 7월 1일을 기준으로 정산 예정과 등록 후 유예 등을 판단한다. 변경이 있는 정산은 UI 승인 입력을 받는다. |
| 기존 모드의 쓰기 | `DoSettle`은 적용 시점에 선수 목록을 다시 읽고 계획을 갱신한다. `Native.Reread`로 선수 동일성과 기존 값을 확인한 후 `Native.WriteUInt16`이 Windows `WriteProcessMemory`로 PA를 기록한다. 즉시 재조회하고 배치 후 `ReadAll`로 대상·비대상 값을 다시 검증한 뒤 상태를 저장한다. 실패할 때 일부 값이 적용됐을 수 있으며, 자동 원복은 확인되지 않았다. 쓰기 재조회와 세이브 저장·재로드는 별개 검증이다. |
| 커리어 연결 | `Store.Match`가 미래 날짜 상태를 제외하고 현재 UID·생년월일·PA를 `expected_pa`와 비교한다. `CheckCareer`가 불확실할 때 선택 창을 표시한다. `Connect`가 상태·평점 누계를 로드하고 `SeasonTracker.SetAsideAfter`가 미래 스냅샷을 `rating/_other_timeline/`으로 옮긴다. `Store.AddState/SaveCareer`에는 임시 파일 후 이동이 있다. |

엑서터 `career.json`은 2026-07-13 등록, 2027-07-01 정산을 기록한다. 등록 상태 CSV 93,282행, 정산 상태 104,260행이다. 변경 CSV의 3,239건(상승 2,710, 하락 529)은 모두 `pa_after - pa_before = change`이고, `uid + dob`로 연결한 정산 `expected_pa`와 일치했다. 공용 로그는 빌드 연결, 선수값 검사 통과, 사용자 클릭과 3,239건 정산을 기록한다. 저장 후 재시작까지의 지속성은 검증하지 않았다. 엑서터 설정은 평점에 CA 성장도 함께 반영했다.

### 3.2 시즌 원시 블록과 기록

- `Native.ReadAll → SeasonTracker.TryRow → Record`는 로드·해석 가능한 선수들의 **클럽 시즌** 자료를 ZIP 내 gzip CSV에 저장한다. `club_*.csv.gz` 헤더는 `uid,dob,rating_sum,minutes,rated`다. `rated`는 평점을 받은 경기 수다. `comp_*.csv.gz`의 `uid,dob,comps`는 소속 대회 ID 목록이며 세미콜론으로 여러 ID를 담을 수 있다. 이를 연결해도 경기별·대회별 분 배분은 나오지 않는다.
- `SeasonTracker.TryRow`는 Dynamic PA 1.2.10에서 `LivePlayer.Data + 0x108`의 포인터를 읽고 대상의 `+0x48`에서 행 포인터를 얻는다. 16바이트 행의 `+0x08` 평점 합계, `+0x0A` 출전 분은 16비트, `+0x0E` 평점 경기 수는 1바이트다. 분·횟수·평점 합계 범위 검사가 있다. 이 배치를 새 빌드에 그대로 적용할 근거는 없다.
- `MaybeTrack`은 기본 7 게임일 간격으로 수집한다. `SeasonTracker.Finals`는 분 누계가 감소하기 직전 행을 후보로 보존하고 마지막 변경일과 정산일 21일 기준 등을 사용한다. 시즌 경계의 잔존 누계를 정산에 쓰기 위한 방식이다. 엑서터 ZIP에는 주 경로에 51일치 `club/comp` 쌍, 다른 타임라인에 헤더만 있는 4개 파일이 있다. 2026-11-12의 클럽 50,047행과 11-19의 325행처럼 수집량이 급변한 사례의 원인은 미확인이다.
- `StatsReader.Dump`는 같은 `+0x108` 포인터 대상의 앞 128바이트와, 그 안의 포인터 후보가 가리키는 최대 64바이트를 16진수로 기록한다. 초기 읽기 실패 시 빈 `stats`가 가능하다. `DynamicPAUi.MaybeObserve`는 연결된 커리어에서 선수 목록을 순회하고 나이 상한 이하 또는 지정 UID를 `uid,dob,age,ca,pa,stats`로 저장한다. 소속 구단 제한은 확인되지 않았다. 대회 행 열거 및 고급 필드 해독은 확인되지 않았다.
- 실제 `<FM>\BepInEx\config\skimer.dynamicpa.cfg`의 `[RatingResearch]`는 `Enabled=false`, `IntervalDays=7`, `MaxAge=24`, `WatchUids=`였다. 기능을 승인 후 시험한다면 이 섹션에서 활성화하고 UID를 쉼표로 지정할 수 있다. 산출 경로는 현재 `DataFolder` 기준 `<FM>\BepInEx\DynamicPA\observe\<커리어 ID>\obs_YYYY-MM-DD.csv.gz`. 기존 관측 파일은 확인되지 않았다. 관측과 일반 `[Rating]` 기록은 별개이며, 관측 기능을 위해 정산할 필요는 없다.

사우디 리그 증거는 ZIP의 `league_strength.csv`에서 ROSHN 사우디 리그 ID `7920263`을 찾고, 같은 날짜의 `comp`에서 정확한 ID 토큰을 선택해 `uid + dob`로 `club`에 연결해 얻었다.

| 날짜 | 사우디 리그 ID 연결 행 | 분과 평점 경기 수가 모두 양수 |
|---|---:|---:|
| 2027-06-17 | 375 | 369 |
| 2027-06-24 | 150 | 11 |
| 2027-07-01 | 111 | 1 |

6월 17일 예시 `216444,1993-12-23,1940,2603,29`. 사우디 소속과 연결되는 선수의 **클럽** 기록이 있다는 증거다. 마르티넬리 개인 행, 리그 전용 분, 당시 리그 전체 명단, 급감 원인의 확정에는 추가 검증이 필요하다. `SeasonTracker.Finals`는 저장된 평점 스냅샷을 사용하며, Dynamic PA가 FM의 `CareerStats` 이력을 읽는 경로는 발견되지 않았다.

## 4. FM 자체 시즌·커리어 경로

### 4.1 선수 개인과 과거 기록

| 설치 파일, 타입·메서드 | 확인한 바인딩·동작 |
|---|---|
| `FM.UI.dll` | `FM.UI.SeasonStatsReference`, `SeasonStatsRowReference`, `SeasonStatsSelectedCompetitionsReference`, `CareerStatsReference`, `CareerStatsFullReference` |
| `FM27.PreMatchBroadcast.dll`, `PlayerReader` 생성자 | 별도의 `BindingScope`에 이미 확보된 선수 참조를 `person`으로 넣는다. `person.UniqueId`, `Team.UniqueId`, `PlayerLastPosition`, `BestSinglePositionMask`, `Form.MatchesData` 등 후보를 바인딩한다. 임의 숫자 UID를 선수 참조로 바꾸는 단계는 여기서 증명되지 않는다. |
| `PlayerReader.CaptureSeason` | `person.SeasonStatsList`의 `ICollection.Count`와 행을 읽는다. `Competition`, `Competition.UniqueId`, `Competition.IsFriendly`, `Appearances`, `Goals`, `Assists`, `CleanSheets`를 바인딩한다. |
| `PlayerReader.CaptureLastSeason/CaptureOtherClub` | `person.CareerStatsPerSeason`을 읽는다. `SeasonYear`, `Team.IsNation`, `Team.Club.UniqueId`, `Goals`, `Appearances`, `SeasonStats.{Assists,AverageRating,Appearances}`, `SeasonStatLeagueOnly.{Assists,AverageRating,Appearances}`에 접근하는 코드가 있다. |
| `PlayerReader.CaptureAssistHistory` | `person.CareerStatsPerSeasonLeagueOnly`에서 `SeasonYear`, `Appearances`, `SeasonStatLeagueOnly.Assists`를 읽는다. |
| `FM27.PlayerStats.dll`, `CompetitionStatsProbe`와 `ClubRecordsReader` | 각각 `SeasonStatsList`, `SeasonStatsSelectedCompetitionsData`, `SeasonStatsCombinedRow.{Appearances,Goals,Assists}`와 개인 커리어 시즌/리그 전용 목록의 별도 단서를 제공한다. |

조회 키는 **선수 UID, 대회 DB ID, 시즌/대회 인스턴스, 스테이지, 구단 또는 구단 재적 구간**으로 구분한다. `Competition.UniqueId`와 관측 파일의 DB ID가 동일한 종류인지 대조한다. 같은 시즌 아스날과 알 힐랄이 모두 존재하는 마르티넬리 사례처럼, 선수와 연도만으로 합치면 잘못된 행이 섞일 수 있다. 커리어 화면의 리그·토너먼트·대륙간·국가대표·비공식·전체(구단)는 범주 또는 합계일 수 있으므로 대회 ID가 없는 값을 임의의 단일 대회로 매핑하지 않는다.

### 4.2 대회 선택자와 순위표 제한

`FM.UI.dll`의 `CompetitionStageReference`, `CompetitionStageWithStatsReference`, `CompetitionStatsPlayerStatsListReference`, `CompetitionStatsPlayerStatsReference`, `CompetitionStatsTopPlayerReference`, `PlayerStatValuePairReference`를 확인했다. `FM27.PreMatchBroadcast.dll`의 `LeagueRankReader`는 `league`, `Type`, `Stage`를 설정하고 `league.PlayerStats.Players` 및 `league.PlayerStats.StatValueHeader/StatValueHeaderLong`을 바인딩한다. `Wait`가 반환 목록의 직접 `Count`를 읽고 `Rows`가 `.Player.UniqueId`와 `.StatValue`를 읽는다. 득점 `Type=2`, 도움 `Type=5`는 코드와 기존 로그 양쪽에서 확인됐다.

두 지표는 **소비자에게 반환된 목록이 100행**이었다. 출장 표 하단에서 89위부터 12명은 화면도 100행과 일치한다는 추가 단서다. 정렬 이전 전체 원본의 존재와 조회 가능성, 호출 요청의 제한 위치, 나머지 지표의 상한은 미검증이다. 순위표 밖 치그와다의 개인 대회 행은 34경기·xA 9.22를 표시한다.

화면의 92개 선택 항목은 기본 18, 공격 38, 수비 18, 골키퍼 18이다. 총합·90분당·비율이 포함된 UI 개수이다. `global-metadata.dat`에서 다음 이름형 키를 확인했으나, 문자열의 존재만으로 화면 카드의 숫자형 `Type`이나 호출 가능성을 확정하지 않는다.

| 그룹 | 확인된 이름형 키·후보 |
|---|---|
| 공격 | `ExpectedGoals`, `ExpectedGoalsPer90`, `NonPenaltyExpectedGoals`, `NonPenaltyExpectedGoalsPer90`, `ExpectedAssists`, `ExpectedAssistsPer90`, `ProgressivePasses`, `ProgressivePassesPer90`, `OpenPlayKeyPasses`, `OpenPlayKeyPassesPer90`, `OpenPlayCrossesAttempted`, `OpenPlayCrossesCompleted` 및 두 `Per90` 후보 |
| 수비·비율 | `Interceptions`, `Blocks`, `ShotsBlocked`, `ShotsBlockedDefending`, `ShotsBlockedDefendingPer90`, `KeyHeaders`, `KeyHeadersPer90`, `TackleAttempts`, `TackleCompleted`, `TackleCompletionPercentage`, `PassCompletionPercentage` |
| PK·골키퍼 | `PenaltiesScored`, `PenaltiesTaken`, `PenaltiesSaved`, `ExpectedGoalsAgainst`, `ExpectedGoalsPrevented`, `ExpectedGoalsPreventedPer90`, `TotalSavePercentage`, `TotalExpectedSavePercentage`, `ShotsFaced` |
| 표시와 정렬 | `StatValue`, `StatValueFloat`, `StatValueSortOrder`, `StatValueHeader`, `StatValueHeaderLong` |

오픈 플레이 xA의 정확한 키, 동일한 한글 ‘차단’ 카드 두 개의 숫자형 ID, xGP의 정렬 속성은 미확인이다. `Blocks`와 `ShotsBlockedDefending`은 별도 키 후보이고, 가로채기 카드의 수치 열 제목도 ‘차단’으로 표시된 사례가 있다. 태클 ‘성공률’ 중 한 카드는 66 같은 횟수, ‘성공률(%)’ 카드는 92% 같은 비율을 표시한다. 번역명만으로 매핑하지 말고 `Type`, 값 속성, 헤더와 정렬·단위를 따로 기록한다.

**UI 항목 인벤토리.** 아래는 사용자 확인 목록이다. 동일한 카드명이 반복되면 화면상의 두 항목으로 유지한다.

| 그룹 | 화면 항목 |
|---|---|
| 기본 18 | 출장 횟수, 선발 출장, 이긴 경기 수, 패한 경기 수, 경고, 퇴장, 경기 MVP, 활동량, 활동량/90, 평균 평점, 성공한 헤더, 헤더 성공률, 실패한 헤더/90, 소유권 획득, 고강도 스프린트, 고강도 스프린트/90, 팀 실점, 팀 득점 |
| 공격 38 | 득점, xG, 기대 득점 초과, 기대 득점 미달, 평균 득점 시간, 슈팅, 유효 슈팅, 유효 슈팅률, 전환 비율, 슈팅/90, 프리킥 득점, 페널티킥 성공·시도·성공률, 도움, 도움/90, 중요 패스, 중요 패스/90, 오픈 플레이 중요 패스, 창출한 득점 기회, 시도한 패스, 패스 성공률, 드리블 횟수, 드리블/90, 오프사이드, 피반칙, xA, npxG, npxG/90, 오픈 플레이 xA, 기회 창출/90, 오프사이드/90, 성공한 크로스/90, 성공한 패스/90, 전진 패스, 오픈 플레이 중요 패스/90, 전진 패스/90, 오픈 플레이 xA/90, 오픈 플레이 시도 크로스/90, 오픈 플레이 성공 크로스/90 |
| 수비 18 | 태클 성공률(횟수형), 태클 성공률(%), 태클/90, 중요 태클, 중요 태클/90, 중요 헤더, 중요 헤더/90, 가로채기 성공, 차단, 걷어내기, 차단, 수비 시 슈팅 차단/90, 반칙, 압박 시도, 압박 성공, 소유권 상실, 자책골, 자책골/90 |
| 골키퍼 18 | 실점, 무실점, 무실점/90, 잡은 슛, 잡은 슛/90, 튕겨낸 슛, 튕겨낸 슛/90, 막은 슛, 막은 슛/90, 실점/90, 기대 실점/90, xGP, xGP/90, 선방/90, 기대 선방/90, 선방률, 기대 선방률, 페널티킥 방어 |

## 5. 리그 설정, 시즌 보존 및 검증 기준값

현재 설정은 프리미어 리그·챔피언십·리그 원이 ‘경기 보지 않음’, EFL 리그 투가 ‘모든 리그 경기’다. 프리미어 리그 외데고르의 개인·대회 화면에서 31경기·9도움·xA 8.36이 일치한다. 사용자 구단 밖이면서 상세 수준이 낮은 리그에서도 시즌 세부값이 있는 사례다. 챔피언십·리그 원은 설정만 확인했다.

브렌트포드 0–2 아스날(2026-12-02)은 스코어·득점 이벤트가 있지만 상세 팀 지표·라인업·xG 그래프가 표시되지 않았다. 사용자 관찰상 리그 투 애크링턴–크루도 상세 통계가 표시되지 않았다. 반면 엑서터 4–1 스윈던의 상세 보고서는 표시됐다. 개별 보고서 가용성, 현재 상세 설정, 현재 시즌 누계 가용성은 별도 변수다. 경기 당시 처리 방식과 시즌 통계의 정확한 생성·저장 구조는 미확인이다.

| 선수·범위 | UI 기준값 | 검증 포인트 |
|---|---|---|
| David Chigwada · EFL 리그 투 · UID `2000386941` | 32선발+2교체, 7골, 12도움, xG 5.22, xA 9.22, 가로채기 43, 전진 패스/90 1.98, 태클 83%, 헤더 성공 31·33%, 패스 87%, 평균 7.15 | **2,550분은 역산**. 12×212.50, 7×364.29의 일치. 출장 순위표 밖 선수의 개인 대회 행. |
| Martin Ødegaard · 프리미어 리그 | 30선발+1교체, 4골, 9도움, xG 4.38, xA 8.36, 전진 패스/90 2.79, 가로채기 29, 소유권 획득·상실/90 7.21·5.72, 태클 77%, 헤더 성공 14·31%, 패스 86% | **1,809분은 역산**. 9×201.00, 4×452.25. 사용자 구단 밖 및 다른 활성 리그. UID는 승인 후 정확히 확인한다. |
| Jack Porter · EFL 리그 투 · UID `2000407543` | 21경기, 15실점, 11무실점, 실점/90 0.71, xGP −6.78, xGP/90 −0.32, 선방률 84%, 기대 선방률 91% | **1,890분은 역산**. 15×126.00. 개인 및 순위표 xGP/90 일치. 패스 표시는 리그 행 85%, 상세·전체 86%. |
| Gabriel Martinelli · 알 힐랄 · 사우디 프로리그 | 2027/28 현재 행 0경기. 2026/27 이력의 리그 행 29경기, 12골, 10도움, MVP 4, 경고 3, 퇴장 0, 태클 성공/90 1.35, 패스 86.1%, 드리블/90 3.06, 유효슈팅률 56.25%, 반칙 27, 피반칙 44, 평점 7.28 | 비활성 리그의 종료 시즌과 현재 0경기를 구분. 실제 출전 분 미노출. 동일 시즌 아스날 행 별도. UID는 미검증. |
| Jens Petter Hauge · 보되/글림트 · 엘리테세리엔 | 2027 리그 6경기, 2골, 1도움, xG 0.46, xA 0.81, 평점 6.98. 2026 리그 24선발+2교체, 4골, 7도움, MVP 5, 평점 6.91 | 달력연도 시즌과 과거 행 보존 비교. 리그 로드 상태와 UID는 별도 확인. |

추가 EFL 리그 투 순위 기준값은 호펠 UID `2000353423` xA 12.89(1위), 오픈 플레이 xA 12.89, 오픈 플레이 중요 패스 73, 기회 창출 41, 41경기·14도움. 매시 UID `2000210530` xA 8.56(공동 15위), 전진 패스 280(공동 6위), 가로채기 135(16위), 42경기·8도움·패스 85%. 리돌피 UID `2000403062` 전진 패스 337(1위), 가로채기 149(7위), 41경기·4도움·패스 80%. 시노자키 UID `2000543202` 전진 패스 237(16위), PK 5/5, 패스 89%. 조슈아 스티븐슨 가로채기 171(1위). 대니 로즈 UID `28060396` 36골, xG 30.42, npxG 28.75(각 1위). 치그와다 xA 9.22는 9위, 외데고르 xA 8.36은 프리미어 리그 7위였다.

**xGP 보류.** 총합 표의 관찰값은 부스 −0.65, 핌 −1.45, 스미스 −1.99, 포터 −6.78, 바이크로프트 −14.42 등이다. 총합 카드가 `-`, 90분당 카드는 선수 94명·−0.66으로 표시됐다. xGP/90 표 상단은 −0.66, −0.15, −0.61, −0.22 순으로 표시값과 순위가 맞지 않았다. 포터 총합과 역산 분에서 −0.32가 나오지만, 이로써 부호·공식이 확정되지는 않는다. 실제 분·피유효슈팅·실점·기대 실점·정렬값을 각각 확인하기 전까지 xGP는 평가 입력에서 제외한다.

**보존 범위.** 마르티넬리의 현재 0경기는 2027/28 행이 존재하고 2026/27 상세 행이 남는 것으로 보아 시즌 갱신이 가장 설득력 있는 해석이다. 하우게는 달력연도 2026과 2027을 별도 조회할 수 있다. 오래된 행은 출전·득점이 보여도 도움·평점 등이 비어 있다. 게임 시작 전 DB 이력, 시뮬레이션으로 생성한 이력, 누적 보존 기간, 화면에 없는 원시값은 따로 검증해야 한다. 시즌 시작/종료는 대회별로 판별하며 공통 날짜로 추정하지 않는다.

## 6. 일레븐폼 수집과 정확성

자료 루트 `<사용자 문서>\ELEVENFORM-FM27` (이하 `<ELV>`).

- **경기 녹화.** `<FM>\BepInEx\plugins\ELEVENFORM\ELEVENFORM.Collector.dll`의 `LiveReader.Update`, `MatchStepHook`, `StatsReader`, `MatchSaver`가 틱·이벤트·통계 등을 수집하고 `.elvfm`을 저장한다. 로컬에서 확인한 56개 파일 중 파일명상 엑서터 55개, 노샘프턴–로더럼 1개였다. 이 사례만으로 타 구단 경기의 자동 수집 조건이나 전 경기 수집 여부를 확정할 수 없다.
- **리그 스캐너.** `<ELV>\logs\scanner-20261202-154852.log`에 연결 직후 `500 kept, 0 added`, 날짜·순위표 변화 뒤 `live league read again`, `catch-up, other fixtures`가 기록된다. 종료 기록 재조회 경로를 뒷받침하지만, 경기별 최초 수집 시각과 오래된 경기의 조회 한계는 미확인이다. `league-log\651-2026.json`은 579경기 중 엑서터 미참가 525경기, 30팀, 915개 선수 UID, 20,863개 선수 행. 529경기에 `competitionDbId`가 없었다. `689-2026.json`은 노샘프턴 30경기 중 미참가 25경기이며 공통 대회 ID `14`가 있어 서로 다른 활성 리그 전체 수집을 증명하지 않는다. `match-store\651.json`의 `own` 54·`scouted` 59는 별도 자료다. 스캐너 로그 420회에 표시된 실행 시간 중앙값 약 159ms, p95 약 506ms는 해당 호출만의 기록이다.
- **필드 해석 위험.** `s`는 파일/버전에 따라 공백 구분 문자열 또는 숫자 배열로 관찰됐다. 문자열의 빈 토큰을 보존하고, 배열은 해당 파일의 `fields` 인덱스로 해석한다. `distance_km` 빈 값 2,798행 중 2,794행은 `played=false`, 4행은 `true`. 골키퍼 실점 열의 `255`는 20,646행으로, 의미가 확인되기 전 실점 합계에 넣지 않는다. `key_passes`, `open_play_key_passes`, `pressures_completed`, `yellow_cards`가 전 행 0인 표본이 있다. 경기별 포지션 후보 `ip`, `oop`는 별도 속성이며 이 53개 집계에 출전 분은 없다. 득점열 합계가 스코어와 맞지 않는 팀별 경기 표본은 선수 행이 있는 1,156건 중 998건이었다.

### 6.1 리그 로그의 53개 선언 필드 (파일 순서)

괄호의 설명은 선언된 이름의 의미다. 검증된 실제 열 정의는 아래 경기 대조를 참조한다. 기본 단위는 선수 × 경기의 횟수, 기대값은 경기 단위 합계 후보, 이동 거리는 km 이름으로 선언된다. 임계값·소유권 정의·정확한 결측 코드는 미확인이다.

| 번호 | 필드 |
|---|---|
| 1–8 | `goals`, `assists`, `shots`, `shots_on_target`, `shots_blocked`, `shots_from_outside_box`, `goals_from_outside_box`, `free_kick_shots` |
| 9–13 | `xg`, `npxg`, `xa`, `clear_cut_chances_created`, `dribbles` |
| 14–20 | `passes_attempted`, `passes_completed`, `key_passes`, `open_play_key_passes`, `progressive_passes`, `crosses_attempted`, `crosses_completed` |
| 21–29 | `tackles_attempted`, `tackles_completed`, `key_tackles`, `headers_attempted`, `headers_won`, `headers_lost`, `interceptions`, `clearances`, `blocks` |
| 30–35 | `possession_won`, `possession_lost`, `pressures_attempted`, `pressures_completed`, `sprints`, `distance_km` |
| 36–42 | `mistakes_leading_to_goals`, `fouls_made`, `fouls_against`, `offsides`, `yellow_cards`, `throw_ins`, `corners` |
| 43–47 | `saves_held`, `saves_parried`, `saves_tipped`, `penalties_faced`, `goals_conceded_gk` |
| 48–53 | `short_passes_attempted`, `short_passes_completed`, `medium_passes_attempted`, `medium_passes_completed`, `long_passes_attempted`, `long_passes_completed` |

### 6.2 직접 대조한 경기와 시즌

2027-04-03 엑서터 4–1 스윈던, 리그 로그 경기 키 `15841`, `competitionDbId=14`, 홈 `651`, 원정 `725`. 비교 파일 `<ELV>\matches\2027-04-03 엑서터 시티 FC 4-1 스윈던 타운 FC (match-1796388265525).elvfm`.

| 항목 | FM 보고서 | 리그 스캐너 JSON | 경기 녹화 `stats.json` |
|---|---:|---:|---:|
| 골 | 4–1 | 0–16 | 4–1 |
| 슈팅 | 14–16 | 1–4 | 14–16 |
| 유효 슈팅 | 7–6 | 1–0 | 7–6 |
| 팀 xG | 4.11–1.11 | 4.10–1.10 | 4.109–1.108 |
| 전진 패스 | 36–67 | 10–11 | 36–67 |
| 호펠 도움·xG | 1·0.57 | 0·0.57 | 1·0.574 |

재현 시 리그 JSON의 `matches["15841"].players`에서 팀과 `played`를 검사하고 필드 인덱스로 합산한다. 녹화 파일은 `ELVFM` 헤더 뒤 매니페스트의 멤버 오프셋(매니페스트 직후 기준)으로 gzip `stats.json`을 읽는다. 해당 멤버는 51개 `fields`와 선수 `values`, `minutes`, `playerMinutes`, `changes`를 제공하며 출처는 리플레이 객체의 `GAME_MATCH_STATS`로 기록됐다. 멤버의 제작자 상태 표시는 자체 검증 등급으로 취급한다. 이 경기의 직접 일치는 모든 녹화/필드의 정확성 보증으로 확대하지 않는다.

2027-06-21까지 `league=true`, 엑서터 참가, `played=true` 조건으로 합산한 리그 스캐너 결과는 다음과 같다. 경기 집합은 FM 리그 투와 동일하다고 확인되지 않았다.

| 선수 | FM 시즌 기준 | 스캐너 합계 |
|---|---|---|
| 호펠 | 41경기, 14도움, xA 12.89, 오픈 플레이 중요 패스 73 | 43행, 도움 0, xA 13.45, 오픈 플레이 중요 패스 0 |
| 치그와다 | 34경기, 12도움, xA 9.22 | 36행, 도움 0, xA 9.33 |
| 매시 | 42경기, xA 8.56, 전진 패스 280, 가로채기 135 | 43행, xA 9.10, 전진 패스 61, 가로채기 38 |
| 리돌피 | 41경기, 전진 패스 337, 가로채기 149 | 42행, 전진 패스 42, 가로채기 88 |
| 대니 로즈 | 41경기, 36득점, xG 30.42, npxG 28.75 | 43행, 득점 23, xG 31.02, npxG 29.35 |

단일 경기에서 불일치가 재현되므로 시즌 합산 범위 차이만으로 설명할 수 없다. 매핑·원본 해석·기록 버전 혼합 중 원인은 미확인이다.

## 7. 실제 포지션·출전시간

- 등록 적성, 마지막 경기 포지션, 경기별 실제 슬롯, 포지션별 시즌 분을 각각 다른 값으로 취급한다. Dynamic PA의 대표 포지션은 등록 적성이다. FM 바인딩의 `PlayerLastPosition`도 마지막 포지션 후보일 뿐이다.
- 호펠의 FM 개인 성적 화면은 개별 경기의 실제 위치 `AM (R)`, 역할 `WFD`, 투입·퇴장 등 시점을 표시한다. `Form.MatchesData`, `FixtureLineupReference`, 녹화 파일의 경기별 슬롯·시간을 후보로 둔다. `ip`/`oop` 슬롯 매핑, 경기 중 포지션 이동, 포지션별 분의 시즌 원본은 미검증이다.
- 대회별 실제 분은 `SeasonStatsRowReference`에서 우선 찾는다. 화면 역산 기준값을 원시 분과 구분한다. 커리어 이력도 90분당 수치가 표시되지만 원시 분의 저장·조회 여부는 별도다. 출전 경기 수×90이나 클럽 시즌 분을 대회 분으로 대입하지 않는다.
- 성공률은 같은 범위의 성공·시도 횟수로 재계산한다. 시노자키 PK 5/5는 검증하기 쉬운 기준이다. 90분당은 같은 범위의 총합×90÷실제 분으로 재계산하고 표시 반올림을 허용한다.

## 8. 승인 후 읽기 전용 프로토타입

### 8.1 구현 범위와 진행 순서

1. **대조 환경 고정.** 설치 빌드/모듈 버전/인터롭 해시를 기록한다. 사용자 승인 후 일시정지한 엑서터 복제 세이브를 사용한다. 가능하면 게임 날짜 2027-06-21의 동일 분기다.
2. **독립 C# 일회성 검사 도구.** 기존 BepInEx IL2CPP 환경과 게임의 기존 읽기 바인딩이 후보이다. 코드·평가 프리셋을 기존 모드에서 복사하지 않고 독립 작성한다. 시작점은 수동 요청 1회, 대상은 치그와다·외데고르·포터·마르티넬리·하우게 다섯 명이다. 기존 모드에 로드 의존성을 두지 않는다.
3. **UID 해석 검증.** 대상 프로필을 열기 전에 숫자 UID로 선수 참조를 얻고, 반환된 UID와 구단을 확인한다. 실패하면 해당 단계와 이유를 기록한다. 기존 참조를 넘겨 얻은 성공은 별도 진단으로 표시하며 UID 직접 조회 성공으로 세지 않는다.
4. **현재 시즌 조회.** `person.SeasonStatsList`에서 대회 ID·행을 열거하고 시즌/스테이지 범위 확인 후 경기·득점·도움으로 1차 검증한다. 실제 분, xA와 xGP 및 시도·성공 등 고급 필드는 개별로 지원 여부와 실제 값을 기록한다. 프로필·순위표 없이 읽은 결과를 표본 UI 수치와 비교한다.
5. **커리어 조회.** 두 `CareerStatsPerSeason*`를 각각 비교한다. 마르티넬리의 2027/28 0경기와 2026/27 알 힐랄 29경기·평점 7.28, 하우게의 2027/2026 행이 분리되는지 검증한다. 과거 시즌은 현재 대회 필드의 동일한 보존을 전제하지 않는다. 종료 시즌의 실제 분과 원시 분자는 노출 여부부터 확인한다.
6. **100행 밖과 전체 범위.** 처음에는 치그와다로 개인 데이터가 순위표와 독립적으로 읽히는지 대조한다. 그 뒤 한 활성 리그에서 순위표와 별개의 독립 명단으로 100명 초과를 시험한다. 기준 명단에는 시즌 당시 소속·이적/임대 및 중복을 고려한다. 요청 수, 성공 수, 원인별 누락, 동일 리그·포지션별 표본률을 기록한다. 비활성 리그의 런타임/커리어 조회가 가능한 선수 목록과 역사상 전체 명단 확보는 별개 검증이다.
7. **포지션·기록 범위.** `Form.MatchesData` 및 경기 타입으로 대조한다. 포지션별 누계 분을 읽을 수 있으면 대회 분과 일치 여부를 확인한다. 해당 행이나 필드가 없으면 별도 상태로 남기고 클럽 적성으로 대체하지 않는다.

### 8.2 출력, 운영 안전성, 성능

- 출력은 외부 작업 폴더의 JSONL과 표본 대조 결과로 충분하다. 각 항목에 게임 빌드, 커리어/분기, 게임 날짜, 선수 UID·구단, 대회 ID·시즌·스테이지 또는 집계 범주, 소스 경로, 원시값/표시값·단위, 출전 분의 출처와 상태를 남긴다.
- 결측은 실제 0, 새 시즌 0경기, 행 없음, 필드 미노출, 잘못된 소속/시즌, 조회 실패로 나눈다. 대회-시즌 식별을 못한 행을 합산하지 않는다. UI 문구와 순위표 헤더는 확인 자료로만 저장한다.
- 설치와 실행은 별도 승인 후 복제 세이브에서 진행한다. 프로토타입 경로에는 게임 메모리 쓰기, 정산, 저장·자동 저장 트리거, 외부 네트워크 연동이 필요하지 않다. 날짜·분기·UID 불일치, 빌드 미지원 또는 연속 타임아웃에서 배치를 종료하고 바인딩을 해제한다. 로그의 실행 성공과 세이브 보존을 구분한다.
- 다섯 선수는 소량이지만 현재 실측 시간은 없다. 선수별 요청, 바인딩 왕복, 목록 폭, 게임 스레드 지연, 메모리·출력 크기를 측정한다. 확대 테스트는 작은 배치, 제한된 동시 요청, 프레임별 시간 예산으로 진행한다. 일레븐폼 스캐너 수치를 이 경로의 예상 처리량으로 대입하지 않는다.
- 직접 누계는 전체 선수의 동일한 집계 행을 한 번에 받을 수 있다면 읽기·저장량이 작고 FM 화면과 대조하기 쉽다. 경기별 일괄 조회는 대회와 선수·경기 키를 연결하고 결측·중복·분모를 검증하는 비용이 더 크다. 대신 검증된 경기 기록이 있다면 실제 포지션과 대회별 재집계에 도움이 된다. 두 경로는 같은 시점·대회에 대해 조회 시간, 동일 집계값 일치율과 유효 행 비율을 함께 비교한다.
- Full/Lite는 **실제로 조회되고 검증된 지표, 정확한 대회 분모, 비교 집단 제공률**로 결정한다. 상세 수준은 분석 변수다. 동일 시즌·동일 범위의 검증된 커리어 행은 Lite 복구 후보이고, Dynamic PA의 전환 전 스냅샷은 클럽 시즌 범위를 유지한다. 서로 다른 범위의 분·평점·득점을 하나의 90분당 지표로 합치지 않는다.

## 9. 기술적 제약과 미검증 항목

| 상태 | 판단 |
|---|---|
| 확인 | FM 화면의 대회별 고급 누계, 타 구단 선수, 낮은 상세 설정의 프리미어 리그 예시, 양력·교차연도 시즌 차이, 최근 종료 시즌 커리어 행의 보존 사례. |
| 확인 | 기존 코드의 개인 시즌·커리어 바인딩, 대회 순위표 득점/도움의 100행 반환, Dynamic PA의 클럽 시즌 분·평점 경로, 일레븐폼의 단일 경기 녹화 대조 결과와 스캐너 불일치. |
| 미검증 | 현재 빌드에서 임의 UID→선수 참조 및 무화면 조회, 선수 전체·여러 시즌의 일괄 조회, 순위 제한 적용 지점, 로드되지 않은 선수 확보 범위, 과거 분·원시 분자의 보존 기간. |
| 미검증 | 활성/보기 전용/미로드와 상세 수준의 필드별 제공률, 고급 지표의 비교 가능성, 경기 보고서와 시즌 집계의 내부 저장 분리 방식, 포지션별 시즌 분, xGP 산식과 정렬, 리그 스캐너의 오류 원인. |
| 위험 | 빌드·배포판에 따른 네이티브 구조와 바인딩 변경, 스테이지/플레이오프 및 대회 범주 혼합, 시즌 전환·이적·임대·타임라인 분기, 결측의 0 처리, 번역 중복, 화면 반올림과 집계 불일치, 대량 요청의 프레임 지연. PA 반영을 별도로 구현하게 되면 배치 일부 성공과 재로드 지속성도 검증해야 한다. |

## 10. 참고 파일과 첨부 스크린샷

### 로컬 파일

- 설치 ZIP `<로컬 참고 자료>\DynamicPA.zip`. 핵심 항목 `DynamicPA/Plugins/DynamicPA.dll`, `DynamicPA/LogOutput.log`, `DynamicPA/DynamicPA/세팅/`, `DynamicPA/DynamicPA/careers/<엑서터 커리어 폴더>/`. 커리어 아래 `career.json`, `league_strength.csv`, `changes_2027-07-01.csv`, `state_0001_2026-07-13_register.csv`, `state_0002_2027-07-01_settle.csv`, `state_0002_2027-07-01_settle.csv.rating.csv`, `rating/`. ZIP과 설치 폴더의 날짜별 보존 파일은 다를 수 있으므로 사우디 날짜 대조는 ZIP을 기준으로 한다.
- 초기 `엑서터_다이나믹pa.zip`은 이전 대화에 첨부된 자료다. 조사 환경에서는 대화 첨부의 임시 폴더에서 읽었다. 현재 로컬 고정 경로로 가정하지 않는다. 설치 ZIP에 같은 커리어 구조가 포함돼 있다.
- `<FM>\BepInEx\plugins\FM27PreMatchBroadcast\FM27.PreMatchBroadcast.dll` 및 `native-schema.json`, `<FM>\BepInEx\plugins\FM27PlayerStats\FM27.PlayerStats.dll`. 공용 로그의 기존 득점·도움 100행 확인과 선수 바인딩 읽기 사례의 근거.
- `<FM>\BepInEx\config\skimer.dynamicpa.cfg`, `<FM>\BepInEx\config\com.elevenform.collector.cfg`, `<FM>\BepInEx\plugins\ELEVENFORM\ELEVENFORM.Collector.dll`. `ELEVENFORM.Apply.dll`은 전술 반영 쪽이라 읽기 검증의 필수 파일이 아니다.
- `<ELV>\league-log\651-2026.json`, `689-2026.json`, `651-2027.json`; `player-log\651-2026.json`; `match-store\651.json`; `logs\scanner-20261202-154852.log`; `logs\bepinex-last\LogOutput-20261205-023630.log`.
- `<ELV>\matches\2027-04-03 엑서터 시티 FC 4-1 스윈던 타운 FC (match-1796388265525).elvfm`과 `2026-09-19 노샘프턴 타운 FC 1-0 로더럼 유나이티드 FC (match-1796129909679).elvfm`.

### 스크린샷 목록

아래 참조 번호는 이 문서의 인벤토리용이다. 원본은 로컬 임시 폴더 또는 원본 대화의 첨부에서 보관한다. 이 문서는 원본 이미지를 복사하거나 포함하지 않는다.

| 묶음 | 참조 번호 | 내용 |
|---|---|---|
| 리그 투 순위 | `화면-01` | xA, 호펠·치그와다·매시 |
| 리그 투 순위 | `화면-02` | 전진 패스와 태클 카드 |
| 리그 투 순위 | `화면-03` | 출장 순위표 하단 |
| 리그 투 순위 | `화면-04`, `화면-05` | xGP 총합 및 /90 |
| 개인·경기 | `화면-06`, `화면-07` | 치그와다 대회별 시즌, 호펠 경기별 위치·역할 |
| 개인·경기 | `화면-08`, `화면-09` | 엑서터–스윈던 경기 보고서와 주요 기록 |
| 개인·경기 | `화면-10`, `화면-11` | 포터 개인 시즌 화면과 중복 캡처 |
| 다른 리그 | `화면-12`, `화면-13`, `화면-14` | 프리미어 리그 xA, 외데고르 대회 시즌 및 중복 캡처 |
| 경기·설정 | `화면-15`, `화면-16` | 브렌트포드–아스날 상세 없음, 경기 상세 설정 |
| 사우디 | `화면-17`, `화면-18`, `화면-19` | 마르티넬리 현재 통계, 2027/28 이력 행, 2026/27 알 힐랄 행 |
| 노르웨이 | `화면-20`, `화면-21`, `화면-22`, `화면-23` | 하우게 현재 시즌, 경기력 추적 화면, 2027·2026 커리어 행 |

### 공개 자료

- 대회 화면과 선수 커리어 이력의 공식 설명. [FM27 Deeper, More Immersive World](https://www.footballmanager.com/fm27/features/deeper-more-immersive-world)
- FM27 고급 지표·표시 정밀도·거리별 패스 설명. [FM27 데이터 및 경기 개선](https://www.footballmanager.com/fm27/features/fm27-2d-match-engine-game-editor-and-deeper-world-upgrades)
- 기본 UI 탐색과 메뉴 개편. [FM27 Navigation Upgrades](https://www.footballmanager.com/fm27/features/fm27-clearer-interface-smoother-navigation)
- 제작자의 일레븐폼 경기 녹화·스캐너 기능 소개. 버전 설명은 로컬 파일과 별도 근거로 취급한다. [ELVFM27 제작자 소개](https://www.fmkorea.com/index.php?cpage=2&document_srl=10581041488&mid=fm27data)
