# FM 기술 레퍼런스

## 범위와 증거

2026-12-07 KST 통합. 두 조사 보고서의 기준은 구현 `447f852`, 실측 기록 `42ddc01`이다. 대상은 Windows Steam FM27 27.1.1, Steam 빌드 26797085, 인터롭 지문 `847d56bc0ac698901973d42a1fd35934`이다. 로컬 시작 로그는 Unity 6000.3.18f1, BepInEx 6.0.0-be.793 및 .NET 6.0.7을 기록했다. 인터롭 해시와 실행 빌드 검사는 [BuildGuard](../poc/BuildGuard.cs)에 고정한다.

| 출처 | 사용 범위 | 증거 수준 |
|---|---|---|
| `LOCAL_FM_TECHNICAL_RESEARCH.md`, 2026-12-07, 프로젝트 로컬 조사 | 생성 관리 인터롭 메타데이터, 설치 모드의 관리 IL, 보존된 G1 JSON과 로더 로그 | 시그니처, 실제 관리 호출 선례, 기존 프로젝트 실측을 구분 |
| `FM_MODDING_TECHNICAL_RESEARCH.md`, 2026-12-07, Work 외부 조사 | SI 공식 자료, 공개 소스 및 저자 보고, 제공된 프로젝트 기록 및 로컬 분석 자료 | 공식 문서, 실제 공개 구현, 작성자 보고, 재사용된 로컬 관측을 구분 |
| [G1 실측 기록](G1_RESULT.md) | 대상 빌드에서 수집한 기존 G1 증거 | P0 구현 이전 1차 자료. 두 보고서가 공유한 기록은 하나의 실측으로 집계 |

기존 447f852 실험 0에서 확인한 것은 유효한 Set 키와 비어 있지 않은 `DataType=SI.Core.DynamicNumber` readback이다. 숫자 731의 반환 여부, 상대 Bind/Get, 음성 대조, `team.Players` 및 선수 참조는 해당 실험에서 확인하지 못했다. G1-A는 E2, G1-C는 미통과다.

## 기술 구조와 값 표현

