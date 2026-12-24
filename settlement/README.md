# 합성 정산 장부

G5 전 오프라인 모의 검증 대상이다. Python 표준 라이브러리 SQLite에 의존하고 FM 접근 또는 PA 쓰기 함수는 제공하지 않는다. journal.py는 potentialproject.settlement.synthetic-plan/1만 수용한다. 저장 분기, 계획 ID, 대상 시즌 및 슬롯, 값과 입력 지문, 세 가지 난수, 정산 전후 이력을 불변 계획에 보존한다.

쓰기 의도(write intent)와 적용값 재확인(readback)을 검증한 뒤 합성 저장·재로드 증거와 이력 기록(projection)을 동일 SQLite 트랜잭션에 기록한다. 동일 계획을 재처리해도 이력을 다시 누적하지 않는다. 선수 UID는 선행 0 없는 ASCII 십진수만 수용하며 조회용 식별 열과 계획 본문 및 지문을 전체 장부에서 대조한다. 비정규 키, 불일치, 고아 기록이 있으면 장부 전체에서 새로운 진행을 차단하고 복구 검토 대상으로 유지한다. 새 계획은 등록 트랜잭션에서 직전 완료 이력과 비교해 이력이 불일치하면 저장하지 않는다. 분기를 변경하거나 원값으로 복구한 경우 자동 적용하지 않고 검토용 동일 계획 후보만 반환한다. 실제 분기 계보와 저장 완료 증거는 독립적으로 검증해야 한다.

반복 검증은 python -B -m unittest discover -s settlement -v를 실행한다. 기존 R3/E0 계산·확률표에 연결할 실제 장부 및 승인된 FM adapter는 별도 검증 대상이다. SettlementAllowed=false.
preview_adapter.py는 Core의 합성 hold/base/combined 미리보기 상태와 사용한 난수만 불변 장부 계획으로 전달한다. 사용하지 않은 난수는 null로 보존하며 사용자 정책을 새로 계산하지 않는다.
