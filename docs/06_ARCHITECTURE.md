# 06 기술 설계 및 데이터 계약

## 모듈
- FMAdapter: 지원 빌드 확인, 날짜/세이브 식별, UID 참조, 현재·과거 시즌/리그/팀 조회. 현재 연구의 Windows x64 BepInEx Unity IL2CPP C# 후보; 빌드별 구조 검증. 독립 구현, 타 플러그인 의존 필수화 금지.
- G1 검증 경로는 BuildGuard, WorldSession, SaveEvidence, PlayerProbe, DiagnosticReport로 구성한다. WorldSession은 로드 전환과 실행 내부 세대를, SaveEvidence는 기대 파일과 관측 로드의 상관을 담당한다. 로드 출처(A)와 읽기 전용 선수 접근(B)을 독립 검증하고, 같은 월드 세대에서 통합 검증(C)한다. 증거 등급과 실패 동작은 [12 G1-A/B/C 설계](12_G1_VALIDATION_DESIGN.md)를 따른다.
- G1 진단 산출물은 평가 입력과 별도 데이터 타입·스키마·저장 루트를 사용한다. 평가·정산 소비자는 진단 및 미지 스키마를 거부한다. 시험용 로드 증거로 정산의 커리어·분기·체크포인트를 대신하지 않는다.
- 선수 참조 확보, 신원 대조, 시즌·커리어 읽기는 교체 가능한 별도 경계다. FM 제공 목록과 숫자 UID로 생성한 참조는 같은 리더로 대조할 수 있으며, 참조 공급자의 수명과 월드 연속성을 확인한다. 숫자 UID 단독 해석, 프로필 미열람 FM 제공 참조 수집, 모집단 전체 확보는 서로 다른 검증 결과다.
- Collector: 첫 이적시장 종료, 리그 마지막 정규 경기 이후 리셋 전의 스냅샷. 시즌 누계 1순위, CareerStats 복구 2순위. 파일 I/O 및 batch 요청 제한, per-frame scan 금지. 필요한 최소 일정 확인; 자동 주간 all players 스캔은 하지 않는다.
- Store: 로컬 versioned files/DB, atomic replace, save lineage, immutable snapshots, 정산 ledger. 저장 방식은 부하 측정 후 선택.
- Evaluator: 순수 오프라인 계산, 용량/커버리지/성인 비교군 → P/F/grade. CA/PA 읽기와 평가·쓰기 분리. 데이터 접근을 mock 가능.
- Planner: 정책 버전/확률/eligibility 기반 변경 계획. 실제 메모리 쓰기 없음.
- Apply: 검증된 후에만 별도 권한, 현재 build/날짜/세이브/선수 키/예상 원 PA/CA 재확인. 충돌 시 중지. 적용 전 계획 영속화, 대상별 결과 재읽기 및 검증, 비대상 샘플/전체 검사 범위 검토. 저장 후 재로드 지속성 증명 별도.
- Report/UI: 영속화된 안전한 리포트만 접근, CA/PA 등 내부값 비공개.

