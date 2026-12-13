# Task-20261213-236

- **Title:** 대기실 교체 모델 기준 프리팹 통일
- **Type:** fix
- **Assignee:** @MoHoDu
- **Branch:** fix/waiting-room-prefab-consolidation
- **Base:** dev

## 목적

[Confluence 대기실 교체 현황](https://hrjoo122770.atlassian.net/wiki/spaces/bYmkRlnpusng/pages/66256904)의 복수 경로 5행에서 교체 모델이 연결된 첫 경로로 실제 배치를 통일한다.

## 계획

각 인스턴스의 배치와 상호작용 설정을 보존하면서 기준 프리팹의 로컬 원점을 모델 바닥 중앙에 맞춘다. 정식 WaitingRoom과 방 프리팹에서 연결을 검증한 뒤 중복 원본과 팔레트 항목을 제거한다. 플레이와 상호작용까지 검증된 행의 배치 상태를 갱신한다.
