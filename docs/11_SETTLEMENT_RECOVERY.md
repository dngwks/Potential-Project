# 11 정산 원자성 및 세이브 복구 — r3 보완
정산 쓰기 단계(G5) 전에 검증해야 할 안전한 구현 기본안. 아직 FM의 save lineage 식별·저장 완료 확인을 실측하지 않았으므로 쓰기 가능한 DLL을 만들거나 자동 적용하지 않는다. 실제 복제 세이브 검증 및 사용자 승인 필요.

G1-A의 런타임 세대와 G1-C의 통제된 시험 출처는 시험 실행의 증거다. 프로세스 종료 후에도 유효한 커리어·분기·체크포인트 식별 및 저장 증거는 독립적으로 검증해야 한다. 진단 산출물을 장부 또는 적용 입력으로 받아들이지 않는다. [12 G1-A/B/C 설계](12_G1_VALIDATION_DESIGN.md)

## 기본 단위
- immutable plan_id: career_id, branch checkpoint evidence, annual slot, target season, policy version, evaluation input hash, player key, expected CA/PA, target PA, draws, baseline 및 streak/누적 전후. 계획 작성 후 durable store에 기록.
- 같은 커리어·선수·연간 슬롯의 base/streak/softcap 난수는 분기와 무관하게 고정한다. 데이터 및 정책 변경은 그대로 결과가 동일하다는 뜻이 아니다. 안전한 재계획 정책 필요 시 별도 승인; 난수 재추첨 없음.
- write intent를 선수별로 먼저 영속화하고, 실행 직전에 UID·생년월일·build·branch·date·expected CA/PA·계획 fingerprint 재검증. target은 확정된 절대값이며 현재값에 delta를 더하는 재시도 금지.
- readback_verified는 메모리에서 값 확인, save_verified는 저장된 게임을 다시 불러와 일관성 증명. 별개의 상태. FM 저장을 자동 호출/덮어쓰기 금지.
- settlement ledger와 season/12개월 guard는 검증된 현재 세이브 분기의 유효 상태에 한해 해석. 같은 계획 복구는 새 정산이 아님. streak·누적·정산일 변경은 동일 plan_id에 멱등적으로 기록. old branch journal 삭제/덮어쓰기 금지.
- before=target(유지)에는 쓰기 없음. 유효 정산의 유지 결정은 ledger에 기록; 단순 PA 동일성은 적용 증거가 아니므로 분기와 정산 기록을 확인한다.

## 상태 판정표
모든 행은 쓰기 차단으로 시작한다. 아래의 '재검증 후 복구'는 자동 적용 승인이 아니라 동일 계획을 재사용할 수 있는 조건이다. 현재 PA 하나만으로 분기/외부 변경을 판정하지 않는다.

| 현재 게임 상태 | 장부 상태 / 증거 | 다음 동작 |
|---|---|---|
| before | planned/verified, intent 없음, 원본 checkpoint 및 평가 입력 일치 | 동일 immutable plan 재검증 가능; 승인 후 절대 target write. 추첨 금지 |
| before | applying/intent 있음, 같은 적용 전 또는 저장 전 checkpoint임을 증명 | 실제 변경 미보존으로 판정 후보; 동일 계획 재검증 및 승인 후 복구 |
| target (before와 다름) | applying/applied/readback_verified, 동일 분기·plan intent·checkpoint 및 다른 필드가 일치 | 이미 반영된 것으로 검증; 재쓰기·재추첨 없음. journal reconciliation. 저장 완료 여부는 별도 |
| before | 외부 장부 applied/readback_verified/save_verified, 적용 이전 세이브를 불러왔음이 입증되고 평가 입력 및 before CA/PA 일치 | 이전 분기의 적용 기록을 보존. 현재 분기에서는 동일 절대 target 계획 복구 후보. 승인 전 쓰기 금지; 누적/연속/12개월 기록은 plan 기준 멱등 유지 |
| target | save_verified, 같은 저장 분기임이 입증 | 완료. 추가 변경 없음 |
| before=target | 유지 정산 intent/유효 ledger, 분기 일치 | PA 쓰기 없이 기존 유지 정산 유지. 누적/streak/12개월 업데이트 중복 금지 |
| before=target | 유지 정산의 적용 이전 checkpoint로 롤백 증명 | 동일 유지 결정 및 이력 재연결만, 새 난수/쓰기 없음. 분기 및 입력 검증 필요 |
| 배치 일부 before, 일부 target | 각 선수의 동일 identity/plan/intent 및 checkpoint 검증 가능 | 전체 배치 쓰기 정지·대조; 반영된 target은 건너뛰고 before 대상만 기존 계획으로 복구 가능(승인 후). 한 명이라도 불명/충돌 시 자동 복구 금지 |
| before/target 모두 아님, 혹은 target이나 의도/분기 증거 불충분 | 외부 편집 가능성, stale 계획, 새 분기, 참조 변경 등 | needs_recovery; 쓰기 중지 및 원인 보고. 값 강제 덮어쓰기·자동 원복 금지 |
| 새 분기/변경된 평가 입력/CA/정책 | 동일 날짜일 수도 있음, plan fingerprint 불일치 | 기존 계획 그대로 적용 금지. 별도 분기 기록 및 판단 승인; 기존 난수 고정, 자동 새 정산 금지 |
| 지원하지 않는 빌드, 게임 날짜/저장 식별/UID 불확실, 장부 훼손·누락 | 어느 상태든 | needs_recovery, 쓰기 금지. 자동 초기 등록이나 새로운 추첨으로 우회 금지 |

배치 복구 시 전원 before 또는 target 상태의 의미는 그 선수의 개별 의도와 분기 증거를 포함한다. PA가 target과 숫자만 같다고 이미 반영으로 간주하지 않는다. rollback으로 복구하는 경우에도 유효한 이전 분기와 현재 분기의 sidecar를 분리해서 해당 분기의 baseline, streak, 최근 정산일을 복원하고 동일 plan의 delta/이력을 두 번 더하지 않는다. 실제 checkpoint/lineage의 강한 식별 방법이 없으면 복구는 지원하지 않고 쓰기 기능 자체를 잠그는 보수적 동작이 기본.

## 실측 및 테스트
- synthetic store: 계획 직전/intent 직후/쓰기 직후/readback 직후/장부 완료 직후/게임 저장 직후 각 종료를 주입하고 상태표를 검증.
- 배치 일부 실패, 값 mismatch, 동일 UID 다른 dob, CA 변경, 다른 날짜/같은 날짜 다른 분기, 외부 에디터, 동일 revision 재로드, 유지 계획, ledger 유실·손상.
- 기존 계획·난수 재사용 여부, target readback, 비대상 변경 없음, 누적과 지속성/12개월 정산일 중복 반영 없음, 분기 기록 보존을 확인.
- 사용자 승인 후 복제 세이브에서 실제로 저장·완전 종료·재로드, 적용 전 세이브의 롤백, 배치 일부 실패 안전성 검증. 사용자에게 증거 부족 시 재적용을 권장하지 않는다.
- 남은 결정: lineage 식별 방법, 상태 기록의 atomic persistence, 실제 FM 저장 완료 증명, 변경 입력 분기 재계획/승인 정책. G5 통과 전 프로덕션 쓰기 비활성.