FM 게임 모듈에서 노출한 참조·데이터가 컨텍스트별 바인딩을 통해 Unity UI에 투영된다. BepInEx는 플러그인의 CoreCLR 코드와 생성된 IL2CPP 래퍼를 연결한다. 컨텍스트가 확보돼도 DB 전체의 가시성은 별도로 검증한다. IL2CPP 등록 대상은 Unity 생명주기 메서드로 제한하고 진단 로직은 CLR에서 실행한다. [SI UI 설명](https://www.footballmanager.com/fm26/features/fm26s-reimagined-user-interface) · [Il2CppInterop Class Injection](https://github.com/BepInEx/Il2CppInterop/blob/master/Documentation/Class-Injection.md)

| 타입 및 어셈블리 | 정적 근거와 적용 |
|---|---|
| `SI.Core.TypedValue`, `NumericTypedValue` · SI.Core.dll | `DataType`, `IsNull`, `Get(): Il2CppSystem.Object`, `TryGet<T>(out T)`, `AsString(): String`. `NumericTypedValue : TypedValue<DynamicNumber>`, `TypedValue<T>.Value: T`. 선언 타입, 실제 래퍼, 객체 payload를 따로 기록한다. |
| `SI.Core.DynamicNumber` · SI.Core.dll | 명시적 레이아웃 값 타입. `Kind: NumberKind`는 SignedWhole, UnsignedWhole, FloatingPoint, Invalid를 구분한다. 64비트 signed, unsigned, double이 동일 영역을 공유한다. P0는 관리 API `GetLong(FloatToWholeConversion)`, `GetULong(FloatToWholeConversion)`, `GetDouble()`을 해당 태그에서만 호출한다. 생성 래퍼가 IL2CPP 본체로 위임하므로 변환 동작은 실측 대상이다. 초기화된 CLR 기본값을 결측 표지로 쓰지 않는다. |
| `Bindings` / `Bindings.Key` · SI.Bindable.dll | `Key.IsValid()`, `Bind`, `Get(ref Key)`, `Set`, `Unbind`, `Remove` 관리 표면. Bind의 값 전달은 동기·지연 가능성을 구분한다. 서비스의 값 게시 범위는 PoC 자체 루트로 제한한다. |
| `PersonReference`, `ReferenceID`, `TeamSquadReference` | 생성 가능한 참조와 FM이 문맥에 제공한 실제 해석 가능한 참조의 계약을 구분한다. `PersonReference(Int32)`는 현재 비교 공급자의 시그니처다. 원시 UID 후보 표현은 양의 UInt32를 별도로 다루며 실제 UID 도메인 상한은 미검증이다. |
| 날짜, 문자열, 리스트 | `GameDateFunctions.GetGameDate(TypedValue)` → `GameDate.ToDateTime(GameDate)` → `Ticks`의 모드 선례. `SI.Core.DateTime.Data1`의 단위를 추정하지 않는다. `Get()` → `TryCast<IList>`로 리스트를 조회한 선례가 있다. 요소·순서 교체를 길이 검사와 별도로 감지한다. 표시 포맷은 원시 저장 형식과 분리한다. |
| `SeasonStatsReference`, `SeasonStatsRowReference`, `CareerStatsReference`, `CareerStatsFullReference` | 시즌·경력 자료의 생성 관리 표면. `person.SeasonStatsList` 상대 경로의 모드 선례가 있으며, 각 행의 정확한 시즌·대회·구단·스테이지와 필드 단위는 이 프로젝트에서 실측해야 한다. |

`AsString()`은 불변 문화권으로 별도 파싱해 원시 반환값 및 대조값과 비교한다. 렌더링 정밀도, 지역화, 빈 문자열은 독립적으로 보고한다. JSON은 종류와 정확한 수치 문자열을 보존한다. 바인딩에서 반환된 값은 빌린 값으로 취급하며, 동일 콜백으로 Unbind 후 자체 루트를 제거한다. 게시값 래퍼는 제거까지 유지한다. 풀 및 Set/Remove의 실제 값 소유권은 추가 확인 대상이다.

## 선수 공급자와 통계

| 설치 모드 또는 공개 구현 | 확보한 근거 | 적용 한계 |
|---|---|---|
| PreMatchBroadcast 0.9.13, Player Stats 0.5.19, MatchLeaders 0.11.6 | 관리 IL에서 경기 UI의 참가자 참조 또는 명단, 상대 키, 목록과 표시 변환을 확인. `PlayerReader.CaptureSeason` 및 `CompetitionStatsProbe.Advance`의 시즌 목록 접근 선례 | 경기 문맥의 공급은 일반 GameWorld에서 `team.Players`를 읽을 수 있다는 증거와 별개다. 원시 실제 분이나 전체 시즌 모집단도 입증되지 않았다. |
| Elevenform Collector/Apply 2.2.16 계열 | Apply의 `Bridge.Value`와 계획 생성 코드에서 `DynamicNumber.Set(Int32/Int64)` 및 `CreateValueType<DynamicNumber>` 호출 | 입력 생성 선례. 원시 추출 경로의 성공, 높은 UID 범위, 통계 읽기를 입증하지 않는다. |
| Dynamic PA 1.2.10 | 관리 IL에서 소속 구단 중심의 누계 접근 선례 | 프로젝트의 PA 규칙이나 평가 공식은 독립적으로 유지한다. 저장 지속성 및 대상 빌드의 안전한 관리 setter는 별도 확인 대상이다. |
| Easy Training Talks 2.6.0 | `GameSubsystems.Get<EventSubsystem>()`, `Register<T>(Il2CppSystem.Object, Action<T>)` 호출 선례 | 게임 로드의 성공 이벤트 ID·payload, 파일 출처, 요청 상관관계, 해제 완료는 미확인이다. |
| FMMatchLens v0.9.0 및 fmsave | 전자는 캡처·저장·해제 수명주기 공개 구현. 후자는 `Save.player_season_stats`, `player_season_history`, `player_match_stats`가 서로 다른 판독 레이아웃을 사용 | fmsave의 `27.1.1+2511875`는 저장 포맷 빌드 표기다. 대상 Steam 빌드 및 개별 필드 지원을 별도 확인한다. [FMMatchLens 태그 소스](https://github.com/osnsyc/FMMatchLens/tree/v0.9.0) · [fmsave 판독 코드](https://github.com/rhiever/fmsave/blob/main/src/fmsave/_save.py) |

P1은 승인된 FM 공급 문맥에서 참조를 빌려 원위치 및 자체 루트 양쪽에서 반환 UID와 독립 구단 ID 또는 생년월일을 대조한다. 동일 선수의 숫자 UID 생성은 통제 비교로 유지한다. 화면 독립 공급은 전체 모집단의 누락·중복을 포함해 별도 입증한다. P2는 정확한 행을 먼저 고른 뒤 기본 수치, 원시 출전 분, 고급 지표, 과거 기록 순으로 대조한다. 분을 역산해 원시값으로 승격하지 않는다.

## 세이브, 독립 대조 및 성능

- 세이브 출처 확증에는 선택·요청·성공 완료·실제 파일과 새 월드 세대의 상관 증거가 필요하다. 현재 E2는 후보 신호 관찰이다. 날짜와 `DateCreated`는 보조값이다. EventSubsystem 연구는 현재 정적 후보이며 이 변경으로 구독을 추가하지 않는다.
- FM UI와 기존 기준 화면은 동일 세이브·날짜·스코프의 필드 대조에 사용한다. 별도 승인 이후 fmsave의 빌드 지원과 필드별 검증을 통과하면 시즌 행, 명단, 이력의 독립 대조를 검토할 수 있다. 파일 결과만으로 활성 월드의 출처를 확정할 수 없다. [fmsave 검증 문서](https://rhiever.github.io/fmsave/guides/trust.html)
- 전체 리그 수집은 시즌 등록 명단·경기 참가자·독립 파일 행의 차집합을 측정하고, 이적·임대·방출·복수 구단 및 스테이지를 다룬다. 관찰과 수집 비용, 프레임 간격, 해제 시간, P50/P95 및 실패율을 분리한다. 정량 상한이나 캐싱 정책은 프레임 비용 실측 이후에 결정한다.
- CA·PA는 공식 편집 UI 및 외부 도구의 선례가 있다. 관리 API의 정확한 읽기 키나 안전한 쓰기·저장 계약은 미확인이다. G1의 숫자 대조 및 독립 평가 엔진 경계는 유지한다. [SI 게임 내 에디터 설명](https://www.footballmanager.com/fm27/features/fm27-2d-match-engine-game-editor-and-deeper-world-upgrades)

## 라이선스와 배포

이 문서는 시그니처, 출처와 관측 결과를 요약한다. 제3자 구현 및 바이너리를 반입하지 않는다. Work 조사 기준 fmsave, FMMatchLens v0.9.0, FMAPI는 MIT로 표시되며, FM OpenEditor 계열에는 GPL 조건이 있다. 도입 결정 시 고정 버전의 라이선스, 의존성 고지, FM 데이터 사용 권리를 별도로 확인한다. 설치 인터롭·모드·게임 자산 및 비공개 조사 자료의 재배포 권한은 추정하지 않는다. [fmsave 라이선스](https://github.com/rhiever/fmsave/blob/main/LICENSE) · [FMMatchLens 태그 라이선스](https://github.com/osnsyc/FMMatchLens/blob/v0.9.0/LICENSE) · [FM OpenEditor 저장소](https://github.com/ElMariones/FM_EDITOR)

## 2026-12-07 P0 런타임에서 확인된 숫자 경로

bbb5258 단일 실측에서 자체 노드의 직접 Get과 상대 Bind/Get 각각에 대해 선언 및 boxed payload가 SI.Core.DynamicNumber, 래퍼가 SI.Core.NumericTypedValue였다. TypedValue<DynamicNumber>.Value로 꺼낸 뒤 SignedWhole에서 GetLong, UnsignedWhole에서 GetULong, FloatingPoint에서 GetDouble을 사용했다. 731과 0, 음수, UInt32 경계, 2^53 초과 Int64, Int64 상한 초과 UInt64, 731.125가 원시값 및 표시 대조에서 모두 일치했다. System.String의 표시값이 숫자처럼 보여도 원시 숫자로 취급하지 않았으며, 누락 경로에서는 유효 키와 관리 null을 함께 관측했다. [P0 실측과 복원 내역](G1_RESULT.md#bbb5258--p0-단독-런타임-통과)

이 결과의 검증 범위는 지원 빌드의 자체 스칼라와 해당 바인딩 수명주기다. TryGet<DynamicNumber> 대체 경로, Invalid 태그, 실제 선수 UID·구단·시즌 통계의 반환 타입 및 P1의 참조 이전은 후속 검증 항목이다.

## P1 원래 문맥의 행 키 후보

설치 SI.Bindable 관리 메타데이터에서 Bindings.Bind(ref Key, ref ReadOnlySpan<char>, Il2CppSystem.Object, ValueChangedCallback): Key를 확인했다. 경기 모드의 FM 제공 IList 요소 수집은 관리 IL 선례다. P1은 경기와 별개인 team.Players 후보의 IList를 관찰하고, 행 키를 그 명단 키 상대의 0부터 시작하는 숫자 세그먼트로 바인딩한다. 행 키 반환이 같은 FM IList 요소나 그 래퍼의 payload로 확인되는 경우에만 그 행에 상대적인 UniqueId와 DateOfBirth를 사용한다. 인덱스 문법, team.Players 노출 및 실제 UID·날짜 타입은 미검증이다. 화면 이동을 감지할 수 있는 범위는 관측한 월드·Bindings·명단 객체 및 요소 변화에 한정된다.

P1 이전 대조는 자체 루트의 동일 참조 readback 및 신원 재검증을 수행한다. P0의 TypedValue<DynamicNumber>.Value와 Kind별 추출을 재사용한다. 생년월일은 GameDateFunctions.GetGameDate → GameDate.ToDateTime → Ticks로 읽는다. 동일 선수의 PersonReference(Int32) 비교는 별도 자체 루트에서 하고 세 단계 결과를 각각 보존한다.

## Player Stats 경기 UI 캡처 시점과 양성 대조

설치 Player Stats 0.5.19의 InitialisePatch는 FMMatchUIComponent.MatchInitialised(ref MatchSetup) Postfix에서 Plugin.Attach를 호출한다. Attach는 MatchSetup.MatchPlaybackController를 검사하고 MatchStatsSession을 만든다. CompetitionStatsProbe 생성자 IL 0037에서 해당 UI의 m_bindingSubsystem을 확보하며, 자체 루트에 플레이백의 MatchReference를 게시한다. Plugin.Tick → 세션 TickCore → Prepare/PrepareOverlays → EventStrip.Prepare → CompetitionStatsProbe.Step/Advance에서 m_players를 읽는다(Advance IL 0042/0052). 게시할 MatchPlayerReference는 FM이 제공한 사전 값이며, 정적 UID 속성 및 사전 키는 선수 UID의 근거가 아니다.

기존 노샘프턴의 Player Stats 0.5.16 기록에서 킥오프 전 명단 40개, 다음 일정 2026-12-12 바닛 원정 및 마트슐르의 UID 2000289838을 확인했다. 그 기록은 해당 바닛전의 직접 실측과 구별한다. 바닛전 라인업의 객체 준비 시점, MatchIdentity Postfix의 런타임 공존 및 해제, 정확한 구단·날짜 키 가용성, 실제 선수 DateOfBirth는 검증이 남아 있다.

## 9502d88 경기 UI 공급자 실측 및 병행 파일 판독 보고

프로젝트 실측에서 Player Stats와 같은 초기화 시점에 FMMatchUIComponent와 플레이백을 확보했다. 같은 UI의 m_bindingSubsystem과 m_players 값을 사용해 MatchReference와 MatchPlayerReference를 게시하고 readback을 확인했다. match.FixtureDate와 홈·원정 구단 ID가 승인 경기와 일치했고, GetPersistentIdentity의 전후 값도 일치했다. 일반 월드 날짜 경로는 유효한 키에서 관리 null이었다. 경기 제공 참조의 Person.UniqueId에서 DynamicNumber SignedWhole을, Person.DateOfBirth에서 바인딩 콜백 후 GameDate를 실제로 읽었다. 날짜의 첫 null은 최종 결측과 구분하고 같은 문맥의 준비 대기가 유효했던 사례로 기록한다. 실측 범위는 킥오프 전 경기 UI의 해당 선수 한 명이다. [수치·정리·환경 복원](G1_RESULT.md)

별도 병행 실험에 대한 사용자 보고에 따르면 fmsave 0.18.0은 FM과 Steam 실행 없이 실제 선수 UID, 생년월일, CA, PA, 프로의식, 출전 시간, 시즌 기본 통계와 xG·xA 등을 판독했다. 해당 실험의 원시 자료는 이번 프로젝트 세션에서 재검증하지 않았다. 일부 필드의 정확성과 단위 및 전체 리그 모집단의 완전성은 추가 검증 중이다. 외부 읽기와 인게임 PA 반영을 분리하는 혼합 아키텍처는 후속 검토 후보로 기록하며, 이번 보고에서 공급자 채택, PA 쓰기 또는 다음 단계 진행을 판정하지 않는다.
