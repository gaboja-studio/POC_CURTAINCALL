---
summary: 시작 화면의 고정 요소를 씬에서 편집하고 재생 시 배치를 보존하는 방법
status: active
updated: 2026-12-14
source: Task-20261214-240-playtest-visuals
---

# Start를 열었을 때와 재생했을 때 화면이 다를 때

`Assets/Scenes/InGame/Start.unity`를 다시 열고 재생을 멈춘 상태에서 Game 뷰를 확인한다. 이전에는 재생 시 로고를 교체하고 무대와 여섯 번째 버튼을 생성해 편집 화면에 옛 구성이 남았다.

| 수정 대상 | Hierarchy |
| --- | --- |
| 로고 위치와 크기 | `Start Canvas/TitleLogo`의 Rect Transform. 줄 끝은 로고를 따라간다. |
| 메인 메뉴와 장식 | `Start Canvas/Main` |
| 고양이 가면 | `Start Stage/SM_Prop_Chair_Folding_01/AtelierCatMask` |
| 무대 구조와 조명 | `Start Stage` 아래의 커튼과 프레임, 조명. 메시와 재질은 씬 옆 `StartArt` 폴더에 있다. |

흔들림과 로고 한쪽 풀림, 커튼 변형, 의자 물리, 메뉴 전환은 저장된 오브젝트에서 시작한다. 커튼은 재생 중 복사한 메시에서만 움직인다. 원본 주름 메시의 정점 순서를 바꾸면 변형 코드를 함께 확인한다.

`StartArtwork_UsesSavedSceneBeforeAndAfterPlay`는 씬 로드 직후 로고를 옮기고, 초기화 뒤에도 변경이 남는지 확인한다. 고정 요소를 바꿀 때는 마지막으로 씬을 닫고 다시 연다. 기존 초기 구축 도구로 씬을 재생성하면 수작업 배치가 사라질 수 있다.
