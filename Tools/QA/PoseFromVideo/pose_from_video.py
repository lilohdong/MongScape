"""Phone or webcam clip -> Mongscape pose recording (joint coordinates only, never images).

Runs MediaPipe's BlazePose full landmark model (the model family the game runs in Unity, docs/BODY_TRACKING.md) over a
video and writes <name>.pose.csv.gz in the game's recording format (docs/POSE_RECORDINGS.md), plus <name>.labels.csv.

  python pose_from_video.py clip.mp4 --out Tools/QA/PoseRecordings/team --name owner-jog --frame crop --mirrored
     --person owner --note "phone portrait"

--frame: crop (cut the middle of the picture to the game's 4:3 landscape), pad (put the whole picture on a 4:3 canvas
         with black sides), none (keep the clip's own shape).
--mirrored: the clip is already a mirror image (front camera). The game's landmarks are mirror-view with anatomical
         left and right, so a mirrored clip is flipped back before the model and flipped again after.
Labels: --labels-from-name reads the file name: jog.mp4 -> run, crouch10.mp4 -> 10 crouches (count-only scoring: the
         scorecard counts how many of the 10 it found), side_left5.mp4, jump8.mp4, kneebend.mp4 (standing, 0 steps). The
         first 3 s are left for the calibration (stand still). Otherwise an empty labels file to fill in by hand.
Needs: pip install mediapipe opencv-python; the model is downloaded to --model on first use.
"""
import argparse, gzip, os, re, sys, urllib.request
import cv2
import mediapipe as mp

MODEL_URL = 'https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_full/float16/latest/pose_landmarker_full.task'
NAMES = {'stand': 'stand', 'walk': 'walk', 'jog': 'run', 'run': 'run', 'sprint': 'sprint', 'shuffle': 'sprint', 'highknee': 'run',
         'kneebend': 'stand', 'heelraise': 'stand', 'jump': 'jump', 'crouch': 'crouch', 'side_left': 'side_left', 'side_right': 'side_right',
         'arms_up': 'arms_up', 'cross': 'cross'}


def labels_from_name(name, seconds):
    m = re.match(r'([a-z_]+?)(\d+)?(?:[-_.].*)?$', name.lower())
    if not m or m.group(1) not in NAMES: return []
    action, count = NAMES[m.group(1)], m.group(2)
    start = 3.0
    if action in ('stand', 'walk', 'run', 'sprint'):
        return [f'{action},{start},{seconds:.2f}' + (f',{count}' if count and action != 'stand' else '')]
    return [f'{action},{start},{seconds:.2f},{count or 1}']


def frame_to_input(frame, mode, mirrored):
    if mirrored: frame = cv2.flip(frame, 1)
    h, w = frame.shape[:2]
    if mode == 'crop':
        if w / h < 4 / 3:
            ch = int(round(w * 3 / 4)); y0 = (h - ch) // 2; frame = frame[y0:y0 + ch]
        else:
            cw = int(round(h * 4 / 3)); x0 = (w - cw) // 2; frame = frame[:, x0:x0 + cw]
    elif mode == 'pad':
        if w / h < 4 / 3:
            cw = int(round(h * 4 / 3)); pad = (cw - w) // 2; frame = cv2.copyMakeBorder(frame, 0, 0, pad, cw - w - pad, cv2.BORDER_CONSTANT, value=(0, 0, 0))
        else:
            ch = int(round(w * 3 / 4)); pad = (ch - h) // 2; frame = cv2.copyMakeBorder(frame, pad, ch - h - pad, 0, 0, cv2.BORDER_CONSTANT, value=(0, 0, 0))
    return frame


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('video'); ap.add_argument('--out', required=True); ap.add_argument('--name')
    ap.add_argument('--frame', choices=['crop', 'pad', 'none'], default='none'); ap.add_argument('--mirrored', action='store_true')
    ap.add_argument('--person', default=''); ap.add_argument('--note', default=''); ap.add_argument('--labels-from-name', action='store_true')
    ap.add_argument('--model', default=os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../../Builds/QA/PoseFromVideo/models/pose_landmarker_full.task'))
    ap.add_argument('--detection', type=float, default=.55, help='detection confidence (the game uses 0.55)')
    a = ap.parse_args()
    if not os.path.exists(a.model):
        os.makedirs(os.path.dirname(a.model), exist_ok=True); urllib.request.urlretrieve(MODEL_URL, a.model)
    name = a.name or os.path.splitext(os.path.basename(a.video))[0]
    BaseOptions, vision = mp.tasks.BaseOptions, mp.tasks.vision
    options = vision.PoseLandmarkerOptions(base_options=BaseOptions(model_asset_path=a.model), running_mode=vision.RunningMode.VIDEO,
                                           num_poses=1, min_pose_detection_confidence=a.detection, min_pose_presence_confidence=.5, min_tracking_confidence=.5)
    cap = cv2.VideoCapture(a.video)
    fps = cap.get(cv2.CAP_PROP_FPS) or 30
    os.makedirs(a.out, exist_ok=True)
    rows, t, aspect, size = [], 0.0, 4 / 3, None
    with vision.PoseLandmarker.create_from_options(options) as model:
        i = 0
        while True:
            ok, frame = cap.read()
            if not ok: break
            img = frame_to_input(frame, a.frame, a.mirrored)
            h, w = img.shape[:2]; aspect = w / h; size = (w, h)
            t = i / fps
            result = model.detect_for_video(mp.Image(image_format=mp.ImageFormat.SRGB, data=cv2.cvtColor(img, cv2.COLOR_BGR2RGB)), int(t * 1000))
            if result.pose_landmarks:
                lm = result.pose_landmarks[0]
                ys = [p.y for p in lm]
                scale = max(.05, min(1, max(ys) - min(ys)))
                # The game's landmarks are mirror-view: x = 1 - u of the camera picture.
                cells = [f'{t:.4f}', '1', f'{aspect:.4f}', f'{scale:.4f}'] + [f'{1 - p.x:.4f},{p.y:.4f},{p.z:.3f},{p.visibility:.3f}' for p in lm]
            else:
                cells = [f'{t:.4f}', '0', f'{aspect:.4f}', '0.5']
            rows.append(','.join(cells)); i += 1
    header = ['# mongscape-pose 1', '# source=webcam', '# style=FullBody', f'# camera={size[0]}x{size[1]}@{round(fps)}', '# device=video:' + os.path.basename(a.video),
              '# model=mediapipe-pose_landmarker_full', f'# frame={a.frame}', f'# person={a.person}', f'# note={a.note}',
              't,has,aspect,scale,' + ','.join(f'x{k},y{k},z{k},v{k}' for k in range(33))]
    with gzip.open(os.path.join(a.out, name + '.pose.csv.gz'), 'wt', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(header + rows) + '\n')
    labels_path = os.path.join(a.out, name + '.labels.csv')
    if not os.path.exists(labels_path):
        with open(labels_path, 'w', encoding='utf-8', newline='\n') as f:
            f.write('# action,start,end[,count]\n' + ''.join(l + '\n' for l in (labels_from_name(name, t) if a.labels_from_name else [])))
    print(f'{name}: {len(rows)} frames, {sum(1 for r in rows if r.split(",")[1] == "1")} with a body, {t:.1f} s')


if __name__ == '__main__':
    main()
