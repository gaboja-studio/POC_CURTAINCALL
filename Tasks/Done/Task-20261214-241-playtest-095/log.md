# Log

- dev를 2f610ce5에서 bad9639e로 갱신했다. 에셋 원격 main과 dev의 참조는 3e38b345로 일치했다. Unity 종료 시점의 에셋 변경 7개를 복사하고 임시 보관해 빌드 입력에서 제외했다.
- doctor에서 기존 Task 번호 중복과 에셋 변경을 감지했다. 격리 환경에서 찾지 못한 Unity 6000.3.25f1과 GitHub 계정은 실제 사용자 환경에서 확인했다. Unity CLI 1.3.0은 최신이다.

- 2026-12-14 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=SKIPPED(-SkipUnity); 테스트=SKIPPED(자동 테스트 선택 안 함)
- 중복 컴파일 생략으로 check-work는 비정상 종료 코드를 반환했다. 프로젝트 빌드 도우미의 별도 Unity Windows x64 컴파일과 빌드는 성공했다(3분 25초, 3746 MB). 게시자 인증서가 없어 미서명이다.
- Builds/CURTAINCALL_LIVE_0.9.5에서 0.9.5, LOGS 단독 태그, 유효한 전송 설정을 확인했다. 에디터 Tools Dev Mode와 플레이어 DevMode.ReadInitial 모두 false다. 설문은 빌드 태그로 껐다.
- 시작 메뉴에 0.9.5_LIVE가 표시되고 창이 응답했다. 독점 전체 화면 전환 실패 후 테두리 없는 전체 화면으로 실행됐다. 플레이어 로그에 예외가 없었다. 멀티플레이, 전체 진행과 수집 서버 수신은 확인하지 않았다.
- 에셋 변경 7개를 복원하고 해시를 대조했다. 빌드 중 자동 생성된 볼륨 설정과 배포 제외 디버그 파일은 별도 보관했다.
- [보관 PR #523](https://github.com/gaboja-studio/POC_CURTAINCALL/pull/523)은 dev에서 builds/0.9.5로 향한다. 버전 변경 PR 병합 후 0.9.5 반영을 확인해야 한다.
- [버전 PR #524](https://github.com/gaboja-studio/POC_CURTAINCALL/pull/524)를 dev에 제출했다. 두 PR 모두 검토 전 초안이며 실제 플레이는 요청자가 확인한다.
