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
