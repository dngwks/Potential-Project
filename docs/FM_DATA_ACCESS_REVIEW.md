# 기존 FM 모드 기반 데이터 접근 재검토

2026-12-07 KST. 대상은 FM27 27.1.1 / Steam 26797085 / 설치 관리 인터롭, Potential Project e66e777이다. Work의 공개 조사, 로컬 조사 및 P0/P1 원시 진단을 비교하고 설치 DLL의 관리 IL을 Mono.Cecil로 재확인했다. DLL을 실행하거나 네이티브 본체를 분석하지 않았다. 아래 IL 위치는 조사한 설치 DLL의 메서드 내부 오프셋이다. 버전은 로더 표시 기준이며 CLR AssemblyVersion과 다를 수 있다. [기존 출처·빌드·공개 자료](FM_TECHNICAL_REFERENCE.md)

## 결론

**공급자 계층을 재설계하고 나머지 읽기 전용 기반은 유지한다.** 시도할 첫 양성 대조는 Player Stats의 경기 UI 공급 흐름이다. 같은 FMMatchUIComponent에서 바인딩과 이미 준비된 MatchPlayerReference를 함께 가져와, 한 명의 신원부터 확인한다. 전역 문자열 경로, 직접 UID 조회, 전체 리그 수집을 여기에 결합하면 다시 실패 원인을 분리하기 어려워진다.

P0는 자체 노드에서 실제 DynamicNumber를 읽고 정밀도를 보존했다. P1은 다른 실험이었다. GameStateCache.m_bindings에서 전역 team.Players를 Bind했으며 키는 유효했지만 최초 조회와 대기 6프레임의 조회가 모두 관리 null이었다. IList 확인, 숫자 행 세그먼트, 선수 신원, 이전 및 숫자 UID 비교는 미실행이다. 유효 키는 값 노출을 입증하지 않는다. P1 결과만으로 잘못된 경로, 공급자 부재, UI 문맥 차이, 준비 타이밍의 상대 기여를 판별할 수 없다. [실측](G1_RESULT.md)

확정된 설계 차이는 **소유자와 바인딩 인스턴스, 게임이 발급한 참조의 획득 방식**이다. 앞선 계획은 비경기·프로필 미열람이라는 제품 문맥을 처음부터 실험 조건에 넣었다. 그 결과 경기 화면 선례를 충분히 알고도 같은 조건의 양성 대조를 건너뛰고, 일반 선수단에서 보일 법한 전역 경로와 미검증 숫자 인덱스를 먼저 선택했다. 이 순서는 자동 수집의 가능성을 바로 시험할 수 있었지만, 수집 단계마다 신규 가정을 추가했다. 동일 경로의 대기 연장이나 새 경로 추측보다 이미 확인한 객체 공급 흐름을 먼저 재현하는 편이 비용이 낮다.

## 설치 모드의 실제 호출 흐름

### Player Stats 0.5.19 · FM27.PlayerStats.dll

- **진입과 공급.** Plugin.Load가 패치를 등록한다(IL 0230). 경기 UI 보조 모듈의 EventStrip 생성자가 CompetitionStatsProbe를 만들고(0154), EventStrip.Prepare가 Step을 호출한다(00a2). 프로브 생성자는 해당 FMMatchUIComponent의 m_bindingSubsystem을 취한다(0037). Step → Advance(Single)에서 동일 UI의 m_players를 읽는다(0042/0052). 반환 시그니처는 Dictionary<Int64, MatchPlayerReference>다. 일반 선수단 화면이나 GameStateCache 명단을 먼저 탐색하는 흐름이 아니다.
- **선수 신원.** Advance는 사전의 기존 값을 BindingScope.Reference<MatchPlayerReference>로 자체 루트에 게시한다(00c3). 이 메서드는 TypedValue.Create<T> → Set을 수행한다(0003/0008). Advance의 .Person. 경로(019d), Club.UniqueId(01b1), UniqueId(0200)는 사전 키와 실제 사람 UID를 분리하는 근거다. 이름이나 사전 키만으로 동일 선수를 판정할 근거는 없다. 이 프로브의 생년월일 판독 성공은 미확인이다.
- **통계.** .Person을 읽고(024e) 같은 범위에서 .SeasonStatsList → Read → List를 호출한다(0378–0387). 행을 자체 범위에 Set하며(0476), 정적 필드 목록에 Competition.UniqueId, Appearances, Goals, Assists가 있다(.cctor 007f–0097). 복합 선택 대회 목록은 별도의 분기이므로 단일 대회 행과 섞지 않는다. 별도 기록 흐름은 RecordCues.Run → ClubRecordsReader.Step → QueuePlayers → Advance이며, CareerStatsPerSeasonLeagueOnly와 일반 CareerStatsPerSeason을 구분한다. 일부 legend 분기는 다른 표본이다.
- **변환·수명.** 기존 로컬 IL 조사에서 AsString·텍스트 정리 및 정수 파싱, Get→IList, GameDate 변환을 확인했다. Step은 준비 및 종료 상태를 확인하고 작업을 나눈다. EventStrip.Dispose는 프로브를 해제하며(0161), BindingScope.Dispose의 003c/0076은 Unbind와 Remove다. ClubRecordsReader.Minutes라는 텍스트 변환기의 존재는 시즌 행의 원시 실제 분 추출을 입증하지 않는다.

