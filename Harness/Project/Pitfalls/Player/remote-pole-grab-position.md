---
summary: 그네 PlayMode에서 원격 대역의 몸을 이동해도 잡기 거리 판정이 실패할 때
status: active
updated: 2026-12-10
source: Task-20261210-227
---

# 원격 대역의 그네 접근 위치

그네를 잡기 전에는 `HumanCannonPole.IsSeatInReach`가 `PlayerInteraction.LatestCenter`로 소유자의 최신 위치를 읽는다. 원격 대역에 `SetStartPose`와 `Physics.SyncTransforms`만 호출하면 화면상의 위치와 수신한 좌표가 다를 수 있다.

PlayMode에서 원격 대역을 배치할 때는 같은 자세를 `NetworkTransform.SetStateInternal`에 전달하고 `OutboundState`를 `InboundState`에 복사한 뒤 `TransformStateUpdate`를 호출한다. 외줄 위 대역은 `CreatePracticeBotTestPartner`가 이 과정을 처리한다.
