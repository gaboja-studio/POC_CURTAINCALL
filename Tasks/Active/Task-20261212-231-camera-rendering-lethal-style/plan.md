# Task-20261212-231

- **Title:** 카메라·렌더링 스타일 조정 (리썰 컴퍼니/REPO 느낌)
- **Type:** feat
- **Assignee:** @sangjin615
- **Branch:** feat/camera-rendering-lethal-style
- **Base:** dev
- **Jira:** CC-330

## Context
현재 적용된 카메라·렌더링 기법을 살짝 바꿔 리썰 컴퍼니·REPO 같은 저해상도·거친 화면 느낌을 낸다.

## 계획
- 기존 메인 카메라 "장면 디더링" 후처리(`GameRenderStyle` → `ScenePaletteDither.PalettePass`)를 확장한다.
  - 가상 세로 해상도로 픽셀화(포인트 샘플), 더 적은 색 단계, 저해상도 격자에 맞춘 베이어 디더, 필름 노이즈, 비네트.
  - 값은 `BaseGameSettings.rendering.screen`(화면 질감)에 두고 Play 중에도 매 프레임 읽는다.
- 공통 설정 기본값에서 장면 디더링을 켠다.
- 카메라(시야각·흔들림 등) 조정은 렌더링 확인 후 방향을 정해 진행한다.

## 미정·주의
- 장면 디더링 기본값을 켜면 모든 씬 화면이 바뀐다. PR 검토 때 팀에 알린다.
- 카메라별 `ScenePaletteDither` 컴포넌트(외줄타기 리뷰 씬, Task-226)는 새 값을 보내지 않아 기존 모습을 유지한다.
- 픽셀화는 후처리 단계라 렌더링 비용은 줄지 않는다(원 해상도로 그린 뒤 축소해 보임).
