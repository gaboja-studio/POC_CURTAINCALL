# Log

- 2026-12-28: `origin/dev` fetch. Unity 에디터 프로세스 미실행 확인. `feat/performance-points`에서 `feat/survival-cycle` 생성 후 `feat/piggyback-throw`를 squash 방식으로 커밋 없이 통합했다. 기존 미커밋 테스트·Task 문서와 `_ThirdParty` 변경은 보존했다.
- doctor: third-party dirty, 기존 Task ID 충돌, Unity 6000.3.25f1 미설치로 FAIL. Unity CLI 버전 차이와 gh 미로그인 경고. 이번 작업의 에셋 추가는 하지 않으며 Unity 실행 검사는 환경 확인 후 기록한다.
- 생존 첫 구간을 1~2일차로 두고 목표 달성마다 다음 2일을 열도록 런·일정 장부·호스트 전송·티켓 화면을 수정했다. `DayCount` 기반 마지막 아침과 4일차 데모 종료 진입을 제거하고 해당 설정을 호환값으로 숨겼다.
- `Scripts/verify-knowledge.ps1`: OK. `Scripts/check-work.ps1 -RunTests -Mode EditMode`: 안전성·구조·지식 OK, Unity `editor_status` 35초 시간 초과로 컴파일 ENV_BLOCKED 및 테스트 SKIPPED. `git diff --check` 통과.
- 순수 C# `ScheduleBook`를 .NET 8로 별도 컴파일해 2→4→6일 해금·호스트 상태 왕복을 확인했다. Unity 런타임, 멀티플레이 동기화와 2~4인 밸런스는 미검증이다. 이전 4일차 강제 데모 종료 PlayMode 검사는 폐기 표시했다.

- 2026-12-28 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=ENV_BLOCKED(Unity 환경); 테스트=SKIPPED(선행 실패·생략)

- 1인 검증: F9 창을 공간별 접기 분류로 바꾸고 추격 무적을 상단 버튼·Shift+F9에 고정했다. 팀 공연 포인트의 개발 전용 지급은 탐색 자금과 장부를 건드리지 않는다. 2/4일차 통과·미달과 임의 짝수 마감일 프리셋은 새 1인 호스트 런에서 포인트 지급 후 실제 다음 아침 생존 판정을 호출한다. 사용법은 `Harness/Project/Facts/dev-mode-solo-test.md`.
- `PerformanceRewardModelTests`, `RunTimeLimitTests`에 포인트 분리·세대 초기화·밤 즉시 점검 테스트를 추가했다. `check-work.ps1 -RunTests -Mode EditMode` 안전성/문서 PASS, Unity `editor_status` 시간 초과로 컴파일 ENV_BLOCKED·테스트 SKIPPED. 별도 `dotnet build --no-restore`도 Unity 생성 프로젝트의 `project.assets.json`이 없어 NETSDK1004로 빌드 불가. Unity Play·시나리오 화면 확인은 남은 작업이다.
- 제출 전 Unity 프로세스 미실행을 확인하고 `origin/dev`를 다시 fetch했다. HEAD는 origin/dev 대비 1커밋 앞·0커밋 뒤이며 기존 staged/unstaged 및 `_ThirdParty` 미커밋 변경을 유지했다. 커밋·push는 수행하지 않았다.

- 2026-12-28 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=ENV_BLOCKED(Unity 환경); 테스트=SKIPPED(선행 실패·생략)

- 2026-12-28 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=FAIL; 테스트=SKIPPED(선행 실패·생략)

- 재개 후 설치된 Unity 6000.3.25f1의 기존 편집기에 연결했다. 묶음 검사의 컴파일 상태 조회는 빈 오류와 함께 실패를 반환했으나, Unity 직접 재컴파일은 오류 없이 완료됐고 `RunTimeLimitTests` EditMode 41건이 통과했다.
- 에디터에 날짜별 행동을 저장하는 연속 시나리오와 1인 예시 두 개를 추가했다. F9에 크기 조절 손잡이, 세로 스크롤, 0.5/1/2/3배 속도 선택을 추가했다.
- 1인 Play Mode에서 1일차 조작 입력·부상 정산 시나리오가 3일차 아침과 4일차 생존 기한까지 진행됐다. 재생 배율 네 값과 물리 고정 간격 반영도 확인했다.
- 2일차 대기실부터 통로 개방, 전원 집결, 실제 탈출로 로딩, 개발용 최종 전투·배선 처리와 갈대밭 도착을 실행했다. 실제 `EscapeSucceeded` 엔딩과 실행기의 완료 표시를 확인했다.
- 최종 포획 검증에서 2일차 아침에 단원이 잡힌 뒤 세 곳 부상을 유지한 채 첫 공연으로 넘어갔다. 전원 포획 직후 게임이 단원을 복귀시켜 상태가 곧바로 Normal로 바뀌는 경우에도 실행기가 완료로 표시한다. 1920×1080 Game View의 F9 화면에서 세로 스크롤, 배율 버튼, 크기 조절 손잡이를 확인했다.
- 바로 실행할 수 있는 `Assets/Scenes/Tests/DevScenarios/FirstSurvivalCheckPass.asset`을 만들었다. 1일차 첫 공연에서 시작해 2일차 첫 점검의 부족한 점수를 채우고 3일차 아침에 멈춘다. Unity의 에셋 로드와 시나리오 검증을 통과했고 편집기에 선택해 두었다.
- 2인 관전 프리셋 `SurvivalAutoplayTwoEditors`를 추가했다. 두 실제 에디터에서 각각 로컬 캐릭터에 입력을 보냈다. Unity에서 두 단원의 줄타기 이동, 첫 공연의 팀 20점 정산, 대기실 집결 2/2, 둘째 공연 전환과 밤 진입을 확인했다. 첫날 누적은 40점이었다.
- 숙소 문을 일반 조작으로 열고 침대를 이용하는 동작을 추가한 뒤 Unity 스크립트 컴파일까지 확인했다. 숙소 문 개방·취침과 첫 생존 점검 통과는 런타임에서 아직 확인하지 못했다.