## 데이터 계약 (스키마 필드명 후보, 실 데이터가 아님)
| 엔티티 키 | 필수 값/출처 |
|---|---|
| SaveContext(career_id,branch_id) | fm_build, game_date, last checkpoint, stable seed, state fingerprint, schema/policy_version, interop hash 및 모듈 해시 |
| Player(uid,dob) | name, team/club id, snapshots CA, 실제 PA, current reference, age, position proxy |
| Season(competition_id,season_instance,stage) | 성인 여부, 정규 리그, tier, 날짜/첫 이적시장 종료, 마지막 경기, season calendar, 활성/보기/미로드, 상세 설정 |
| Membership(player,season,interval) | team/club/league, 등록/이적/임대 종류, from/to; 출처 및 신뢰도 |
| PlayerSeason(player,season,team,position_scope) | minutes, starts, apps, rated_games, rating_total/mean, stat map; raw/normalized 분리, 집계범위, source; 대상 경기/스테이지 범위 증거, 실제 포지션별 지표와 분의 범위 일치 증거, 복구 여부 및 종료 확인 |
| Metric | id, value nullable, numerator nullable, denominator nullable, unit, direction, precision, status, evidence |
| TeamSnapshot(team,season,date) | roster identity, CA mean 제외 본인, predicted_rank, reputation, possession, source |
| Cohort(season,position,mask) | 모집단 n, eligibility, covered n, score median/MAD/IQR, reference_version |
| Evaluation(player,season) | eligibility reason, full/lite/defer, core, base, P,F, grade, contribution/reliability/mask |
| Settlement(player,season,annual_cycle) | identity, expected_pa, target_pa, baseline, cumulative, streak, deterministic draws, status, timestamp, rules version; plan_id, input_hash, lineage/checkpoint evidence, per-player write intent/readback, roster/batch fingerprint, save verification |
모든 자료에는 게임 날짜와 출처, 실제 시즌/대회, 분모, 범위(리그/클럽/시즌 역사/경기), 확인 상태를 넣는다. 키는 UID+dob; 현재 소속으로 과거 팀 확정 금지. 기록의 중복 및 분기 처리. 0은 관측된 값, null은 없음.
status: observed, actual_zero, not_applicable, unavailable, partial, new_season_zero, row_missing, query_failed, unverified_mapping. sentinel는 원본 보존 후 미검증. NaN/Infinity/음수 minutes 거부. rating의 rated는 전체 경기 수가 아님.

## 데이터의 우선순위
1. FM 현재 시즌 선수별·대회별 누계 (SeasonStats), 실제 출전 분과 원시 값.
2. FM 과거 시즌 CareerStats: 해당 정산 슬롯의 종료 시즌에 한해 10_EVALUATION_DATA_CONTRACT.md §1 통과 시 복구, 모드는 §4에 따라 판정. 임의 옛 시즌 소급 금지.
3. 검증된 대회 순위표는 교차 확인용. 상위 100개만으로 모집단 분포 금지.
4. 경기 기록은 포지션/경기 단위 교차검증만, 시즌 집계는 우선순위 낮음. ElevenForm scanner JSON 불일치로 평가 입력 제외. .elvfm도 충분한 범위 확인 전 전세계 수집원 금지.
5. Dynamic PA 기존 클럽 누계는 리그 누계와 혼합하지 않는다. 범위 확인한 경우에만 제한 Lite 검토.
SeasonStats의 일부 행과 필드를 읽는 기존 코드가 정적으로 확인됐다. 임의 UID를 통한 전체 선수 프로그램 접근 범위는 미검증이다. 대회 UniqueId와 DB ID는 일치 여부를 확인하기 전 동일 키로 취급하지 않는다. 실제 출전 위치 및 분은 PoC에서 적성/마지막 포지션으로 대체하지 말고 각각 별도 필드로 반환한다. 게임 화면에 표시되는 값만으로 접근 확인 처리하지 말 것.

## 정산 재현성, 분기, 무결성
stable deterministic RNG = seed(career_id, stable player uid+dob, annual slot, purpose stream base/streak/softcap). 임의 wall clock 또는 현재 프레임 seed 금지. 동일 세이브 상태 재로드로 결과가 달라지지 않도록 immutable 계획 및 seed 영속화. 진짜 분기에는 별도 branch lineage와 입력 hash를 남기되 동일 연도 추첨을 재실행해 유리한 값 선택 못하게 한다. 입력이 달라졌으면 규칙 재계산과 난수 고정 정책 적용; 정확한 분기 인식은 실험으로 확정.
경력 등록/매칭은 현재 게임 날짜+선수 UID/dob+기존 기대 PA 등 일치 관측을 활용하는 후보. 날짜만 동일한 분기는 같지 않음. 동일 선수 시즌 적용 ledger와 최근 12개월 유효 정산 체크 모두 통과. 같은 분기에 이미 반영된 값에는 재적용 금지. 장부와 게임 상태가 불일치할 때는 11_SETTLEMENT_RECOVERY.md의 판정표에 따라 쓰기 중지, 동일 계획 복구 여부를 검증한다. 계산 당시와 적용 당시 변경이면 계획 stale; 새 계획 승인/안전 유예.
journal 상태 candidate/planned/verified/applying/applied/readback_verified/save_verified/failed/needs_recovery. 중간 실패 시 무조건 자동 원복이라고 가정하지 말고 쓰기 중단, 로그 및 변경된 UID 목록, 복제 세이브 회복 절차. 현재 PA 기대값 불일치/외부 도구 변경 탐지. 실제 게임 저장과 sidecar 저장은 서로 다른 transaction임을 명시.
게임 본체를 자동 저장/덮어쓰기 금지. 정산 자동 스케줄 vs 승인 UI 정책은 미정; 첫 배포도 최소 확인 단계 권장. 읽기만 활성화된 상태가 기본.

