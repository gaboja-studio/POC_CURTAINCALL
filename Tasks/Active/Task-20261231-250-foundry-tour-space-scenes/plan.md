# Task-20261231-250

- **Title:** FoundryTour 공간 씬 분리 및 통합 편집
- **Type:** feat
- **Assignee:** @MoHoDu
- **Branch:** feat/foundry-tour-space-scenes
- **Base:** dev

## Context
FoundryTour의 작업자별 공간 12개와 생활 구역 공간 6개를 각각 씬으로 분리한다. 전체 씬을 함께 열어 다른 공간과의 연결을 확인한다.

## 계획
`BackstageRework/FoundryTourSpaces` 아래에 공유 메인 씬과 기존 구역별 공간 씬을 만든다. 월드 좌표와 에셋 참조를 유지한다. 전체 연결성 검토와 작업자별 편집 메뉴를 제공한다.

## 미정·주의
공유 시작점, 카메라, 원경과 천창 방향광은 메인 씬에 둔다. 각 편집 모드에서 메인 씬과 담당 외 공간을 저장하지 못하게 한다. 공용 에셋 변경과 구역 접합부는 PR에서 확인한다.
