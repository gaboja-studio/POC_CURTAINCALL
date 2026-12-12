# 대기실 모델과 기존 프리팹 대응표

교체 시안 표의 38행을 구역 순서로 정리했다. 고유 모델은 35종이다. 같은 모델이 여러 행에서 쓰이거나 한 행이 여러 모델로 구성된다. 아래의 원본 파일명은 저장소에서 확인했다. 원본과 실제 배치에 연결된 메시·재질은 정식 씬을 다시 열어 대조했다. [컨플루언스 교체 시안 표](https://hrjoo122770.atlassian.net/wiki/spaces/bYmkRlnpusng/pages/66256904)

분류명으로 시작하는 경로의 기준은 `Assets/Resources/Prefabs/LevelObjects/`다. `ItemArt/`는 `Assets/Resources/ItemArt/`, `Prepared/`는 `Assets/Resources/Prefabs/Objects/ETCs/HumanCannonArtKit/Prepared/`, `_ThirdParty/`는 `Assets/_ThirdParty/` 아래다.

| 구역 · 시안 행 | 최종 모델 | 기존 프리팹 또는 생성 위치 | 교체할 때 확인할 점 |
| --- | --- | --- | --- |
| 로비, 숙소, 배관구역, 폐기물 보관소, 화물 적재장, 무대 장치 보관실, 이전 세대 생활관, 무대 입구 통로 · 낡은 상자 | 낡은 상자 | `공연·기믹/WornCrate.prefab`<br>`가구·소품/DormitoryBox1.prefab`<br>`가구·소품/LoungeBox1.prefab`<br>`가구·소품/CargoBox1.prefab` | 구역마다 상자의 크기와 보상이 다르다. 낡은 외형을 공유하고 각 변형의 뚜껑, 드롭 및 막힘 상태를 확인한다. |
| 로비 · 녹슨 휴대 절단기 | 바퀴 달린 휴대 절단기 | `가구·소품/RustyPortableSaw.prefab`<br>`가구·소품/RustySawStanding.prefab` | 로비의 세운 자세와 일회 사용 후 파손 상태를 보존한다. 날과 발사구는 움직이는 자식에 맞춘다. |
| 로비 · 배터리 소켓 | 배터리 소켓 본체 | `공연·기믹/CraftSocket.prefab` | 평평한 후면을 벽에 맞춘다. 슬롯, 접근점, 별도 전원 표식 및 배터리 판정을 보존한다. |
| 로비 · 배터리 | 배터리 | `ItemArt/Prefabs/power-battery.prefab` | 바닥, 손, 소켓 안의 배터리를 비교한다. 공용 아이템 경로와 손에 쥔 위치를 유지한다. |
| 로비 · 스케줄표 | 스케줄표 | `공간 구조물/ScheduleFrame.prefab` | 기존 일정 표시와 글자 가독성을 살리고 테두리 외형을 맞춘다. |
| 로비 · 원뿔형 서커스 천막 | 천막 천 본체 | `표식·장식/ShabbyChristmasTent.prefab` | 천막을 지지대·조명과 분리해 천 부분의 크기와 바닥선을 맞춘다. |
| 로비 · 감시용 모니터 | 감시용 모니터 | `가구·소품/RingmasterMonitor.prefab` | 단장 모니터용 화면과 표시 동작을 유지한다. 관리실 CCTV 중계와 별도로 확인한다. |
| 로비, 기계실, 화물 적재장, 연습실, 무대 입구 통로 · CCTV | CCTV | 씬 `SecurityCctv`, `Cctv_*` · `WaitingRoomCctvMonitor.mounts` | 씬의 Cctv_* 오브젝트에서 렌즈 축과 모니터 mounts를 확인하고 하우징만 부착한다. |
| 숙소 · 강철 상자 | 강철 상자 | `가구·소품/SteelBox.prefab` | ExplorationGate의 blocker, hideOnOpen과 추격 장애물이 있다. 잠금·열림 상태를 각각 확인한다. |
| 숙소, 폐기물 보관소, 이전 세대 생활관 · 트렁크 | 트렁크 | `가구·소품/TrialPadlockedTrunk.prefab`<br>`가구·소품/Body0p85x0p65x0p6.prefab` | 몸체와 잠금장치의 소유 루트를 분리하고 여는 동작 및 드롭을 검증한다. |
| 숙소 · 캐비넷 | 캐비넷 | `가구·소품/EmptyCabinetModel02.prefab`<br>`가구·소품/EmptyCabinet.prefab` | 공용 외형의 높이를 문짝 축, 내부 공간과 기존 충돌 외곽에 맞춘다. |
| 화장실 · 녹슨 벽 | 화장실 녹슨 벽 | 화장실 벽 배치 · `BreakableWall` 및 대상 상태 참조 확인 | 화장실 위치의 파괴 가능한 벽을 추적한다. 조각·금·잔해 및 파괴 후 통행을 확인한다. |
| 숙소 · 녹슨 벽 | 숙소 녹슨 벽 | 숙소 벽 배치 · 파괴 상태 소유자 확인 | 숙소 위치의 별도 파괴 벽을 추적한다. 화장실 벽과 다른 폭·높이로 맞춘다. |
| 숙소, 화장실, 설비실 · 환풍구 | 금속 환풍구 | `공간 구조물/DormVentCover.prefab`<br>`공간 구조물/RestroomVentCover.prefab` | 양쪽 환풍구 각각의 입구 크기와 덮개 해제 후 통과 여부를 확인한다. |
| 숙소 · 침대 | 1단 침대 | `가구·소품/BedA.prefab` | 기존 NightBed와 상호작용 위치를 유지한다. 침대 높이, 매트리스 수평과 주변 통로를 확인한다. |
| 숙소 · 비디오 테이프 | 비디오 테이프 | `ItemArt/Prefabs/video-tape.prefab` | 기록 1·2와 같은 외형을 공유한다. 각 기록의 내용과 아이템 ID는 유지한다. |
| 화장실 · 화장실 세면대 | 세면대 1대, 거울 1장 | `가구·소품/SinkRight.prefab`<br>`가구·소품/SinkMirrors.prefab` | 같은 SinkRight 원본이 좌우 두 자리에 연결된다. 거울 그룹은 별도로 좌우 배치와 반사면을 확인한다. |
| 상점 · 녹슨 벽 | 상점 녹슨 벽 | `공간 구조물/RustWall.prefab` | 상점 규격과 기믹 상태 전환을 유지한다. |
| 상점 · 상점 수화기 | 금속 수화기 | `가구·소품/Phone.prefab` | 수화기와 거치대의 위치·방향, 사용 위치 및 상점 UI 진입을 확인한다. |
| 상점 · 상점 배송구 | 상점 배송구 | `공연·기믹/DeliverySlot.prefab` | 벽 개구부의 외함 상하단을 맞추고 배출 덮개 경사와 아이템 배출 위치를 유지한다. |
| 작업실 · 판자로 막힌 상자 | X자 판자로 막힌 상자 | `가구·소품/TrialBoardedCrate.prefab` | 상자와 판자의 제거 상태를 나눠 교체하고 개방 전후를 확인한다. |
| 소품실 · 소품실 전력 회로 | 소품실 전력 회로 덮개, 덮개 안쪽 회로 | `가구·소품/CraftPipeBox.prefab` | 덮개와 안쪽 회로를 각각 해당 상태의 자식에 연결하고 노출 순서를 확인한다. |
| 이전 세대 생활관 · 철문 | 철문 | `공간 구조물/QuartersDoor.prefab` | 문틀과 움직이는 문짝을 나누고 회전·이동 축과 열린 뒤 통행 폭을 확인한다. |
| 이전 세대 생활관 · 낡은 노트북 | 낡은 노트북 | `_ThirdParty/Synty/PolygonApocalypse/Prefabs/Item/SM_Item_Laptop_01.prefab` | 공유 Synty 원본의 대기실 배치만 교체한다. 화면과 책상 접점, 재사용처를 확인한다. |
| 이전 세대 생활관 · 물병 | 물병 | `_ThirdParty/Synty/PolygonApocalypse/Prefabs/Item/SM_Item_Drink_Bottle_01.prefab` | 공유 Synty 원본의 대기실 배치만 교체한다. 작은 병의 받침점과 크기를 맞춘다. |
| 이전 세대 생활관 · 공연자 기록1 | 비디오 테이프 | `ItemArt/Prefabs/video-tape.prefab` | 숙소 테이프와 같은 외형을 사용하되 기록 1 재생과 획득을 확인한다. |
| 화물 적재장 · 화물 적재장 빗장 | 공용 빗장 | `공간 구조물/CargoDoorBar.prefab` | 기존 화물 통로 폭에 맞춰 이동 막대와 고정 가이드를 분리한다. |
| 무대 장치 보관실 · 무대 장치 보관실 캐비넷 | 캐비넷 | `가구·소품/Cabinet3.prefab` | 숙소와 같은 외형을 보관실 규격에 맞추고 문 열림과 상호작용을 확인한다. |
| 무대 장치 보관실 · 휴대 절단기 | 바퀴 달린 휴대 절단기 | `Prepared/WaitingRoomPortableSaw.prefab` | 공유 톱 외형을 운반 자세에 맞추고 손잡이, 톱날 상승 및 발사 축을 확인한다. |
| 무대 장치 보관실 · 키 카드 복제본 | 키 카드 복제본 | `ItemArt/Prefabs/keycard-copy.prefab` | 기존 아이템 ID의 손·바닥 표시와 판독 이전·이후 동작을 확인한다. |
| 무대 장치 보관실 · 서커스 천 | 서커스 천 | `공연·기믹/CurtainWinch.prefab`의 `VelvetFold` | 단독 프리팹이 없는 시안이다. S11 보관실 윈치 앞 바닥의 기존 벨벳 주름 다섯 개가 차지하던 자리를 사용한다. 윈치와 감긴 천, 줄, 받침, 통로는 유지한다. |
| 관리실 · 관리실 빗장 | 공용 빗장 | `공연·기믹/OfficeLatch.prefab` | 시안 표에 미사용으로 기재됐다. 기존 활성 상태를 보존하고 관리실 규격만 맞춘다. |
| 관리실 · 관리실 보안 패드 | 관리실 보안 패드 | `공연·기믹/KeycardReader.prefab` | 카드 판독 위치와 상태별 표시를 유지한다. |
| 관리실 · 관리실 컴퓨터 | 책상 1개, 의자, 입력 키보드 | `가구·소품/Console.prefab` | 책상·의자·키보드 세 모델을 콘솔의 실제 자식에 각각 맞춘다. 화면과 입력점을 보존한다. |
| 관리실 · 공연자 기록2 | 비디오 테이프 | `ItemArt/Prefabs/video-tape.prefab` | 같은 테이프 외형으로 기록 2 재생 및 획득을 별도로 확인한다. |
| 계단 · 계단 빗장 | 공용 빗장 | `공간 구조물/StairsBar.prefab` | 계단 폭과 기존 해제 축에 맞춰 이동 막대와 고정쇠 네 개를 대응한다. |
| 설비실 · 배터리 소켓 | 배터리 소켓 본체 | `_ThirdParty/LeartesStudios/HDRP/Art/Prefabs/SM_Control_Panel.prefab` | 공유 외부 패널의 이 배치에만 소켓 외형을 맞춘다. 로비와 다른 규격을 사용한다. |
| 드랍되는 아이템 전체 · 공연 토큰 | 공연 토큰 | `FloorPropsView.MakeShape` · `ExplorationDrops.IsToken` | FloorPropsView.MakeShape와 ItemVisualAssets.CreateWorld를 점검한다. 토큰 4개 ID의 액면·수량·획득은 유지하고 공용 드롭 외형을 연결한다. |