## 성능 및 운영
매 프레임 전체 데이터 조회 금지, 게임 시간 기준 최소 스케줄 확인. 실제 요청은 작은 batch/cancel/timeout, main-thread 바인딩 제약 확인, 안전한 해제. 전체 로드 선수 vs 평가 후보 + 성인 비교군의 조회 범위 계측. 일시정지에서 5명→한 리그→복수 리그→세계 규모 단계. 메모리·디스크·평균/P95 응답 및 프레임 지연, FM Continue/시즌 전환 시간 baseline 기록. 목표 예산은 측정 후 설정. 성능을 위해 잘못된 데이터나 예측한 분모로 대체하지 않는다.
로그는 로컬, 개인정보·설치경로·숨은 PA 외부 전송 금지. 기존 플러그인과 동시 PA 적용 충돌 경고/차단 검토. 게임 패치별 fail closed 후 읽기/쓰기 재검증.

## 혼합 아키텍처와 독립 Core

이 절은 G1 경기 UI 양성 대조 기록 7fac265 이후 채택한 책임 경계다. 앞의 데이터 안전 조건과 10·11의 정산 제약은 유지한다. 기존 G1 코드는 실제 선수 신원 및 바인딩 준비를 검증한 FM Bridge 연구로 보존한다.

| 구성 | 책임 | 경계 |
|---|---|---|
| Save Data Provider | 명시적으로 선택한 외부 세이브의 읽기, 검증된 필드 매핑, 시즌·스테이지·재적 범위 및 실제 분 정규화, 비교군 열거 | fmsave 어댑터를 후보로 둔다. 제품 어댑터 설치·호출은 이번 범위 밖이다. |
| Core | 정규화 계약 검증, 동일 스코프 비교군·Full/Lite/유예, P/F·등급, 결정론적 PA 시나리오 | CLR 표준 라이브러리만 참조한다. 게임 참조, 경로, 외부 판독기 및 저장·쓰기 API에 의존하지 않는다. |
| FM Bridge | 승인 빌드·게임 세션 검증, 실제 반환 UID·생년월일과 예상 CA/PA 재대조, 향후 승인된 절대 목표 PA 적용과 확인 | 이번에는 기존 G1 진단 유지. 외부 파일에서 읽었다는 사실로 활성 세이브 출처를 확정하지 않는다. |
| Settlement | 영속 장부·중복 방지, 입력 fingerprint, immutable 변경 계획 및 분기·복구 | 11의 검증과 승인 이후 별도 구현. Core 후보값과 영속 계획은 별도 계약이다. |
| UI | 미리보기·승인·상태 표시, CA/PA 노출 제약 | 후순위다. |

병행 Work 실험 보고에서는 fmsave 0.18.0으로 실제 신원·CA·PA·프로의식, 출전 분·평점·공격/패스/드리블/수비/공중볼 지표를 읽었다. 현재 시즌과 이적 전 구단 이력을 결합할 가능성, 시즌 갱신 전후 498 선수·팀 행의 27개 지표 유지, 리그 투 기대 선발 12,144회 중 신원 연결 11,888회 및 미연결 256회가 보고됐다. 정규 리그와 플레이오프의 선발 범위 분리 증거가 있으나 모집단·대표 포지션·개별 수치 정확성은 여전히 검증 중이다. 이 수치를 Core 픽스처나 생산 승인으로 사용하지 않았다.

### 전달 형식과 버전

