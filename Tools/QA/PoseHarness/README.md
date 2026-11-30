# 포즈 판정 작업대 (Unity 없이)

`Unity/Assets/Game/Domain`의 판정 코드(UnityEngine을 쓰지 않음)와 가짜 녹화 생성기, 몸동작 EditMode 테스트 일부를 Unity에 들어 있는 C# 컴파일러로 바로 묶어 돌립니다. 860개 가짜 녹화 전체를 약 10초에 채점하므로 판정 값을 바꿔 보며 비교할 때 씁니다. 결과는 언제나 Unity 테스트(`SyntheticPoseMatrixTests`, `PoseScorecardTests`)로 다시 확인합니다. 자세한 설명은 [관절 녹화와 인식 점수표](../../../docs/POSE_RECORDINGS.md#극단-가짜-녹화-세트-2026-11-30).

필요한 것: Unity 6000.3.10f1 설치(컴파일러와 .NET 런타임을 거기서 씀, 다른 위치면 `MONGSCAPE_UNITY_DATA=<Editor/Data 경로>`), Python 3, Git Bash. 출력은 모두 `Builds/QA/PoseHarness/`(커밋 안 함)에 갑니다.

| 명령 | 하는 일 |
| --- | --- |
| `bash run.sh [이름]` | 바꾸기 전(develop `bbce2fd`의 판정)과 지금 판정으로 합성 8개와 860개를 채점해 `before.md`, `<이름>.md`와 케이스별 CSV를 씀 |
| `bash mutate.sh` | 지금 코드로 테스트를 돌린 뒤, `mutants.py`의 일부러 망가뜨린 판정마다 다시 돌려 테스트가 실패하는지 확인 |
| `bash score.sh <after/prev/before> <이름> [train/val/both]` | 한 판정을 튜닝용(기본) 또는 검증용 세트로 채점. `prev`는 1차 판(PR #52 첫 판, `aa42768`) |
| `POSE_TUNE="AnkleStepLift=.2;JumpRise=.13" bash score.sh after 시험` | 기준값을 바꿔 채점(튜닝할 때). 검증용은 튜닝을 마친 뒤에만 |
| `dotnet harness.dll segments <녹화> <구간.csv> <결과.csv>` | 실제 영상 같은 긴 녹화를 구간별로 무엇을 읽었는지(점프, 숙이기, 좌우, 만세, X, 분당 걸음과 단계) |
| `python gen_round2.py docs/reports` | 2차 튜닝 보고(`docs/reports/POSE_ROUND2.md`)를 점수 파일에서 다시 씀 |
| `bash make_report.sh` | 위 둘과 케이스 목록, 막대 사람 그림을 만들어 `docs/reports/POSE_EXTREME_SYNTHETIC.md`를 새로 씀 |
| `dotnet harness.dll trace <케이스> <시작초> <끝초>` (`Builds/QA/PoseHarness/out/after`에서) | 한 녹화의 프레임별 판정 값(몸 크기, 무릎 각도, 숙임, 상승, 상승 속도, 크기 변화, 지평선, 기준 상태, 분당 걸음) |
| `dotnet harness.dll list <글자>` | 이름에 그 글자가 든 케이스 목록 |
| `dotnet harness.dll seedlabels <Tools/QA/PoseRecordings/synthetic>` | 합성 8개 녹화(`.pose.csv.gz`)와 라벨을 생성기에서 다시 씀 (Unity의 `MONGSCAPE_WRITE_POSE_SEEDS=1`과 같은 결과) |

| 파일 | 내용 |
| --- | --- |
| `build.py` | 컴파일 (`after`, `before`, `mut-<이름>`) |
| `Main.cs`, `Debug.cs` | 채점, 표, 추적, 덤프, 테스트 실행 |
| `mutants.py` | 일부러 망가뜨릴 판정 목록 |
| `figures.py`, `picks.txt` | 막대 사람 그림과 관절 궤적(SVG), 고른 케이스와 순간 |
| `gen_report.py`, `gen_md.py` | 케이스 목록 CSV와 보고서 |
