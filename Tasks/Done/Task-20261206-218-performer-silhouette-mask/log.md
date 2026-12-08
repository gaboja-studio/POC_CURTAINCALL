# Log

- 단독 탈 렌더가 놓쳤던 전체 착색을 실제 검수실에서 재현했다. 양 다리와 왼팔을 분리한 상태에서 화면에 보이는 토끼와 곰 탈의 혈흔 영향 면적이 각각 92.16%, 92.10%였다. UV0 혈흔 영역 지도를 연결한 뒤 같은 조합에서 13.16%, 12.78%였다. 16개 조합 전체의 수치는 Evidence/coverage.csv에 있다.
- Blender 작업본은 Assets/_ThirdParty/CharacterArt/ModularPerformers/Source~/Performers-silhouette.blend에 보관했다. 초록·분홍의 몸과 이식 접합부를 함께 변형하고 네 FBX를 다시 내보냈다. 실측은 머리카락·신발을 포함한 Idle 전신 높이, 소매와 바지 겉폭 기준이다. Evidence/Before/body.csv와 Evidence/After/body.csv 참조.
- 외줄·대포를 포함한 96개 이식 조합 × 5개 상태에서 접합부 최대 벌어짐은 0.000843 mm였다. 실제 Player 프리팹 네 개의 외형 선택에서 세 부위 부상과 탈 머티리얼 설정을 확인했다. Evidence/graft-result.txt, seams.csv, live.csv, player.csv 참조.
- 캡처 원본은 Evidence/Before와 After에 있다. Source/report.py로 review.html과 비교 사진을 재생성한다.
- doctor는 기존 Task ID 중복과 로컬 도구·인증 탐지 문제를 보고했다. 설치된 Unity CLI와 연결된 에디터로 Play Mode 검증을 수행했다.

- 2026-12-06 검사: 안전성=PASS; 문서/규칙=FAIL; 컴파일=SKIPPED(선행 실패); 테스트=SKIPPED(자동 테스트 선택 안 함)

- 2026-12-06 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=PASS; 테스트=SKIPPED(자동 테스트 선택 안 함)
