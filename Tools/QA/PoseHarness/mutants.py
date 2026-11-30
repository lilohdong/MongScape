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
        'patches': [('MotionClassifier.cs', '            if (AnklesSeen && !float.IsNaN(bFoot)) return ((bFoot - bSy) * sizeRatio - (FootY - ShoulderY)) / scale;',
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
}
