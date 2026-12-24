# Log

- 원본 작업 폴더의 변경을 보존하기 위해 origin/dev 기준 별도 worktree를 사용했다.
- Unity 6000.3.25f1 배치 실행이 에디터 라이선스 오류 198로 중단됐다. doctor에서 Unity CLI와 gh 인증 관련 제약도 확인했다.
- 기존 프로젝트의 컴파일 참조와 Unity Roslyn으로 이 브랜치의 런타임 스크립트 및 WaitingRoomHudPlayTests를 각각 컴파일했다. 오류 0건. Unity 임포트 및 실제 Play Mode 실행은 미확인이다.

## 확인 방법

1. Unity에서 Assets/Scenes/InGame/Start.unity를 열고 Play를 누른다.
2. Curtain Call → HUD → 대기실 A안에서 아침, TV 탐색, 자금 감소, 공연 임박, 밤 정비를 선택한다. 상단만 고정 예시로 표시된다. 0 실제 HUD로 복귀를 선택한다.
3. 첫 공연 뒤 실제 쉬는 시간에 집결 인원과 공동 자금, 슬롯 선택 및 도구 추천을 확인한다. 밤에는 취침 인원을, 공연 재진입 때는 기존 슬롯 복귀를 확인한다.
4. Test Runner에서 WaitingRoomHudPlayTests를 실행한다.

- 2026-12-23 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=FAIL; 테스트=SKIPPED(자동 테스트 선택 안 함)

## 프로젝트 검사

check-work에서 안전성 및 문서 규칙 통과. Unity CLI 미발견으로 컴파일 단계 실패, 자동 테스트 미실행. 별도 Roslyn 결과는 위에 기록했다.

## 2026-12-23 인게임 확인

Unity Hub 실행 후 에디터에서 WaitingRoomHudPlayTests 두 건이 통과했다. 오프라인 대기실에서 스폰 지점에 씬 카메라를 눈높이로 두고 1579×888 Game View를 확인했다. 네트워크 카메라와 다른 해상도는 별도 확인 대상이다.

- 임포트 설정을 보완해 흰색으로 나오던 티켓, 자금, 슬롯 텍스처를 복원했다.
- 공동 자금 아래에 우측 알림 공간을 확보하고, 긴 중앙 안내가 입장권을 덮을 때만 빈 공간으로 이동한다.
- 가이드가 끝나기 전의 시간 미표시를 안내 상태로 바꾸고 밤 정비 300초 설정을 그대로 따른다.
- 테스트의 첫 리허설·튜토리얼, 안내 카드 참조와 시작 씬 경로를 현재 프로젝트에 맞췄다. 구매와 소집 알림은 배치 검증을 위해 테스트에서 발생시킨다.
- 결과는 Logs/ticket-5.xml, 캡처는 .harness/local 아래 resttimer-day, ticket-feedback, ticket-items, ticket-announcement, resttimer-night PNG에 있다.
- 첫 임포트 중 외부 미리보기 SVG 정점 제한 경고 및 외부 에셋 자동 변경을 확인했다. 수동으로 되돌리거나 스테이징하지 않았다.

- 2026-12-24 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=FAIL; 테스트=SKIPPED(자동 테스트 선택 안 함)

2026-12-24 check-work 안전성·문서 규칙 통과. unity CLI가 없어 스크립트의 컴파일 단계 실패 및 자체 테스트 생략. 별도의 Unity.exe -runTests 실행은 컴파일 및 Play Mode 2/2 통과. 기존 Task 번호 충돌, 커밋 훅 설정은 변경하지 않았다. 임포트 후 Vivox Settings.json도 git 상태에 표시된다.

2026-12-24 TV에는 기본 티켓을 유지한다. TV 자체 상호작용과 다른 도구 추천은 보존한다. 실제 조작은 DevStartLauncher의 2일차 아침 시작 경로를 사용한다.