### PreMatchBroadcast 0.9.13 · FM27.PreMatchBroadcast.dll

- **진입과 문맥.** Plugin.Load → Harmony 등록(02ce), MatchUiInitialisePatch.Postfix → Plugin.MatchUiInitialise(FMMatchUIComponent, MatchSetup)(000d). 초기화(0125)와 BroadcastData 생성자(00d2) 모두 경기 UI 바인딩을 받는다. BroadcastData.Owns/Rebind는 UI·바인딩 변화를 다룬다. Sample과 LoadingProbe가 준비 구간을 관찰한다.
- **공급·변환.** BroadcastData.Tick에서 경기의 인간 팀 문맥을 준비하고 PrepareRoster를 호출한다(052f). PrepareRoster는 경기 팀의 SquadPlayers 계열 값을 Read→IList로 처리(001d/0022)하고 기존 TypedValue 또는 객체를 넘긴다. 별도 분기는 m_players(00be–00df) → Reference<MatchPlayerReference>(0130) → .Person(013d)이다. 다른 경기 양팀 목록 역시 경기 문맥에 한정된다.
- **신원·통계.** PlayerReader.Tick은 person.UniqueId(001a), person.Team.UniqueId(0032), Name(006d)을 읽고 UInt32 파싱을 사용한다. 로컬 기록에 IsNull→AsString→표시 정리, GameDate→DateTime.Ticks 변환이 있다. CaptureSeason은 person.SeasonStatsList → IList(0006–0010), 행 게시(018e), Competition.UniqueId·Goals·Assists·Appearances 대조로 이어진다. CaptureLastSeason과 CaptureOtherClub은 일반 커리어 목록, CaptureAssistHistory는 리그 한정 이력을 읽는다. 어느 것도 철저한 대회별 원시 분 또는 전체 모집단을 입증하지 않는다.
- **정리.** BroadcastData.Dispose가 하위 리더를 해제한다. BindingScope.Dispose → BindingReleaser.Enqueue(0011), Plugin.Sample → Step(01cf), Detach/Unload → Flush로 이어진다. 분산 정리의 선례로 참고할 수 있으나 UI 유지나 시간 흐름을 제어하는 연출 코드까지 가져올 이유는 없다.

### MatchLeaders / Match Portraits 0.11.6 · FM27.MatchLeaders.dll

- Plugin.Load는 경기에 연결되는 패치를 등록한다(0113). MatchSession 생성자가 경기 UI의 m_bindingSubsystem을 각 데이터 리더에 전달한다(017c–019c). MatchSession.Poll → SeasonTallyData.Poll(02b4)에서 m_players(0063)를 확인하며, Start(Int32, Single)는 이미 확보된 참조를 사용한다. Start의 Reference<MatchPlayerReference>(0086) → p.Person.SeasonStatsList(0091)는 임의의 숫자 UID로 엔진 객체를 생성하는 흐름과 다르다.
- SeasonTallyData.Step은 목록을 확인하고(0038–0052) 행을 다시 게시(00e2), Competition.UniqueId와 Goals·Assists·Appearances(0183, 021d–0246)를 읽는다. 공식 경기 구분과 클럽·대표팀 집계도 있어 전체 합계와 개별 행을 섞으면 안 된다. CheckStage의 일반 커리어 목록과 SeasonRecordData의 리그 한정 목록을 구별한다. 로컬 조사에 표시 문자열, 숫자 및 GameDate 변환 선례가 있다. 경기 세션이 소유한 자료로 범위를 좁히며, MatchSession.Dispose의 하위 정리와 BindingScope의 Unbind/Remove를 확인했다.

### Dynamic PA 1.2.10 · DynamicPA.dll

