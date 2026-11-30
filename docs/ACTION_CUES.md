# 동작 안내 (화면 하단)

오너 결정(2026-12-01): 동작이 필요한 순간에만 화면 하단 가운데에 짧게 알려 준다. 계속 떠 있는 안내 멘트는 쓰지 않는다.

## 모양과 규칙

- 하단 가운데, 동작 그림 하나와 짧은 말 하나. 키보드는 그림 대신 키 모양(키 이름)을 보인다.
- 글자 52px(본문 30~34px보다 크고 버튼보다 작게), 상자 높이 128px, 아래에서 36px. 최대 폭 760px(1920x1080 기준).
- 동작이 필요한 시점 약 1초 전에 나타난다. 점프와 숙이기는 `ActionTiming` 시점(따라 하면 넘는 때)을 따른다.
- 성공하면 바로 초록으로 바뀌고 0.35초 안에 사라진다. 놓치면 흐려진 채 0.3초 뒤 사라진다.
- 한 번에 하나만, 가장 가까운 것. 이미 끝난 대상은 다시 띄우지 않는다.
- 효과음과 반짝임은 없다.
- 일시정지, 3 2 1 숫자, 인식 끊김 화면, 튜토리얼(자체 큰 안내가 있음)에서는 띄우지 않는다.
- 캠 창 자리, 포즈 창, 거리 아이콘, 동물원 백미러, 점수, 추격 바, 계단 게이지와 겹치지 않는다(`ActionCueView.Neighbours`, `CameraLayoutTests`).

## 문구

| 동작 | 어디서 | 전신 | 상체 | 키보드 |
| --- | --- | --- | --- | --- |
| Jump | 광산 상자와 수레, 동물원 울타리, 감옥 발목 레이저 | 점프! | 팔 벌려! (T자) | Space 점프! |
| Crouch | 광산 파이프, 닫히는 문, 감옥 가슴 레이저 | 숙여! | 숙여! | S 숙여! |
| Side | 광산 막힌 칸, 감옥 세로 레이저(지날 때 내 자리에 올 때만) | 옆으로! | 기울여! | A D 옆으로! |
| Fork | 수레 갈림길 | 길 골라! | 길 골라! | A D 길 골라! |
| LeanLeft, LeanRight | 수레 끊긴 레일 | 왼쪽 기울여!, 오른쪽 기울여! | 같음 | A 왼쪽!, D 오른쪽! |
| ReachLeft, ReachRight | 광산 벽 원숭이(그 칸에 있을 때), 동물원 울타리 옆 원숭이 우리 | 손 뻗어! | 손 뻗어! | Q 손 뻗어!, E 손 뻗어! |
| Knees | 광산과 감옥 계단 | 무릎 높이! | 팔 당겨! | W 연타! |
| ArmsUp | 동물원 창살 | 만세! | 만세! | W 만세! |
| Hide | 감옥 감방 문 앞 암전 수색(손전등이 오기 1초 전) | 숙여! | 숙여! | S 숙여! |

문구는 `Domain/ActionCue.cs`의 `ActionCueText` 한 곳에서 정한다. 튜토리얼의 계단 신호(`ActionCuePresenter.StairCue`)도 같은 문구를 쓴다.

## 코드 구성

| 파일 | 역할 |
| --- | --- |
| `Domain/ActionCue.cs` | `CueAction`, `CueKey`, 문구(`ActionCueText`), 하나만 띄우는 상태(`ActionCueTrack`) |
| `Presentation/UI/ActionCueDirector.cs` | 코스에서 다음 대상 찾기(`Find`)와 성공, 놓침 판단(`Status`) |
| `Presentation/UI/Toolkit/ActionCueView.cs` | 하단 상자, 그림, 키 모양, 글자 |
| `HUDPresenter.Cues` | 달리는 동안 매 프레임 갱신. 부트스트랩이 동물원 노래(`Zoo`)를 넘긴다 |

## 새 장면에 붙이는 법 (감옥 리메이크 등)

1. 필요한 동작이 기존 `CueAction`에 있으면 그대로 쓴다. 없으면 `CueAction`에 추가하고 `ActionCueText.Word`, `ActionCueText.Key`(키보드 키), `ActionCueView.DrawIcon`(그림)에 한 줄씩 넣는다. `ActionCueTests`가 모든 동작에 세 방식 문구가 있는지, 상자에 들어가는지 확인한다.
2. `ActionCueDirector.Find`에 대상을 넣는다. 동작이 필요한 시점 약 1초 전(`ActionCueTrack.LeadSeconds`, 몸 방식은 반응 시간 `ActionTiming.Lead`를 더함)부터, 대상마다 고유한 `CueKey(소유 객체, 번호)`와 거리를 `Take(...)`로 넘긴다. 풀에서 재사용되는 물체는 위치(`Place(z)`)를 번호로 써서 다음 방문이 새 대상이 되게 한다.
3. `ActionCueDirector.Status`에 같은 소유 객체의 판단을 넣는다. 동작을 보면 `Done`(바로 초록), 대상을 지나거나 판정이 끝나면 `Missed`, 아니면 `Pending`.
4. 화면 위치는 바꾸지 않는다. 새 HUD 부품이 하단 가운데에 오면 `ActionCueView.Neighbours`에 넣어 겹침 검사를 받는다.

예: 지금 감옥 숨기는 `PrisonCourse.Phase == Hold`이고 `HoldClock >= Lead - 1`일 때 `CueKey(prison, Visit * 10 + Set)`로 `Hide`를 띄우고, `Hidden`이면 성공, 문 앞을 떠나거나 들키면 놓침이다. 레이저 복도는 이번 방문의 빔 목록(`PrisonCourse.Lasers`, 고정 배열)을 소유 객체로, `세트 * 10 + 빔 번호`를 번호로 쓴다. 점프, 숙이기, 레인 바꾸기를 보면 성공, 빔을 지나거나 휘청이면 놓침이다.

## 캡처 도구

개발 빌드에서 `--mongscape-cue-shots full|upper --mongscape-fake-camera --mongscape-audit-size 1920x1080 --mongscape-review-output <폴더>`. 봇이 광산, 동물원, 감옥 순으로 세 바퀴를 돌며 구간마다 처음 뜬 안내를 찍고, 점프 하나는 초록 순간도 찍는다. `cue-layout.txt`에 상자 위치와 겹침 결과를 남긴다.