- 2026-12-24 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=FAIL; 테스트=SKIPPED(자동 테스트 선택 안 함)
check-work 안전성·문서 규칙 통과, CLI 미발견으로 컴파일 실패 및 자동 테스트 생략. Unity.exe 직접 컴파일 뒤 2일차 아침 1인 LAN 플레이어 생성, 게임 카메라 및 HUD 표시 확인. Dev 전용 음성 패널은 잔액판과 일부 겹침. Vivox 403 기록. 기존 외부 에셋 변경은 유지.

- 2026-12-24 검사: 안전성=PASS; 문서/규칙=FAIL; 컴파일=SKIPPED(선행 실패); 테스트=SKIPPED(자동 테스트 선택 안 함)

## 2026-12-24 확정 시안 인게임 연결

- 연결: ESC 메뉴, 확인 팝업, 설정창, 소지 칸과 아이템 설명, 상호작용 안내, 상점 B, 신체 복구, 배송구. 메인 화면과 방 만들기, 참가 화면은 그대로 둔다.
- 실제 Play Mode(2일차 아침, 1인 호스트) 확인: 구매 확인 전 320토큰, 확정 후 245토큰에 배송 대기 1. 신체 복구 3부위 예약 후 95토큰, 승강기 이용 뒤 부상 없음. 배송 수령 후 소지 2, 설명은 약 3.5초 뒤 사라짐.
- 고친 것: 아이템 설명이 화면 밖에 놓이던 위치, 메뉴와 설정 버튼이 마우스 클릭을 받지 못하던 문제, 확인 팝업 뒤로 메뉴가 비치던 문제, 상점 위로 도움말이 겹치던 순서, 비활성 버튼 색.
- 테스트 변경: WaitingRoomTicketFlowPlayTests 2건 추가. InteractionPresentationPlayTests의 전화기 안내와 배송 주문 안내는 새 InteractionTicket을 읽도록 수정. 새 안내는 화면 하단 중앙 고정이라 대기실 대상별 localOffset은 적용되지 않으며, 그 이동을 확인하던 항목은 제거했다.
- 통과: Ticket_ 신규 2, SettingsUpgrade_ 6, CommonMenu_ 2/3, ActualPhone 1, W2_ 12/15, M2_BodyRestore 1, RealRoom_ 1, AnnouncementsAnd 1, InReachOutlined 1, WaitingRoomSelection_ 1, UnifiedWaitingRoom_ 3, WorldLabels 18/19.
- 남은 실패 7건. 관련 규칙 코드는 이번에 수정하지 않았다. dev에서의 비교 실행은 하지 않았다.
  - CommonMenu_ActualSpaces: 대기실과 외줄타기는 지나고 외줄타기에서 인간대포로 바로 바꿀 때 실패. 런 상태의 공연이 Tightrope로 되돌아가 전환이 취소된다. 수동으로도 재현.
  - WorldLabels_FollowDelivery, ExpertLabel: 1일차 리허설 단계 추가 전의 진행 순서를 사용. 앞 단계에서 멈춰 수정한 주문 안내 확인까지는 도달하지 않음.
  - W2_HandRules, W2_InventoryDurability: 연습실 밖 장비 발동 금지 규칙과 충돌하는 것으로 보임.
  - W2_DebugLobbyMoney: 씬 부모 이름이 바뀜.
  - ScheduleTicket_RealPointer: 테스트의 Present 인자 수가 원본과 다름.
- 검사: 안전성 PASS, 규칙 FAIL(Assets/_Recovery 3건), 이 때문에 check-work의 컴파일은 생략됨. verify-unity -Compile 단독 실행은 PASS. _Recovery는 Unity가 만든 씬 복구본이라 지우지 않았다.
- 커밋에서 제외할 자동 변경: Assets/Resources/Fonts 3건, Assets/_ThirdParty, Vivox Settings.json, Task-132 Captures 3건, LocalTicketPlay244.cs.
