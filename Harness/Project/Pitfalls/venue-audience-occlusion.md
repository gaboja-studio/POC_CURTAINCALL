---
summary: 공연장 전체를 감싸는 객석 메시가 전경 가림 판정에 걸려 투사광과 박수 동작이 사라지는 현상
status: active
updated: 2026-12-14
source: Task-20261214-239-venue-render, Task-20261214-240-playtest-visuals
---

# 플레이 카메라에서만 객석이 검게 보일 때

외줄타기나 인간대포에서 관객 얼굴이 한꺼번에 검은 실루엣으로 보이면 카메라를 객석 쪽으로 돌려 본다. 계단 모양의 점이 인물 전체에 보이면 전경 가림 처리를 확인한다.

두 공연 씬의 `Scenery` 프리팹에서 `Audience · two tiers`는 두 층 관객 960석을 묶은 메시다. 메시의 외접 상자에는 객석 사이의 빈 무대도 들어간다. CPU에서 메시를 읽을 수 없는 상태에서는 `CameraOcclusionFade`가 이 배경을 전경으로 판정할 수 있다. 렌더링 도중 바뀐 재질은 프레임 끝에 복원되므로 인스펙터의 재질 이름만 확인하면 놓치기 쉽다.

양쪽 발코니를 합친 `Velvet balcony rails`와 무대 하부의 `Understage`도 같은 이유로 무대 중앙을 가린다고 판정된다. 화면 스타일을 원본으로 바꿔도 카메라의 전경 가림 처리는 별도로 작동한다.

`VenuePresentation`은 현재 `CameraViewDirector`의 `RegisterExclusion`에 공연 배경 전용 루트의 하위 오브젝트를 등록한다. 코스 기물, 통행을 막는 벽과 단원은 이 루트 바깥에 둔다. 카메라 교체 시 이전 등록을 해제하고 새 카메라에 다시 등록한다. 두 공연 전환은 `PerformanceScenery_StaysOutsideForegroundDitherAcrossVenues`로 검사한다.

수정 후 실제 출발 지점과 측면 시점에서 관객의 눈과 손이 보이는지 확인한다. 최고 호응 연출은 셰이더의 `_CCCheer` 입력만 임시로 바꿔 확인하고 원래 값으로 복구한다.
