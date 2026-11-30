# 극단 가짜 녹화로 본 동작 인식 (2026-11-30)

[합성] 아래 숫자는 모두 스크립트로 만든 3D 막대 사람(`SyntheticPoseMatrix`)과 기존 합성 녹화 8개에서 나온 값입니다. 판정 규칙이 대본대로 움직이는 몸을 어떻게 읽는지 보여 줄 뿐, 실제 사람 인식 정확도가 아닙니다. 만드는 방법과 축은 [관절 녹화와 인식 점수표](../POSE_RECORDINGS.md#극단-가짜-녹화-세트-2026-11-30), 바뀐 판정은 [몸동작 인식](../BODY_TRACKING.md#거리와-자동-기준-2026-11-30)을 보세요.

"바꾸기 전"은 `bbce2fd`(develop)의 `MotionClassifier`를 같은 점수표 코드로 돌린 값입니다. 그때는 거리 아이콘이 없었으므로 아이콘 정답률은 0%입니다.

## 점수표 전후

### 기존 합성 녹화 8개

| 항목 | 바꾸기 전 | 바꾼 뒤 | 오인식 전 | 오인식 뒤 | 반응 지연 또는 걸음 오차 (전 / 뒤) |
| --- | ---: | ---: | ---: | ---: | ---: |
| 점프 | 100.0% (11/11) | 100.0% (11/11) | 0 | 0 | 0.28초 / 0.27초 |
| 숙이기 | 100.0% (4/4) | 100.0% (4/4) | 0 | 0 | 0.37초 / 0.37초 |
| 왼쪽 사이드스텝 | 100.0% (3/3) | 100.0% (3/3) | 0 | 0 | 0.33초 / 0.33초 |
| 오른쪽 사이드스텝 | 100.0% (3/3) | 100.0% (3/3) | 0 | 0 | 0.33초 / 0.33초 |
| 만세 | - | - | 8 | 8 |  /  |
| 무릎 들기(계단) | 100.0% (35/35) | 100.0% (35/35) | 0 | 0 | 0.11초 / 0.11초 |
| 서 있기 (걸음 0) | 100.0% | 100.0% |  |  | 0.0 / 0.0 |
| 걷기 단계 | 98.9% | 98.9% |  |  | 13.8 / 13.8 |
| 달리기 단계 | 98.8% | 98.8% |  |  | 1.6 / 1.6 |
| 전력 단계 | 100.0% | 100.0% |  |  | 0.9 / 0.9 |

### 극단 세트 중 읽을 수 있는 거리 293개 (몸 전체가 90% 이상 화면 안에 충분히 크게)

| 항목 | 바꾸기 전 | 바꾼 뒤 | 오인식 전 | 오인식 뒤 | 반응 지연 또는 걸음 오차 (전 / 뒤) |
| --- | ---: | ---: | ---: | ---: | ---: |
| 점프 | 74.1% (303/409) | 91.4% (374/409) | 80 | 5 | 0.17초 / 0.17초 |
| 숙이기 | 79.6% (156/196) | 98.5% (193/196) | 112 | 1 | 0.62초 / 0.59초 |
| 왼쪽 사이드스텝 | 67.3% (33/49) | 98.0% (48/49) | 15 | 0 | 0.33초 / 0.33초 |
| 오른쪽 사이드스텝 | 77.4% (48/62) | 98.4% (61/62) | 20 | 1 | 0.33초 / 0.32초 |
| 만세 | 98.1% (106/108) | 100.0% (108/108) | 9 | 0 | 0.35초 / 0.33초 |
| X 일시정지 | 100.0% (72/72) | 100.0% (72/72) | 0 | 0 | 0.33초 / 0.33초 |
| 서 있기 (걸음 0) | 86.8% | 88.0% |  |  | 13.0 / 10.9 |
| 걷기 단계 | 74.4% | 75.2% |  |  | 28.5 / 26.4 |
| 달리기 단계 | 84.3% | 87.1% |  |  | 15.4 / 12.4 |
| 전력 단계 | 81.5% | 82.6% |  |  | 28.7 / 24.3 |
| 너무 가까움 아이콘 | 0.0% | 31.3% | 0프레임 | 215프레임 |  /  |
| 너무 멂 아이콘 | 0.0% | 31.2% | 0프레임 | 42프레임 |  /  |

### 극단 세트 전체 860개 (너무 가깝거나 멀거나 반쯤 나간 경우 포함)

| 항목 | 바꾸기 전 | 바꾼 뒤 | 오인식 전 | 오인식 뒤 | 반응 지연 또는 걸음 오차 (전 / 뒤) |
| --- | ---: | ---: | ---: | ---: | ---: |
| 점프 | 49.8% (707/1421) | 66.0% (938/1421) | 584 | 91 | 0.17초 / 0.17초 |
| 숙이기 | 58.8% (402/684) | 71.1% (486/684) | 396 | 58 | 0.61초 / 0.59초 |
| 왼쪽 사이드스텝 | 52.0% (90/173) | 72.3% (125/173) | 41 | 2 | 0.38초 / 0.34초 |
| 오른쪽 사이드스텝 | 55.4% (107/193) | 73.6% (142/193) | 61 | 6 | 0.35초 / 0.34초 |
| 만세 | 66.2% (298/450) | 66.4% (299/450) | 31 | 8 | 0.40초 / 0.38초 |
| X 일시정지 | 77.7% (233/300) | 77.7% (233/300) | 3 | 3 | 0.38초 / 0.38초 |
| 무릎 들기(계단) | 100.0% (35/35) | 100.0% (35/35) | 0 | 0 | 0.11초 / 0.11초 |
| 서 있기 (걸음 0) | 91.4% | 91.2% |  |  | 8.5 / 8.4 |
| 걷기 단계 | 63.1% | 68.6% |  |  | 38.6 / 31.6 |
| 달리기 단계 | 62.5% | 68.3% |  |  | 43.7 / 35.2 |
| 전력 단계 | 70.5% | 76.6% |  |  | 48.4 / 35.1 |
| 너무 가까움 아이콘 | 0.0% | 89.7% | 0프레임 | 19070프레임 |  /  |
| 너무 멂 아이콘 | 0.0% | 90.1% | 0프레임 | 3211프레임 |  /  |

## 제자리 달리기 걸음새별 (읽을 수 있는 거리, 걸음새마다 키 5 x 앞뒤 이동 6 = 30개 중)

| 걸음새 | 정답 분당 걸음 | 정답 단계 | 판정 평균 분당 걸음 (전 / 뒤) | 걸음 오차 (전 / 뒤) | 단계 정답률 (전 / 뒤) | 케이스 |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| 걷기 | 95 | 걷기 | 68 / 70 | 28.5 / 26.4 | 74.4% / 75.2% | 18 |
| 조깅 | 135 | 달리기 | 122 / 128 | 15.1 / 9.4 | 84.3% / 89.3% | 16 |
| 종종걸음 (무릎 낮게, 빠르게) | 175 | 전력 | 91 / 90 | 85.8 / 86.3 | 33.9% / 32.0% | 15 |
| 무릎 높이 들기 | 160 | 전력 | 164 / 167 | 13.9 / 7.9 | 97.0% / 100.0% | 18 |
| 전력 | 185 | 전력 | 172 / 177 | 17.2 / 10.1 | 90.9% / 92.0% | 16 |
| 조깅 중 점프 | 135 | 달리기 | 126 / 128 | 12.3 / 9.9 | 85.3% / 87.4% | 15 |
| 서서 무릎만 굽히기 | 0 | 서 있기 (걸음 0) | 63 / 58 | 63.2 / 57.8 | 48.7% / 49.1% | 18 |
| 서서 뒤꿈치만 들기 | 0 | 서 있기 (걸음 0) | 8 / 8 | 7.5 / 8.3 | 92.7% / 92.2% | 16 |

## 케이스별 통과

통과 기준: 읽을 수 있는 거리에서는 라벨의 모든 동작을 맞히고 오인식 0, 걸음 단계 정답률 80% 이상. 안내 아이콘 대상(너무 가깝거나 멀거나 반쯤 나감)은 그 구간 70% 이상에서 아이콘이 켜지고 오인식 2 이하. 860개 전체 목록(케이스 이름, 흉내 내는 것, 정답, 판정, 통과, 바꾸기 전 판정과 통과)은 [pose-extreme-cases.csv](pose-extreme-cases.csv)에 있습니다.

| 묶음 | 구분 | 케이스 | 통과 (바꾼 뒤) | 통과 (바꾸기 전) |
| --- | --- | ---: | ---: | ---: |
| 동작 세트 | 안내 아이콘 대상 | 114 | 98 | 0 |
| 동작 세트 | 읽을 수 있는 거리 | 36 | 23 | 11 |
| 가만히 (오인식 0이어야 함) | 안내 아이콘 대상 | 109 | 99 | 0 |
| 가만히 (오인식 0이어야 함) | 읽을 수 있는 거리 | 41 | 40 | 30 |
| 달리기와 점프 | 안내 아이콘 대상 | 115 | 95 | 0 |
| 달리기와 점프 | 읽을 수 있는 거리 | 35 | 24 | 20 |
| 만세와 X | 안내 아이콘 대상 | 114 | 104 | 0 |
| 만세와 X | 읽을 수 있는 거리 | 36 | 36 | 26 |
| 걸음새 걷기 | 안내 아이콘 대상 | 12 | 10 | 0 |
| 걸음새 걷기 | 읽을 수 있는 거리 | 18 | 11 | 6 |
| 걸음새 조깅 | 읽을 수 있는 거리 | 16 | 10 | 6 |
| 걸음새 조깅 | 안내 아이콘 대상 | 14 | 9 | 0 |
| 걸음새 종종걸음 (무릎 낮게, 빠르게) | 안내 아이콘 대상 | 15 | 12 | 0 |
| 걸음새 종종걸음 (무릎 낮게, 빠르게) | 읽을 수 있는 거리 | 15 | 1 | 1 |
| 걸음새 무릎 높이 들기 | 안내 아이콘 대상 | 12 | 9 | 0 |
| 걸음새 무릎 높이 들기 | 읽을 수 있는 거리 | 18 | 18 | 12 |
| 걸음새 전력 | 읽을 수 있는 거리 | 16 | 14 | 9 |
| 걸음새 전력 | 안내 아이콘 대상 | 14 | 7 | 0 |
| 걸음새 조깅 중 점프 | 안내 아이콘 대상 | 15 | 12 | 0 |
| 걸음새 조깅 중 점프 | 읽을 수 있는 거리 | 15 | 8 | 6 |
| 걸음새 서서 무릎만 굽히기 | 안내 아이콘 대상 | 12 | 10 | 0 |
| 걸음새 서서 무릎만 굽히기 | 읽을 수 있는 거리 | 18 | 6 | 5 |
| 걸음새 서서 뒤꿈치만 들기 | 읽을 수 있는 거리 | 16 | 13 | 9 |
| 걸음새 서서 뒤꿈치만 들기 | 안내 아이콘 대상 | 14 | 9 | 0 |
| 사람 바뀜 | 읽을 수 있는 거리 | 13 | 12 | 0 |
| 사람 바뀜 | 안내 아이콘 대상 | 7 | 7 | 0 |
| **합계** | 읽을 수 있는 거리 | 293 | 216 | 141 |
| **합계** | 전체 | 860 | 697 | 141 |

## 가짜 몸이 사람처럼 움직이는지

각 묶음에서 하나씩, 게임이 받는 카메라 화면(4:3) 그대로 그린 막대 사람과 관절 높이 궤적입니다. 점선은 화면 밖이거나 신뢰도가 낮은 관절입니다. 궤적의 색 띠는 라벨 구간이고, 아래 빨강과 파랑 띠는 너무 가까움과 너무 멂 구간입니다.

### 170cm, 2.6m, 높은 카메라가 내려다봄: 작은 숙이기, 깊은 스쿼트, 높은 점프, 사이드스텝

`matrix-moves-170-26-still-highdown-centre-slow`

![170cm, 2.6m, 높은 카메라가 내려다봄: 작은 숙이기, 깊은 스쿼트, 높은 점프, 사이드스텝 막대 사람](pose-extreme-figures/matrix-moves-170-26-still-highdown-centre-slow.strip.svg)

![170cm, 2.6m, 높은 카메라가 내려다봄: 작은 숙이기, 깊은 스쿼트, 높은 점프, 사이드스텝 관절 궤적](pose-extreme-figures/matrix-moves-170-26-still-highdown-centre-slow.track.svg)

### 150cm, 2.6m, 앞뒤로 오가며 빠른 동작

`matrix-moves-150-26-wander-level-centre-fast`

![150cm, 2.6m, 앞뒤로 오가며 빠른 동작 막대 사람](pose-extreme-figures/matrix-moves-150-26-wander-level-centre-fast.strip.svg)

![150cm, 2.6m, 앞뒤로 오가며 빠른 동작 관절 궤적](pose-extreme-figures/matrix-moves-150-26-wander-level-centre-fast.track.svg)

### 190cm, 3.6m, 빠르게 물러나며 동작

`matrix-moves-190-36-outfast-highdown-centre-fast`

![190cm, 3.6m, 빠르게 물러나며 동작 막대 사람](pose-extreme-figures/matrix-moves-190-36-outfast-highdown-centre-fast.strip.svg)

![190cm, 3.6m, 빠르게 물러나며 동작 관절 궤적](pose-extreme-figures/matrix-moves-190-36-outfast-highdown-centre-fast.track.svg)

### 130cm 가만히: 흔들기, 숨쉬기, 팔 긁기, 무게 옮기기 (아무 동작도 아님)

`matrix-calm-130-26-still-level-centre`

![130cm 가만히: 흔들기, 숨쉬기, 팔 긁기, 무게 옮기기 (아무 동작도 아님) 막대 사람](pose-extreme-figures/matrix-calm-130-26-still-level-centre.strip.svg)

![130cm 가만히: 흔들기, 숨쉬기, 팔 긁기, 무게 옮기기 (아무 동작도 아님) 관절 궤적](pose-extreme-figures/matrix-calm-130-26-still-level-centre.track.svg)

### 150cm 만세, X 일시정지, 숙이기, 점프 (빠르게 다가오며)

`matrix-arms-150-26-infast-level-centre-fast`

![150cm 만세, X 일시정지, 숙이기, 점프 (빠르게 다가오며) 막대 사람](pose-extreme-figures/matrix-arms-150-26-infast-level-centre-fast.strip.svg)

![150cm 만세, X 일시정지, 숙이기, 점프 (빠르게 다가오며) 관절 궤적](pose-extreme-figures/matrix-arms-150-26-infast-level-centre-fast.track.svg)

### 190cm 사람이 나가고 110cm 아이가 보정 없이 들어옴

`matrix-swap-190to110-26-still-lowup-centre`

![190cm 사람이 나가고 110cm 아이가 보정 없이 들어옴 막대 사람](pose-extreme-figures/matrix-swap-190to110-26-still-lowup-centre.strip.svg)

![190cm 사람이 나가고 110cm 아이가 보정 없이 들어옴 관절 궤적](pose-extreme-figures/matrix-swap-190to110-26-still-lowup-centre.track.svg)

### 170cm 조깅 135걸음/분 (한 걸음 0.44초를 6장으로)

`matrix-pace-jog-170-28-still-lowup-centre`

![170cm 조깅 135걸음/분 (한 걸음 0.44초를 6장으로) 막대 사람](pose-extreme-figures/matrix-pace-jog-170-28-still-lowup-centre.strip.svg)

![170cm 조깅 135걸음/분 (한 걸음 0.44초를 6장으로) 관절 궤적](pose-extreme-figures/matrix-pace-jog-170-28-still-lowup-centre.track.svg)

### 130cm 종종걸음 175걸음/분 (무릎 낮게, 빠르게)

`matrix-pace-shuffle-130-22-still-lowup-centre`

![130cm 종종걸음 175걸음/분 (무릎 낮게, 빠르게) 막대 사람](pose-extreme-figures/matrix-pace-shuffle-130-22-still-lowup-centre.strip.svg)

![130cm 종종걸음 175걸음/분 (무릎 낮게, 빠르게) 관절 궤적](pose-extreme-figures/matrix-pace-shuffle-130-22-still-lowup-centre.track.svg)

### 150cm 무릎 높이 들기 160걸음/분

`matrix-pace-highknee-150-34-still-lowup-edge`

![150cm 무릎 높이 들기 160걸음/분 막대 사람](pose-extreme-figures/matrix-pace-highknee-150-34-still-lowup-edge.strip.svg)

![150cm 무릎 높이 들기 160걸음/분 관절 궤적](pose-extreme-figures/matrix-pace-highknee-150-34-still-lowup-edge.track.svg)

### 150cm 조깅 중 점프

`matrix-pace-jogjump-150-28-still-level-centre`

![150cm 조깅 중 점프 막대 사람](pose-extreme-figures/matrix-pace-jogjump-150-28-still-level-centre.strip.svg)

![150cm 조깅 중 점프 관절 궤적](pose-extreme-figures/matrix-pace-jogjump-150-28-still-level-centre.track.svg)

### 170cm 서서 무릎만 번갈아 굽히기 (걸음 0이어야 함)

`matrix-pace-kneebend-170-22-still-level-centre`

![170cm 서서 무릎만 번갈아 굽히기 (걸음 0이어야 함) 막대 사람](pose-extreme-figures/matrix-pace-kneebend-170-22-still-level-centre.strip.svg)

![170cm 서서 무릎만 번갈아 굽히기 (걸음 0이어야 함) 관절 궤적](pose-extreme-figures/matrix-pace-kneebend-170-22-still-level-centre.track.svg)

### 110cm 서서 뒤꿈치만 번갈아 들기 (걸음 0이어야 함)

`matrix-pace-heelraise-110-28-still-lowup-edge`

![110cm 서서 뒤꿈치만 번갈아 들기 (걸음 0이어야 함) 막대 사람](pose-extreme-figures/matrix-pace-heelraise-110-28-still-lowup-edge.strip.svg)

![110cm 서서 뒤꿈치만 번갈아 들기 (걸음 0이어야 함) 관절 궤적](pose-extreme-figures/matrix-pace-heelraise-110-28-still-lowup-edge.track.svg)

### 170cm, 1.2m 너무 가까움 (머리와 발이 잘림)

`matrix-moves-170-12-still-level-centre`

![170cm, 1.2m 너무 가까움 (머리와 발이 잘림) 막대 사람](pose-extreme-figures/matrix-moves-170-12-still-level-centre.strip.svg)

![170cm, 1.2m 너무 가까움 (머리와 발이 잘림) 관절 궤적](pose-extreme-figures/matrix-moves-170-12-still-level-centre.track.svg)

### 110cm, 5m 너무 멂 (몸이 작음)

`matrix-moves-110-50-still-lowup-centre-fast`

![110cm, 5m 너무 멂 (몸이 작음) 막대 사람](pose-extreme-figures/matrix-moves-110-50-still-lowup-centre-fast.strip.svg)

![110cm, 5m 너무 멂 (몸이 작음) 관절 궤적](pose-extreme-figures/matrix-moves-110-50-still-lowup-centre-fast.track.svg)

## 일부러 판정을 망가뜨렸을 때

테스트가 항상 통과만 하는 껍데기가 아닌지 보려고, 판정 규칙을 하나씩 일부러 망가뜨린 소스 복사본으로 같은 테스트(EditMode의 몸동작 테스트, 기존 합성 8개 점수표 하한, 극단 세트 점수표 하한)를 다시 돌렸습니다. 망가뜨리지 않은 원본은 모두 통과하고, 망가뜨린 판정마다 최소 한 개 테스트가 실패해야 합니다.

원본: 114 통과, 0 실패

| 망가뜨린 것 | 실패한 테스트 수 | 실패한 테스트 (일부) |
| --- | ---: | --- |
| 점프 기준선을 3배로 올림 (점프를 못 잡게) | 15 | AHighJumpIsBigAHopJustPasses, DipBeforeJumpIsNotASlideAndRepeatedJumpsAllCount, HipsThatStayHighAreNotStillInTheAir, KneeBendBeforeJumpIsNotACrouch 외 |
| 점프의 몸 크기 변화 검사와 이륙 속도 검사를 끔 (앞뒤 이동을 점프로 오인할 수 있게) | 3 | HipsThatStayHighAreNotStillInTheAir, ExtremeSetScorecard, WalkingTowardOrAwayFromTheCameraIsNeitherAJumpNorACrouch |
| 숙이기를 예전처럼 화면 속 어깨 높이로만 판정 (발 기준 몸 비율 무시) | 5 | KneeBendBeforeJumpIsNotACrouch, RealCrouchHeldHalfASecondCountsOnce, ExtremeSetScorecard, WalkingTowardOrAwayFromTheCameraIsNeitherAJumpNorACrouch |
| 몸 크기 비례 보정을 끔 (기준을 보정 때 화면 위치 그대로 비교) | 6 | ExtremeSetScorecard, MovesStillCountWhileWalkingTowardTheCamera, WalkingTowardOrAwayFromTheCameraIsNeitherAJumpNorACrouch |
| 다른 사람이 들어와도 기준을 다시 잡지 않음 | 2 | AnotherPersonIsReadWithoutANewCalibration, ExtremeSetScorecard |
| 가만히 서 있을 때 기준을 따라가지 않음 (자동 기준 재조정 끔) | 2 | HipsThatStayHighAreNotStillInTheAir, TheBaselineFollowsAPlayerStandingStillButNotOneMoving |
| 카메라 기울기(지평선) 학습을 끔 | 1 | ExtremeSetScorecard |
| 공중 상태 시간 제한을 끔 | 1 | HipsThatStayHighAreNotStillInTheAir |
| 걸음의 몸 들썩임 조건을 끔 (서서 무릎만 굽혀도 걸음) | 1 | ScorecardOverTheRecordingFolder |
| 걸음의 무릎 들림 기준을 3배로 (걸음을 덜 셈) | 7 | FullBodyKneeStepsDoNotHoldBackTheXPause, StepsPerMinuteFollowTheAlternatingKneesOverThreeSeconds, StoppingDropsTheCadenceToStanding, ScorecardOverTheRecordingFolder 외 |
| 너무 가까움 안내를 끔 | 2 | DistanceIconShowsWhenCutOffOrSmall, ExtremeSetScorecard |
| 만세 기준을 머리 위 1.5 어깨너비로 올림 | 6 | UpperBodyArmSwingsAreStepsAndThePullDownIsTheStairExercise, ArmsUpIsOneEdgePerRaiseInBothStyles, ScorecardOverTheRecordingFolder, ExtremeSetScorecard 외 |
| X 일시정지에 필요한 손목 겹침을 2 어깨너비로 | 5 | ArmsCrossedInFrontOfTheChestReadAsTheX, UpperBodyArmSwingsThroughAnXDoNotPauseUntilTheyStop, FullBodyKneeStepsDoNotHoldBackTheXPause, ExtremeSetScorecard |
| 사이드스텝 구역 경계를 2배로 | 6 | AWideSideStepIsBigALeanIsNot, AMovingSideStepIsReadAheadOfTheBody, BoardingAndLeavingTheCartRereadsTheZone, FullBodyStepsSelectLanesAndReturnToCentre 외 |
| 무릎만 조금 굽혀도 숙이기 (무릎 각도 조건을 179도, 짧아짐 조건 0으로) | 12 | ScorecardCountsHitsAndFalseRecognitions, ScorecardOverTheRecordingFolder, AnotherPersonIsReadWithoutANewCalibration, ExtremeSetScorecard 외 |

## 거리 안내 아이콘 (개발 빌드 실제 화면)

`RuntimeUiReview` 캡처(`--mongscape-uicapture`)에서 미리보기로 켠 모습입니다. 카메라 방식에서는 오른쪽 아래 카메라 창 바로 위, 플레이어 모습 옆에 나옵니다(이 캡처는 키보드 방식이라 카메라 창이 없음). 글자는 없습니다.

| 너무 가까움 | 너무 멂 |
| --- | --- |
| ![너무 가까움](pose-extreme-figures/hud-too-close.png) | ![너무 멂](pose-extreme-figures/hud-too-far.png) |

## 알려진 약점 (가짜 녹화가 찾은 것)

- **서서 무릎만 굽히기**(걸음 0이어야 함): 읽을 수 있는 거리에서도 절반쯤 걸음으로 셉니다(바꾸기 전과 같음). 걸음의 몸 들썩임 기준 `StepBob` 0.012 몸통이 2~3m 거리에서 관절 떨림(약 1px)과 비슷한 크기라 떨림만으로 넘습니다. 수평 카메라에서는 거의 막히고, 기울어진 카메라에서 많이 샙니다.
- **무릎을 낮게 드는 종종걸음**: 무릎 들림이 `StepLift` 0.06에 못 미쳐 걸음을 덜 세고 전력 대신 걷기나 서 있음으로 읽힙니다(바꾸기 전과 같음).
- **빠르게 다가오면서 점프**: 0.3초에 몸 크기가 8% 넘게 변하면 점프를 받지 않으므로, 빠르게 걸어 들어오며 뛴 점프는 놓칩니다(대신 다가오는 것을 점프로 오인하지 않음).
- **너무 가깝거나 먼 경우의 걸음 수**: 발이 화면 가장자리에 걸리는 동안 걸음이 생기는 경우가 있어, 그런 케이스(아이콘이 뜨는 경우)만 모으면 "서 있기" 정답률이 바꾸기 전보다 조금 낮습니다. 읽을 수 있는 거리에서는 올랐습니다.
- 모든 숫자는 가짜 몸에서 나온 것이라 실제 웹캠, 실제 사람에서 다시 확인해야 합니다(`team/` 녹화).

## 다시 만들기

- Unity EditMode `SyntheticPoseMatrixTests.ExtremeSetScorecard`가 `Unity/Logs/PoseScorecardExtreme.md`를 씁니다.
- 이 보고서의 전후 비교, 케이스 목록, 그림, 망가뜨리기 결과는 Unity 없이 같은 `Domain` 코드를 컴파일해 돌리는 작업용 도구로 만들었습니다(저장소에는 넣지 않음). 같은 결과는 Unity 테스트로도 확인됩니다.