- DynamicPAUi.Update 및 MaybeObserve/MaybeTrack에서 Native.ReadAll 호출을 확인했다(Update 01a4/0307, MaybeObserve 00f8, MaybeTrack 0046). 호출 의존 조건은 설정과 내부 상태에 달려 있으며 비활성 설치 환경에서 실행으로 확인하지 않았다. Native.ReadAll → ReadPlayer(0129) → LivePlayer 스냅샷 경로를 사용한다. 이는 게임 주소·배치에 의존하는 별도 원천이며 SI.Bindable/TypedValue 과정이 없다.
- SeasonTracker.Record → TryRow(00bf)와 기존 조사에서 UID·생년월일 키, 구단 시즌 누계·평점 합 및 표본 수를 확인했다. 시작·종료 날짜와 목록 경계 대조는 스냅샷 수명 검증 선례다. 이 구단 누계를 정확한 대회·스테이지·실제 분으로 승인할 수 없다. 네이티브 레이아웃, 쓰기, 정산 경로는 현재 PoC의 관리 공급자 재현 대상으로 선정하지 않는다.

### Eleven Form · ELEVENFORM.Collector.dll / ELEVENFORM.Apply.dll 2.2.16.0

- Collector의 LiveReader.Find는 Unity 객체 검색으로 Match, MatchCharacter, Ball 및 시뮬레이션 계열을 확보한다. LiveReader.Update는 진행 틱을 기반으로 LiveRecorder.IngestSub/Events(0177/01ac), SaveAtFullTime(020c/0425)을 호출한다. 빌드별 CheckBuild에는 별도 네이티브 캡처 경로 연결(029c)이 있다. 관측 및 경기 종료 시점의 아카이브 흐름이며, 관리 바인딩으로 커리어 UID·생년월일·시즌 행을 해석하는 선례는 확보하지 못했다. 별도 저장과 LocalApi 해제는 확인했고 전체 캡처 해제 계약은 미확인이다.
- Apply Bridge는 GameInteropSubsystem의 요청·변경 페이로드에서 InteropReference와 TypedValue를 다룬다. OnSend/OnOpen/OnSetData와 Typed의 런타임 타입 분기, 일부 CreateCopyFrom, DynamicNumber.Set → CreateValueType의 입력 생성 선례는 이전 로컬 IL 검토에서 확인했다. 선수 통계 읽기 공급자 또는 원시 숫자 추출 검증으로 간주할 수 없다.

위 관측은 설치본의 코드에서 확인한 **호출 구조**다. 실제 실행 증거는 프로젝트 P0/P1 및 이미 보존된 자료에 한정한다. 기존 모드의 표시 결과·설명은 호출 대상과 출력 의미를 증명하는 별도 재현으로 셈하지 않는다. UI 초기화 완료 시점, 사전 노출 시점, 같은 경기의 생년월일 접근, FM27 대상 빌드의 모든 필드 지원을 새로 실측하지 않았다.

## 선택지와 재사용

| 방식 | 실현 가능성·비용 | 위험 및 제품 적합성 |
|---|---|---|
| A. 현재 공급자를 보완 | 디코더와 가드는 활용 가능. 전역 경로 탐색은 작성 비용은 작고 반복 검증 비용은 큼 | 근거 없이 전역 명단을 전제하면 원인 분리가 약하다. 일반 화면 공급의 구체적 선례 확보 이후 재검토 |
| B. 경기 UI 구조를 기준으로 재설계 | 동일 빌드 설치본 세 개에서 관측된 관리 호출을 대조 가능. 한 선수 실험은 중간 비용 | 경기·세션 문맥에 묶이고 제품 전체 모집단을 보장하지 않음. 가장 직접적인 기술 대조. 공급자와 읽기 계약을 분리하면 후속 화면 독립 공급자로 교체 가능 |
| C. 공개 코드·API 재사용 | 해당 기능을 그대로 제공할 때 가장 저렴. 공개 API 소비 또는 독립 도구 사용을 먼저 검토 | 공개 및 MIT 표시만으로 대상 빌드·필드·자산의 재배포까지 허용되는 것은 아님. FMMatchLens의 경기 수집·아카이브가 장점이며 대상 시즌/커리어 행은 확인 필요 |
| D. 런타임과 파일 판독 결합 | UID·생년월일·스코프와 파일 해시로 자료를 대조할 수 있음. 조인·버전·오류 모델 비용 추가 | 독립 대조와 모집단 조사에 유리. 파일 시점과 활성 월드가 다를 수 있다. 각 원천의 누락·행 의미를 보존하고 불일치를 자동 병합하지 않음 |
| E. 기존 모드 제작자와 명시적 소비 계약 | 소스 이전 없이 승인된 내보내기/API를 사용할 수 있다면 장기 비용 절감 | 해당 버전에서 안정적인 UID·행 스코프 제공과 사용권을 확인해야 함. 화면에 표시되는 값만으로 호출 계약을 가정하지 않음 |

