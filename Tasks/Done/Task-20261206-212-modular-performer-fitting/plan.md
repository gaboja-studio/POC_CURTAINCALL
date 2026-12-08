# Task-20261206-212

- **Title:** 단원 프리팹 연결과 동작 피팅 검증
- **Type:** feat
- **Assignee:** @Codex
- **Branch:** feat/modular-performer-fitting
- **Base:** dev

## 목적

수정한 네 단원을 실제 Player와 로비에 연결한다. 다른 단원의 사지를 붙여 움직이는 경우와 네 탈을 돌려 쓰는 경우를 게임 애니메이터로 검증하고 캡처로 보고한다.

## 계획

1. 전달된 모델 원본과 Blender 작업본을 비공개 `Assets/_ThirdParty`에 보관하고 플레이어 프리팹을 `Assets/Resources/Prefabs/Characters/Players/`에 구성한다.
2. 기존 손실·복구 동작과 외형 슬롯을 연결한다. 체격이 다른 파트의 둘레는 양쪽 스킨에 붙는 봉합 면으로 잇는다.
3. 받는 단원, 제공 단원, 부위, 절단 깊이를 조합한 96건과 탈 착용 16건을 실제 Play Mode에서 확인한다.
4. 단원별 동작, 접합부 확대, 탈 조합 및 뒤쪽 머리 끝을 독립 HTML에 담는다.

