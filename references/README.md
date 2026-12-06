# 참고 자료 인벤토리 (원본 바이너리 및 스크린샷 미포함)
이 패키지에는 기획과 Work 사전 기술 조사 원문 및 통합 검토만 있다. 아래는 사용자 소유 PC에서 코드 작업 시 직접 확인하거나 Work 최종 보고서와 함께 별도 전달할 자료다. 타사 DLL, 원본 게임 자산, 폰트, 복제 세이브는 재배포하지 않는다.

## 원본 및 파일
- 사용자 첨부 엑서터_다이나믹pa.zip: 커리어 기록 및 평점 스냅샷. 이 턴 재분석하지 않음.
- Work가 별도로 조사한 DynamicPA.zip (DLL, 로그, 규칙, 커리어). DLL/로그 자체는 여기 미포함.
- 사용자 캡처: 리그 투 92개 통계 선택 유형 및 순위 예시, 치그와다/포터/외데고르 개인 화면, 리그 상세 설정, 비활성 사우디와 로드 상태 미확인 노르웨이의 현재 및 과거 기록. 기술 조사 원문의 기준값은 Work가 화면 대조했다고 보고한 값. 캡처 원본 자체는 배포 자료와 분리.
- Work 최종 DATA_RESEARCH.md: docs/에 수록. 개인 경로와 비공개 첨부 식별자는 일반화했다. 추가 원본 경로, 이미지 목록, ELVFM 자료는 해당 문서 §10 참고.

## PC에서 접근할 후보
FM 설치 루트는 로컬 설정 `FM_ROOT`를 참조한다.
- BepInEx/interop/FM.UI.dll, FM.GamePlugin.dll, SI.Core.dll, SI.Bindable.dll, SI.Interop.dll, assembly-hash.txt
- BepInEx/interop/FM.Match.dll, SI.Match.dll, SI.MatchTypes.dll
- fm_Data/Plugins/x86_64/game_plugin.dll; fm_Data/il2cpp_data/Metadata/global-metadata.dat (필요할 때만)
- BepInEx/plugins/FM27PreMatchBroadcast/FM27.PreMatchBroadcast.dll, FM27PlayerStats/FM27.PlayerStats.dll (참고)
- BepInEx/config/skimer.dynamicpa.cfg, 기존 로그/스냅샷 (읽기 전용)
- BepInEx/plugins/ELEVENFORM/ELEVENFORM.Collector.dll, config/com.elevenform.collector.cfg (참고)
- 사용자 Documents/ELEVENFORM-FM27/league-log/651-2026.json, match-store/651.json, logs/scanner-20261202-154852.log, 엑서터–스윈던 .elvfm (교차검증)
- 2027-06-21 또는 같은 값이 확인 가능한 엑서터 복제 세이브

실제 경로와 빌드는 Codex 환경에서 확인한다. 전체 설치 복사 불필요. 권한 있는 로컬 분석만; 배포 전 별도 라이선스 확인.