구현된 최소 전달 형태는 UTF-8 JSON 객체, Schema=potentialproject.evaluation/1이다. 파일을 여러 번 읽는 대신 평가 대상 한 명과 같은 포지션의 독립 비교군을 묶어 넘긴다. JSON 필드명은 Core DTO의 PascalCase이고, 날짜는 ISO 8601 날짜, Position·MetricUnit 열거형은 현재 .NET JSON 기본값인 정수다. Position의 순서는 GK, CB, FB_WB, DM, CM, AMC, WG, ST이며 MetricUnit은 Total, Ratio, Rating 순이다. 변경 시 기존 의미를 유지하거나 새 스키마 버전을 발행한다. 정책 판본 r3-preview/1 및 r3-pa-preview/1, 난수 판본 potentialproject.rng/1, 공급자/판독기 버전과 필드 매핑 버전은 각각 독립 기록한다.

| 10 계약 개념 | 구현된 전달 경계 |
|---|---|
| 시즌/스테이지 | Scope의 Competition·Season·RegularStages는 검증 후 정규화한 문자열 키. 공급자는 스테이지 집합을 정렬·정규화하고 동일 대회 인스턴스/종료 시즌인지 입증한다. 대상과 비교군 키가 같아야 한다. |
| 선수·재적·포지션 | Player.Uid와 BirthDate, Minutes/AvailableMinutes, SameLeagueAfterWindow, Position, Evidence. 첫 창 이후 연속 재적과 단일 실제 포지션 검증이 필요하다. 팀별 재적과 조인 원증거는 Provider에 보존한다. |
| 원시 지표 | Metrics에 숫자 원본 합계나 실제 분자·분모를 전달한다. Total은 선수 실제 분으로 /90, Ratio는 기회 수, Rating은 평점합/rated 건수다. 필드 생략 또는 null은 미수집, 검증된 값 0은 관측 0이다. |
| 모집단 | Cohort는 대상 외 독립 열거 표본, CohortComplete는 검증 지표다. Core는 중복 UID, 스코프, 분 조건, 공통 지표 가용성을 확인하되 열거 자체의 완전성을 독립적으로 증명하지 않는다. |
| 출처 | Evidence에 공급자 버전·원본 SHA-256·필드맵 버전·검증 상태를 둔다. 실제 공급자는 슬롯, 파일/빌드, 행 범위·재적·중복, 단위·필드별 증거·누락 사유, 조인과 모집단 대사를 별도 manifest로 보존해야 한다. |

synthetic_preview/synthetic와 evaluation_input/source_verified만 미리보기에 진입한다. 전송 플래그를 신뢰 앵커로 삼지 않으며 진단 스키마는 거부한다. 향후 실제 연결 전 manifest의 체크포인트와 추출물 해시, 스코프별 매핑과 비교군 근거를 승인된 공급자/검증기로 독립 확인해야 한다. 지금의 DTO는 최소 미리보기 형태이고 해당 manifest 검증기와 정산 장부는 미구현이다. 모든 평가 및 PA 출력의 SettlementAllowed는 false다.

### 검증 단계 재구성안

1. G1-A/B/C의 기존 상태를 유지한다. 파일 판독 검증은 읽기 증거로, 경기 UI 신원 대조는 Bridge 증거로 보존한다.
2. 사용자 승인 후 Provider의 종료 시즌·정규 스테이지·필드·이적 합산 검증과 무결성 있는 manifest를 별도로 시험한다. 미연결 256회의 원인, 중복과 분모를 대사하고 대표 포지션 정책을 검증한다.
3. G1-C 기준에 필요한 출처와 동일 선수·시즌의 통합 정확성을 입증한다. 전체 리그 수집 G2는 G1-C 승인 이후다. Core의 합성 검사 통과는 어떤 실측 관문도 대신하지 않는다.
4. G3에서는 승인된 정책 및 독립 검증된 데이터로 Core를 대조한다. G4는 고정 표본과 다년 시뮬레이션으로 분포 및 기대값을 확인한다. G5에서는 별도 승인으로 Bridge·Settlement의 브랜치 확인, 복구·멱등성, 절대값 적용, 저장 재로드를 검증한다. G6에서 운영·UI·배포를 다룬다.
