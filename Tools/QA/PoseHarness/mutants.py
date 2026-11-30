# Deliberate breaks of the judgement rules. Each must make at least one test fail ("killed"); a survivor means the
# tests do not watch that rule. (file, exact text, replacement)
MUTANTS = {
    'jump-line-x3': {
        'what': '점프 기준선을 3배로 올림 (점프를 못 잡게)',
        'patches': [('PoseTypes.cs', 'public float JumpRise = .15f;', 'public float JumpRise = .45f;')]},
    'no-size-gate': {
        'what': '점프의 몸 크기 변화 검사와 이륙 속도 검사를 끔 (앞뒤 이동을 점프로 오인할 수 있게)',
        'patches': [('PoseTypes.cs', 'public float JumpSizeChange = .08f', 'public float JumpSizeChange = 10f'),
                    ('PoseTypes.cs', 'public float JumpTakeOffSpeed = 1f;', 'public float JumpTakeOffSpeed = 0f;')]},
    'crouch-from-shoulders': {
        'what': '숙이기를 예전처럼 화면 속 어깨 높이로만 판정 (발 기준 몸 비율 무시)',
        'patches': [('MotionClassifier.cs', '            if (AnklesUsable && !float.IsNaN(bFoot)) return ((bFoot - bSy) * sizeRatio - (GroundY - ShoulderY)) / scale;',
                     '            return (ShoulderY - bSy) / scale;')]},
    'no-distance-scaling': {
        'what': '몸 크기 비례 보정을 끔 (기준을 보정 때 화면 위치 그대로 비교)',
        'patches': [('MotionClassifier.cs', '            sizeRatio = Clamp(size / Math.Max(1e-4f, bScale), .4f, 2.5f);', '            sizeRatio = 1f;')]},
    'no-swap-rebase': {
        'what': '다른 사람이 들어와도 기준을 다시 잡지 않음',
        'patches': [('MotionClassifier.cs', 'private void StartRebase(double now) { rebaseUntil = now + tuning.RebaseSeconds; Lock(now, tuning.RebaseSeconds); refPending = true; }',
                     'private void StartRebase(double now) { }')]},
    'no-follow': {
        'what': '가만히 서 있을 때 기준을 따라가지 않음 (자동 기준 재조정 끔)',
        'patches': [('MotionClassifier.cs', '            if (calm) DriftFull(aspect, now, tuning.BaselineDrift, Math.Abs(offset) < exit);', '            if (false) DriftFull(aspect, now, tuning.BaselineDrift, Math.Abs(offset) < exit);')]},
    'no-horizon-learning': {
        'what': '카메라 기울기(지평선) 학습을 끔',
        'patches': [('MotionClassifier.cs', '            if (Math.Abs(a) < .03f) return;', '            return;')]},
    'no-air-timeout': {
        'what': '공중 상태 시간 제한을 끔',
        'patches': [('MotionClassifier.cs', 'if (airborne && now - airborneSince > tuning.MaxAirSeconds)', 'if (false)')]},
    'step-bob-off': {
        'what': '걸음의 몸 들썩임 조건을 끔 (서서 무릎만 굽혀도 걸음)',
        'patches': [('PoseTypes.cs', 'public float StepBob = .012f;', 'public float StepBob = 0f;')]},
    'step-lift-x3': {
        'what': '걸음의 무릎 들림 기준을 3배로 (걸음을 덜 셈)',
        'patches': [('PoseTypes.cs', 'public float HighKneeLift = .20f, StepLift = .06f;', 'public float HighKneeLift = .20f, StepLift = .18f;')]},
    'distance-icon-off': {
        'what': '너무 가까움 안내를 끔',
        'patches': [('CameraFraming.cs', 'if (!In(p[PoseJoint.Nose]) || !In(p[PoseJoint.LeftAnkle]) || !In(p[PoseJoint.RightAnkle])) return DistanceState.TooClose;', '')]},
    'arms-up-line-high': {
        'what': '만세 기준을 머리 위 1.5 어깨너비로 올림',
        'patches': [('PoseTypes.cs', 'UpperHandsAboveNose = .2f', 'UpperHandsAboveNose = 1.5f')]},
    'cross-overlap-big': {
        'what': 'X 일시정지에 필요한 손목 겹침을 2 어깨너비로',
        'patches': [('PoseTypes.cs', 'public float CrossOverlap = .17f', 'public float CrossOverlap = 2f')]},
    'lane-enter-x2': {
        'what': '사이드스텝 구역 경계를 2배로',
        'patches': [('PoseTypes.cs', 'public float LaneEnter = .65f', 'public float LaneEnter = 1.3f')]},
    'crouch-knee-path-everywhere': {
        'what': '무릎만 조금 굽혀도 숙이기 (무릎 각도 조건을 179도, 짧아짐 조건 0으로)',
        'patches': [('PoseTypes.cs', 'public float CrouchKneeAngle = 150f, CrouchKneeShare = .7f;', 'public float CrouchKneeAngle = 179f, CrouchKneeShare = 0f;')]},
    'foot-steps-off': {
        'what': '발이 바닥에서 떨어지는지로 걸음을 세지 않음 (발 기준선을 9로)',
        'patches': [('PoseTypes.cs', 'public float AnkleStepLift = .18f', 'public float AnkleStepLift = 9f')]},
    'foot-steps-low': {
        'what': '발 기준선을 0.06으로 낮춤 (뒤꿈치 들기, 무릎 굽히기도 걸음)',
        'patches': [('PoseTypes.cs', 'public float AnkleStepLift = .18f', 'public float AnkleStepLift = .06f')]},
    'jump-feet-uneven': {
        'what': '점프 때 두 발이 같이 뜨는지 보지 않음',
        'patches': [('PoseTypes.cs', 'public float JumpAnkleSymmetry = .3f', 'public float JumpAnkleSymmetry = 99f')]},
    'running-floor-off': {
        'what': '제자리 달리기 중 점프 기준선 하한과 달리기 바닥 기준을 끔',
        'patches': [('PoseTypes.cs', 'RunningJumpFloor = .35f', 'RunningJumpFloor = 0f'),
                    ('MotionClassifier.cs', '            if (Running(now) && !airborne)', '            if (false)')]},
    'bounce-hold-off': {
        'what': '걸음이 안 세져도 엉덩이가 계속 들썩이면 달리기로 보는 것을 끔',
        'patches': [('PoseTypes.cs', 'BounceHoldSeconds = 1f', 'BounceHoldSeconds = 0f')]},
    'windup-feet-off': {
        'what': '점프 직전 엉덩이가 아래에 있을 때 한 발만 들려 있었는지 보지 않음',
        'patches': [('PoseTypes.cs', 'JumpWindupSymmetry = .08f, JumpWindupSeconds = .3f', 'JumpWindupSymmetry = .08f, JumpWindupSeconds = 0f')]},
    'high-knee-pace-off': {
        'what': '무릎 높이 들기 중에도 달리기 속도를 보장하지 않음',
        'patches': [('CadencePace.cs', ': stairs || highKnees ? Math.Max(Run', ': stairs ? Math.Max(Run')]},
    'cross-hold-off': {
        'what': 'X 일시정지를 잠깐 끊겨도 유지하지 않음',
        'patches': [('PoseTypes.cs', 'CrossHoldSeconds = .4f', 'CrossHoldSeconds = 0f')]},
    'joint-hold-off': {
        'what': '흐려진 무릎과 발목의 마지막 위치를 쓰지 않음',
        'patches': [('PoseTypes.cs', 'JointHoldSeconds = .6f', 'JointHoldSeconds = 0f')]},
    'crouch-from-lifted-foot': {
        'what': '숙이기를 바닥(최근 가장 낮은 발) 대신 지금 낮은 발에서 잼 (달리며 두 발이 뜨면 숙이기로 오인)',
        'patches': [('MotionClassifier.cs', '(bFoot - bSy) * sizeRatio - (GroundY - ShoulderY)', '(bFoot - bSy) * sizeRatio - (FootY - ShoulderY)')]},
}
