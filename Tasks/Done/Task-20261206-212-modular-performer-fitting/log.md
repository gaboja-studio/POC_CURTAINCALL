# 작업 기록

## 2026-12-06

- 단원 4종과 탈 4종의 ZIP은 다운로드 원본과 SHA-256이 동일하다. 소스와 런타임 FBX는 비공개 _ThirdParty, 플레이어용 프리팹은 Resources/Prefabs/Characters/Players에 보관했다.
- 공유 뼈대로 스키닝하고 봉합 면 양쪽에 각각 원래 파트의 가중치를 부여했다. FBX 단위를 정규화하여 떨어진 파트의 스케일과 래그돌 충돌체 크기도 검사했다.
- 분홍 단원의 뒷머리 추출물에서 목 프릴 조각을 제거했다. 각 탈의 머리 끝은 머리 뼈를 따라 움직인다.
- 로컬 Unity 6000.3.25f1 Play Mode에서 다른 단원 간 96개 이식을 조합당 15자세로 검사했다. 스키닝 후 월드 좌표에서 봉합 면 양쪽 대응 정점의 최대 오차는 0.01 mm 미만이다. 독립된 12개 달리기 프레임 모두 이식한 팔과 다리가 화면에 보였다. 확대하면 천 경계선은 보인다.
- 탈 16조합 × 5개 목 자세에서 내부 머리 렌더러 숨김과 머리 뼈 가중치를 확인했다. 분홍 단원은 네 탈 모두 정면 상부에서 0픽셀, 뒤쪽에는 머리 끝이 보였다.
- 기존 Play Mode 회귀 테스트 ActualPrefabCutsAllLimbsAndRestoresWithoutLegacyPieces 및 DetachedLimbsKeepCutSurfaceAndBendTheirRenderedSkinImmediately를 각각 실행해 통과했다.
- 정밀 동작 측정에는 실제 Player 인스턴스에서 게임 애니메이터를 사용했다. 외형 교체의 네트워크 동기화 및 여러 클라이언트 사이의 수거·전달은 검증하지 않았다.
- 결과는 performer-fitting.html, 원시 측정값 및 캡처는 Evidence에 있다. Blender 생성 스크립트와 HTML 패키징 스크립트는 Source에 있다.


- 2026-12-06 검사: 안전성=PASS; 문서/규칙=PASS; 컴파일=PASS; 테스트=SKIPPED(자동 테스트 선택 안 함)
