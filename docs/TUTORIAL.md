# 튜토리얼 (2차)

기획서 6장 기준. 튜토리얼은 세 장이고, 들어가면 한 장만 하고 메뉴로 돌아온다.

| 장 | 길이 | 단계 |
| --- | --- | --- |
| 1 기본 (광산) | 약 2분 | 카메라 확인, 보정, 제자리 달리기, 레인 이동, 점프, 숙이기, 구출, 바나나, 추격 수업(바나나를 일부러 밟아 휘청이고 거리 바에서 추격자가 다가오는 것 보기), X자 일시정지, 수레와 갈림길 |
| 2 동물원 연습 | 약 1분 | 싱크 조절(박자에 맞춰 점프 4번), 실제 곡 한 절(점프와 만세 노트), 원숭이 우리 하나(손 뻗기), 사자 백미러 한 번 |
| 3 감옥 연습 | 약 40초 | 계단 한 번, 암전 수색 한 번(숙여서 자물쇠 게이지 채우기), 레이저 두 개(발목 빔 점프, 가슴 빔 숙이기) |

## 추격 거리 (실험 분기 feature/distance-chase, 2026-11-30)
- 경고(수갑)는 없다. 구간마다 추격자(광산 경찰, 동물원 사자, 감옥 간수)와의 거리 하나만 있고, 0이면 잡힌다.
- 추격 수업은 "느리면 다가온다, 맞으면 휘청인다"를 보여 준다. 튜토리얼에서는 거리가 `ChaseTuning.TutorialFloor`(2 m) 아래로 내려가지 않아 잡히지 않는다.
- 숫자는 `Domain/ChaseDistance.cs`의 `ChaseTuning`에 모여 있다.

## 진행과 저장
- 1장을 깨면 2장, 2장을 깨면 3장이 열린다. 깬 장은 언제든 다시 할 수 있다. 맵 잠금과는 묶지 않는다.
- 저장은 PC(`PlayerProgressStore`, 주인은 회원 계정 id, 게스트는 `guest`)와 회원 계정(서버 프로필 `tutorial_chapter` 0~3, 줄어들지 않음, 1 이상이면 `tutorial_done`도 참)이다.
- 1장을 안 깬 사람(게스트, 새 회원)은 "게임 시작"에서 장 선택 화면을 한 번 본다. "건너뛰기"가 있다.
- 1.x에서 넘어온 회원은 짧은 1장(보정, 구출, 바나나와 추격 수업)을 한 번 권유받는다.
- 싱크 조절 값은 `UserSettings.SyncOffsetMs`에 저장된다.

## 코드 위치
- `Domain/TutorialScript.cs`: 장, 단계, 통과 조건, 한 줄 문구, 시범 클립, 진행 규칙(`TutorialProgress`), 장별 코스(`TutorialCourse`)
- `Domain/TutorialStations.cs`: 구출 팔 읽기(`ArmPose`), 싱크 박자(`BeatSync`)
- `Domain/ZooChase.cs`: 동물원 연습 절(`ZooPractice`)
- `Presentation/Flow/TutorialDirector.cs`: 진행, 실패와 다시 하기, 3번 실패하면 관절 비교
- `Presentation/Flow/TutorialPictures.cs`: 구출, 싱크 박자, 추격 거리, 탐조등, 경보 그림
- `Presentation/UI/Overlay/TutorialOfferScreen.cs`: 장 카드 3개 화면
- `Bootstrap/GameBootstrap.Tutorial.cs`: 게임과의 연결
- `Editor/MongscapeTutorialClips.cs`: 시범 클립 13개를 `Monkey.controller`에 넣는 도구 (메뉴 Mongscape/Add Tutorial Demo Clips)

## 시범 원숭이
왼쪽 아래에 거울처럼 뒤집어 보여 준다. 아트 2차 시범 11개와 X자, T자를 쓴다. 키보드는 시범 없이 키 이름만 보인다.
같은 단계를 3번 틀리면 시범 창이 커지고 내 관절과 시범 관절을 나란히 비교한다.

## 실제 게임 연결
- 구출: 1장 구출 단계에 광산의 `StuckMonkeyView` 벽 원숭이를 세우고, 팔 뻗기는 판과 같은 `ReachLeft/ReachRight`(포즈 또는 Q, E)를 쓴다.
- 감옥: 3장은 `PrisonCourse` 첫 세트(계단, 감방 문, 암전 수색, 자물쇠 게이지, 레이저 복도 3칸)를 그대로 쓴다. 수색은 자물쇠가 열리면 통과, 들키거나 빛이 지나가면 다시 하기. 레이저는 `PrisonLasers.Tutorial`의 두 빔을 닿지 않고 지나가면 통과, 닿으면 복도 처음부터 다시 하기(간수는 오지 않는다). 규칙은 [감옥](PRISON.md).
- 동물원: 2장의 노트와 백미러는 실제 동물원(`ZooMapView.StartPractice`)이다. `zoo_chase_v1`의 쉬움 박자표(easy_a)를 브레이크 앞까지 틀고, 8개 중 5개 꼴로 맞추면 통과한다. 만세 노트는 좁아지는 창살이다. 창살 다음에 오른쪽 울타리 옆 원숭이 우리 하나(`TutorialCourse.ZooCages`, 162 m)가 나오고, 손을 뻗어(키보드 E) 문을 열면 통과한다. 놓치면 우리 하나만 있는 짧은 길로 다시 한다. 판정에는 저장한 싱크 조절 값을 쓴다. 연습에서 사자는 스스로 포효하거나 물지 않고, 노트가 끝나면 백미러에 한 번 크게 보인다. 싱크 조절만 튜토리얼 안의 박자음을 쓴다.
