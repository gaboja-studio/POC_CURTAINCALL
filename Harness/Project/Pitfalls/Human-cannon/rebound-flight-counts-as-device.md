---
summary: 트램펄린 반동 비행은 PiggybackSystem.UsingDevice와 HumanCannonCarry.HasOccupiedHands에서 장치 사용으로 잡혀, 반동 중 판정이 조용히 거부됨
status: active
updated: 2026-12-23
source: Task-20261220-244
---

# 반동 비행이 장치 사용으로 잡힘

## 언제 읽나

트램펄린 반동 중(목마 머리 위 착지, 던지기, 상호작용 등)에 허용해야 할 판정을 추가했는데 클라이언트 쪽 감지는 맞고 호스트가 "지금은 ~할 수 없음"으로 매번 거부할 때.

## 원인

- `PiggybackSystem.UsingDevice`는 `HumanCannonSystem.IsFlying`을 포함한다. 반동 비행도 여기에 걸린다.
- `HumanCannonCarry.HasOccupiedHands`가 내부에서 `UsingDevice`를 다시 부른다. 그래서 `UsingDevice`만 예외 처리해도 손 사용 검사에서 또 거부된다.

## 대처

- 반동 중에도 허용할 판정은 `UsingDeviceExceptFlight`를 쓴다.
- 손 사용 검사도 비행을 뺀 버전으로 바꾼다. 치료 중, 들고 있는 물건, 매달림·구조 중 여부만 본다(`PiggybackSystem.HandsBusyDuringRebound`).
- 확인할 때는 호스트 판정 결과 문자열을 찍는다. 반동 착지는 `HumanCannonSystem.HandlePiggybackLanding`처럼 결과를 화면에 띄우지 않는 경로가 많다.
