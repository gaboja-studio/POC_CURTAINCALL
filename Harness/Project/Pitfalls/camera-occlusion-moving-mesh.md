---
summary: 그네 탑승, 외줄 후반 부상과 추락 때 카메라 가림 메시와 손 자세 계산 비용을 구분하는 방법
status: active
updated: 2026-12-15
source: Task-20261126-204-swing-piggyback-fixes, Task-20261215-243-tightrope-end-hitches
---

# 움직이는 메시와 카메라 가림 검사

## 언제 읽나

그네·이동 발판처럼 움직이는 장식이 카메라와 캐릭터 사이에 걸릴 때 프레임이 떨어지거나,
`CameraOcclusionFade`·`CameraMeshCollision`·`CameraCollisionSurface`를 고칠 때.

## 증상

- 외줄 공중그네를 잡고 흔들면 CinemachineBrain.LateUpdate 아래 GC가 프레임마다 수백 KB~2MB, 가끔 28MB/151ms 스파이크(에디터 측정).
- 같은 렌더러가 90프레임 중 85~87프레임 재생성(봉 외형 파이프 2,272삼각형, 조명 빔 816삼각형).

## 원인

`CameraMeshCollision`은 렌더러 행렬이 바뀌면 `mesh.vertices`·`mesh.triangles`와 삼각형 배열을 새로 할당했다.
흔들리는 봉·빔은 행렬이 매 프레임 바뀌고, 카메라가 크게 움직이면 처음 보는 3만 삼각형급 메시를 한 프레임에 여러 개 만들었다.

## 대처

- 메시 원본(정점·인덱스)은 메시별로 한 번만 읽고, 움직이면 같은 배열을 제자리에서 다시 변환한다.
- 가림 표시(`deferrable: true`)는 프레임당 24,000삼각형을 기준으로 다음 메시 처리를 미룬다. 첫 메시 하나는 예산을 넘어도 처리하므로 대형 메시 하나로도 긴 프레임이 생길 수 있다.
- 외줄타기·인간대포의 시각적 가림 검사는 큰 메시의 정점 범위를 32삼각형씩 묶어 공유한다. 회전이나 크기가 바뀌면 묶음 경계를 갱신하고 카메라 시선과 겹치는 묶음만 정밀 검사한다.
- 카메라 벽 충돌(`CameraCollisionSurface`)은 벽을 통과하면 안 되므로 예산을 쓰지 않고 즉시 계산한다.

## 확인 방법

외줄 후반에서는 호스트와 접속자의 프레임 시간을 함께 기록한다.

- 한 명이 양다리를 잃고 기어갈 때 둘 다 반복해서 끊기면 `ApplyRopeCrawl`에서 손을 짚을 때마다 `ropeThumb.Fit`이 실행되는지 확인한다. 양쪽에서 보이는 캐릭터에 대해 각각 계산한다. 본공연에서는 이 동작에만 엄지 미세 보정을 생략한다.
- 추락한 사람만 순간적으로 끊기면 `CameraOcclusionFade.OnCameraUpdated` 아래의 `CameraMeshCollision.TryBuild` 시간을 본다. 추락 이후 남은 사람에게 뜨는 탈락 알림과 포기 투표의 시간도 따로 기록한다.

EditMode `CameraMeshCollisionCacheTests`. 플레이에서는 Profiler로 그네를 잡고 흔드는 동안 CinemachineBrain.LateUpdate GC가 약 1KB/프레임인지 본다.
남은 공통 비용(카메라 갱신 약 11ms/프레임·UI 매 프레임 할당)은 그네와 무관하게 있으며 Task-204 log에 기록했다.
