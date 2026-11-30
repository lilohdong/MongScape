# 영상에서 관절 녹화 만들기

휴대폰이나 카메라로 찍은 영상을 MediaPipe BlazePose 전신(full) 모델로 돌려 게임의 관절 녹화 형식(`.pose.csv.gz`)과 라벨 파일로 바꿉니다. 영상과 사진은 저장소에 넣지 않고 관절 좌표만 넣습니다. 쓰는 법과 옵션은 [관절 녹화와 인식 점수표](../../../docs/POSE_RECORDINGS.md#휴대폰이나-카메라-영상에서-녹화-만들기).

| 파일 | 하는 일 |
| --- | --- |
| `pose_from_video.py` | 영상 -> `.pose.csv.gz` + `.labels.csv` (`--frame pad/crop/none`, `--mirrored`, `--labels-from-name`) |
| `plot_tracks.py` | 녹화의 관절 높이와 엉덩이 좌우 위치 궤적 그림 (라벨 경계 정하기) |

준비(한 번): `uv venv Builds/QA/PoseFromVideo/venv` 후 `uv pip install --python Builds/QA/PoseFromVideo/venv/Scripts/python.exe mediapipe opencv-python` (또는 `pip install mediapipe opencv-python`). 모델은 `Builds/QA/PoseFromVideo/models/`에 처음 쓸 때 받습니다.

게임은 Unity 안에서 같은 BlazePose 계열 ONNX 모델과 자체 검출, 영역 추적을 씁니다. 이 도구는 MediaPipe 파이썬의 영상 모드라 검출과 추적 구현은 다르지만 랜드마크 모델과 33개 관절, 좌표계(거울 기준 x, 아래로 커지는 y)는 같습니다.
