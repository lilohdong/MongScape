"""Joint heights (and hip sideways) over time of a pose recording as a PNG, for setting label boundaries by eye.
python plot_tracks.py rec.pose.csv.gz out.png [from to]"""
import gzip, sys
from PIL import Image, ImageDraw

path, out = sys.argv[1], sys.argv[2]
t0 = float(sys.argv[3]) if len(sys.argv) > 3 else None; t1 = float(sys.argv[4]) if len(sys.argv) > 4 else None
rows = []
for line in (gzip.open(path, 'rt', encoding='utf-8') if path.endswith('.gz') else open(path, encoding='utf-8')):
    if line.startswith('#') or line.startswith('t,'): continue
    c = line.strip().split(',')
    if c[1] != '1': rows.append((float(c[0]), None)); continue
    rows.append((float(c[0]), [(float(c[4 + i * 4]), float(c[5 + i * 4]), float(c[7 + i * 4])) for i in range(33)]))
if t0 is not None: rows = [r for r in rows if t0 <= r[0] <= t1]
T0, T1 = rows[0][0], rows[-1][0]
W, H = 1800, 620
img = Image.new('RGB', (W, H), 'white'); d = ImageDraw.Draw(img)
X = lambda t: 50 + (t - T0) / (T1 - T0) * (W - 70)
Y = lambda y: 20 + y * (H - 160)
tracks = [('nose', [0], (120, 120, 120)), ('shoulders', [11, 12], (0, 0, 0)), ('hips', [23, 24], (217, 72, 15)), ('L knee', [25], (42, 111, 219)), ('R knee', [26], (116, 167, 242)),
          ('L ankle', [27], (43, 138, 62)), ('R ankle', [28], (140, 233, 154)), ('L wrist', [15], (190, 75, 219)), ('R wrist', [16], (229, 153, 247))]
for s in range(int(T0), int(T1) + 1):
    d.line([(X(s), 15), (X(s), H - 140)], fill=(235, 235, 235) if s % 2 else (205, 205, 205)); d.text((X(s) - 6, H - 135), str(s), fill=(90, 90, 90))
for name, idx, col in tracks:
    pts = [(X(t), Y(sum(p[i][1] for i in idx) / len(idx))) for t, p in rows if p]
    d.line(pts, fill=col, width=1)
# Hip centre sideways (mirror view x) in the bottom band.
pts = [(X(t), H - 115 + (sum(p[i][0] for i in (23, 24)) / 2) * 100) for t, p in rows if p]
d.line(pts, fill=(217, 72, 15), width=1); d.text((5, H - 110), 'hip x', fill=(217, 72, 15))
lx = 50
for name, idx, col in tracks: d.line([(lx, H - 12), (lx + 18, H - 12)], fill=col, width=3); d.text((lx + 22, H - 18), name, fill=(40, 40, 40)); lx += 110
img.save(out)