설치된 다섯 모드의 해당 DLL을 복제·배포할 권한이나 대상 기능에 사용할 허가된 공개 소스는 조사 범위에서 확인하지 못했다. 메서드 흐름은 설계 근거로 사용한다. 공개 FMMatchLens 저장소는 MIT를 표시하고 v0.9.0 릴리스는 FM27 패키지와 경기 수집을 설명한다. 저장소 기본 문서의 요구 환경은 FM26으로 남은 구간이 있어 릴리스별 호환성 확인이 필요하다. 태그 라이선스는 기존 Work 근거가 있으며 이번에 해당 태그 원문을 독립 재열람하지 못했다. 채택 시 고정 태그 라이선스·의존성 고지·자산 권리를 다시 확인한다. [공개 저장소](https://github.com/osnsyc/FMMatchLens) · [버전별 릴리스](https://github.com/osnsyc/FMMatchLens/releases)

fmsave는 MIT 라이선스와 파일 판독 공개 코드가 확인됐다. 문서는 FM27 27.1.1+2511875의 특정 데이터베이스 스키마 및 필드에 한해 확인된 결과를 명시한다. 이 저장 포맷 식별자와 Steam 빌드 26797085의 대응은 검증해야 한다. 목표 세이브 파일에서 시즌/커리어 필드와 실제 분·모집단의 지원을 실측한 근거가 없으므로 즉시 정산 원천으로 채택할 수 없다. 별도 승인 후 라이브러리 소비와 검증 자료로 우선 평가한다. [라이선스](https://github.com/rhiever/fmsave/blob/main/LICENSE) · [공개 판독 코드](https://github.com/rhiever/fmsave/blob/main/src/fmsave/_save.py) · [FM27 필드 검증](https://rhiever.github.io/fmsave/guides/trust.html)

## 제약 재분류

| 제약 | 권고 |
|---|---|
| 원본 보호, 검증 빌드, 세이브 출처 표기, 쓰기·저장 금지, 월드·문맥 연속성, 해제, 수동 승인 | 데이터 무결성 조건. 그대로 유지 |
| 경기 진입 제한, 화면 및 프로필 독립성 | 제품의 자동 수집 목표와 기술 실험 조건을 분리한다. 별도 승인된 안전한 복제 문맥에서 경기 화면만 먼저 허용할 수 있다. 우선 실험에는 선수 프로필이 필요하지 않다. 날짜 진행/경기 시작이 필요한 환경은 따로 승인받는다 |
| 새로운 이벤트 구독 | 현 승인에서는 유지. 먼저 수동 트리거와 읽기 전용 관찰로 같은 경기 UI 객체를 특정할 수 있는지 확인한다. 폴링이 원본 생명주기를 재현하지 못할 때만 관리 구독의 API, 해제 및 실패 조건을 증명하고 별도 제안한다 |
| 자체 바인딩 문맥 중심 | 수정. **경기 UI 소유 Bindings에서 FM 참조를 얻고 같은 인스턴스의 PoC 전용 상대 루트에 게시**하는 선례를 따른다. 루트 소유 분리는 안전장치로 유지한다 |
| 숫자 UID 직접 접근 | 제품 요구와 초기 관문에서 제외한다. 실제 반환 UID 확인은 유지하며 숫자 생성은 비교 실험으로만 존치한다 |
| 대기 및 실행 예산 | 안전한 상한 유지. 경기 UI의 준비 시점과 실제 작업 비용을 분리해 계측한다. 신호와 무관하게 프레임 수만 늘리는 변경은 근거가 부족하다 |

## 다음 실험 및 판단 기준

1. **경기 UI에서 한 선수 신원.** 우선 설계는 기존 코드의 Hook을 옮기지 않고, 승인된 경기 장면에서 동일 FMMatchUIComponent를 유일하게 식별할 수 있는지 관리 관찰로 확인하는 것이다. 이 최초 객체 획득은 설치 모드의 초기화 인자와 동일한 효과를 검증해야 하는 가설이다. 사용자는 승인된 복제 문맥을 열고 사전에 정한 참가자가 있는 경기 UI에서 대기한다. 가능한 경우 경기 전 로딩·라인업 또는 이미 존재하는 경기 화면을 사용하고, 적절한 화면에 날짜 진행 없이 진입할 수 없다면 실행하지 않는다. 참가자와 별도로 확인한 UID·생년월일을 승인받은 후 한 번 실행한다. 단일 UI, 대응 바인딩, 읽기 가능한 m_players, FM 제공 값, 자체 상대 루트의 .Person.UniqueId 순서로 계측한다. .Person 참조와 생년월일을 각각 읽어 기준과 맞으면 신원 성공이다. UI 중복·널·사전 미준비·참조 게시·UID/생년월일의 실패를 각각 분리한다. 생년월일 키는 이 경기 화면에 아직 입증되지 않았으므로 UID만 성공하면 부분 성과로 남긴다. 치그와다가 해당 경기 사전에 있다는 가정은 하지 않는다.
2. **같은 참조의 시즌 기본 통계.** 신원·정리 검증 이후 별도 승인 범위에서 동일 경기 공급자로 SeasonStatsList를 읽는다. 한 행을 소유 루트에 게시하고 독립 대조 가능한 대회·시즌·구단·스테이지를 확정한 다음 출전·득점·도움을 FM과 비교한다. Player Stats 및 MatchLeaders의 행 게시 선례를 우선한다. 목록 가용성과 정확한 스코프 매핑을 별도 성과로 기록한다. 일치 행이 없거나 여러 개라면 임의 선택하지 않는다.
3. **실제 분과 고급 지표.** 기본 행의 정확성을 확인한 다음 동일 행에서 정적 근거가 있는 필드만 대조한다. 경기 시계·교체·역산·구단 누계는 시즌 대회 행의 원시 출전 분으로 채택하지 않는다. 필드의 단위·범위·실제 0·결측을 분리하고 UI 또는 승인된 독립 자료와 비교한다.
4. **의존성 축소.** 성공한 참조·필드 읽기 계약을 고정하고 공급자만 교체해 일반 월드의 공급 원천을 비교한다. 화면 없이 접근 가능한 후보는 설치 구현의 실제 호출이나 독립 자료를 근거로 선정한다. 화면이 필요한 공급자의 결과는 계속 진단용이다.
5. **리그 확장.** 등록 명단, 실제 시즌 출전자, 외부 파일 행의 차집합을 검증한다. 이적·임대·방출·복수 구단과 스테이지를 다루고 커버리지와 프레임 비용, 해제 비용을 계측한다. G1-C 통과 및 별도 승인 이후 G2에서 진행한다.

동일 경기 UI의 m_bindingSubsystem과 m_players는 공통점이며, **두 속성의 존재만으로 동일 조건 재현이 완료된 것은 아니다.** 로딩 단계, 동일 객체 확인, 실제 참가자 범위, 초기화 콜백에 전달된 MatchSetup 필요성, 기존 모드와 동시에 붙었을 때의 수명은 다음 실험의 변수다. 어느 단계에서라도 예상 밖 예외, 불안정, 문맥 변화, 신원 불일치 또는 정리 실패가 발생하면 중단하며 자동 우회하지 않는다. 경기 UI 실험은 E3 또는 제품 자동 수집 증거로 승격하지 않는다.

## G1–G6 영향

- **G1**은 빌드·월드 가드, 타입 변환, 진단 경계, 증거 보존을 유지한다. 공급자 어댑터와 신원·통계 읽기를 독립 검증한다. 경기 대조는 G1-B의 기술 성과이고 E3·G1-C를 대체하지 않는다.
- **G2**는 화면 독립 공급, 정확한 전체 모집단 정의, 스코프와 누락·중복 입증이 필요하다. 경기 참가자 사전은 모집단의 일부다.
- **G3·G4**의 순수 평가 및 밸런스는 기존 계약과 합성 데이터로 분리할 수 있다. 이 검토는 수치 정책이나 일정 변경을 승인하지 않는다.
- **G5**의 CA·PA 쓰기와 지속성은 데이터 읽기 검증과 별도 관문이며 별도 승인과 복구 검증이 필요하다.
- **G6**에서 공급자 버전, 라이선스, 지원 빌드, 모드 공존, 실패 시 비활성화 및 성능을 확인한다. 자료의 출처 품질을 평가 엔진에 전달하되 기술 진단 데이터를 입력으로 사용하지 않는다.

이번 검토에서 코드를 수정하거나 실행하지 않았다. 다음 변경은 경기 화면 대조에 필요한 조작·일정·공급자 수명과 보호 조건을 확정한 뒤 별도 승인을 받는다.
