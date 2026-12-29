# Task-20261229-248

- **Title:** 산업 구역 크레인·용광로·프레스 묘기 임시 구조물
- **Type:** feat
- **Assignee:** @sangjin615
- **Branch:** feat/industrial-stunt-blockout
- **Base:** dev

## Context
산업 구역 07 대형 크레인 · 08 거대 용광로 · 09 철판 프레스의 확정 시안을 직접 플레이해 거리와 타이밍을 잴 수 있게 한다.
원본 회의용 씬(FoundryTour)은 그대로 두고, 복사한 씬에 임시 구조물로 만든다.

## 계획
- 씬: `Assets/Scenes/Tests/BackstageRework/IndustrialStunts/IndustrialStunts.unity`
- 만드는 도구: 메뉴 `Curtain Call/제작·유지보수/백스테이지/산업 구역 묘기 임시 씬 다시 만들기`. 원본에서 다시 복사하므로 복사본에 직접 한 수정은 사라진다.
- 그네·외줄·대포·안전 착지는 기존 시스템을 그대로 쓴다. 새 코드는 크레인 운전, 프레스 판, 쇳물 즉사, 고정 트램펄린뿐이다(`Assets/Scripts/BackStage/IndustrialStunts/`).
- 원본 메시는 바꾸지 않고, 잘라낸 메시를 `IndustrialStunts/Meshes/`에 따로 저장한다.

## 미정·주의
- 그네 도약 지점은 (10, 52.5)로 확정했다(2026-12-30, 54.5에서 2m 당김). 흔들어야 건너가고, 너무 늦게 놓으면 쇳물에 빠진다.
- 본 씬의 용광로 위쪽 개방은 PM·에셋 관리자와 조율한다.
- 본 대기실은 낙하 피해가 없다(GameSettings). 이 묘기 구역만 예외로 할지는 공통 규칙 변경이므로 합의가 필요하다. 복사 씬은 대기실로 취급되지 않아 낙하 피해가 적용된다.
- `FoundryTourCamera.cs`에 복사 씬 경로를 추가해 F6 자유 비행을 쓴다.
