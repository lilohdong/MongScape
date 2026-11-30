# Draws evidence that the synthetic bodies move like people: stick figures at a few moments of an action, seen through
# the same camera picture the game gets, and the joint heights over time with the labels shaded. Plain SVG, no libraries.
import csv, sys, pathlib, html

BONES = [(11, 12), (11, 13), (13, 15), (12, 14), (14, 16), (11, 23), (12, 24), (23, 24), (23, 25), (25, 27), (24, 26), (26, 28), (0, 11), (0, 12), (27, 31), (28, 32)]

def load(path):
    frames = []
    meta = {}
    for line in open(path, encoding='utf-8'):
        line = line.strip()
        if not line or line.startswith('t,'): continue
        if line.startswith('#'):
            if '=' in line: k, v = line[1:].split('=', 1); meta[k.strip()] = v.strip()
            continue
        c = line.split(',')
        t, has, aspect = float(c[0]), c[1] == '1', float(c[2])
        pts = None
        if has: pts = [(float(c[4 + i * 4]), float(c[5 + i * 4]), float(c[7 + i * 4])) for i in range(33)]
        frames.append((t, aspect, pts))
    return frames, meta

def labels(path):
    out = []
    for line in open(path, encoding='utf-8'):
        line = line.strip()
        if not line or line.startswith('#'): continue
        c = line.split(',')
        out.append((c[0], float(c[1]), float(c[2]), int(c[3]) if len(c) > 3 else 1))
    return out

def at(frames, t):
    return min(frames, key=lambda f: abs(f[0] - t))

def figure_svg(frame, w=150, label=''):
    t, aspect, pts = frame
    h = w / aspect
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h + 18:.0f}" viewBox="0 0 {w} {h + 18:.0f}">',
             f'<rect x="0.5" y="0.5" width="{w - 1}" height="{h - 1:.1f}" fill="#f4f1ea" stroke="#999"/>']
    if pts:
        P = lambda i: (pts[i][0] * w, pts[i][1] * h)
        for a, b in BONES:
            if pts[a][2] < .5 or pts[b][2] < .5: dash = ' stroke-dasharray="3 3" stroke-opacity=".35"'
            else: dash = ''
            (x1, y1), (x2, y2) = P(a), P(b)
            colour = '#2a6fdb' if a in (23, 24, 25, 26, 27, 28) or b in (25, 26, 27, 28, 31, 32) else '#333'
            parts.append(f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{colour}" stroke-width="2.2" stroke-linecap="round"{dash}/>')
        x, y = P(0); parts.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{w * .03:.1f}" fill="#333"/>')
    else:
        parts.append(f'<text x="{w / 2}" y="{h / 2}" font-size="11" text-anchor="middle" fill="#999">사람 없음</text>')
    parts.append(f'<text x="{w / 2}" y="{h + 13:.0f}" font-size="11" text-anchor="middle" fill="#444">{html.escape(label)}</text>')
    parts.append('</svg>')
    return ''.join(parts)

TRACKS = [('코', [0], '#888'), ('어깨', [11, 12], '#333'), ('엉덩이', [23, 24], '#d9480f'), ('무릎 왼', [25], '#2a6fdb'), ('무릎 오', [26], '#74a7f2'), ('발목 왼', [27], '#2b8a3e'), ('발목 오', [28], '#8ce99a')]
SHADE = {'jump': '#ffe066', 'crouch': '#ffa8a8', 'side_left': '#b2f2bb', 'side_right': '#a5d8ff', 'arms_up': '#e5dbff', 'cross': '#fcc2d7',
         'walk': '#e9ecef', 'run': '#dee2e6', 'sprint': '#ced4da', 'stand': '#f8f9fa', 'too_close': '#ff8787', 'too_far': '#91a7ff'}

def track_svg(frames, labs, w=760, h=200):
    t0, t1 = frames[0][0], frames[-1][0]
    X = lambda t: 40 + (t - t0) / (t1 - t0) * (w - 50)
    Y = lambda y: 10 + y * (h - 30)
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">', f'<rect width="{w}" height="{h}" fill="#fff"/>']
    for name, a, b, _ in labs:
        if name in ('too_close', 'too_far'):
            parts.append(f'<rect x="{X(a):.1f}" y="{h - 16}" width="{max(1, X(b) - X(a)):.1f}" height="6" fill="{SHADE[name]}"/>')
        elif name in SHADE:
            parts.append(f'<rect x="{X(a):.1f}" y="10" width="{max(1, X(b) - X(a)):.1f}" height="{h - 30}" fill="{SHADE[name]}" fill-opacity=".55"/>')
            parts.append(f'<text x="{X(a) + 2:.1f}" y="20" font-size="9" fill="#555">{name}</text>')
    for name, idx, colour in TRACKS:
        pts = []
        for t, aspect, p in frames:
            if p is None: continue
            pts.append(f'{X(t):.1f},{Y(sum(p[i][1] for i in idx) / len(idx)):.1f}')
        parts.append(f'<polyline fill="none" stroke="{colour}" stroke-width="1.3" points="{" ".join(pts)}"/>')
    parts.append(f'<line x1="40" y1="{Y(0):.0f}" x2="{w - 10}" y2="{Y(0):.0f}" stroke="#bbb"/><line x1="40" y1="{Y(1):.0f}" x2="{w - 10}" y2="{Y(1):.0f}" stroke="#bbb"/>')
    parts.append(f'<text x="2" y="{Y(0) + 4:.0f}" font-size="9" fill="#777">화면 위</text><text x="2" y="{Y(1):.0f}" font-size="9" fill="#777">화면 아래</text>')
    for s in range(int(t0), int(t1) + 1, 5): parts.append(f'<text x="{X(s):.1f}" y="{h - 2}" font-size="9" fill="#777">{s}s</text>')
    lx = 60
    for name, idx, colour in TRACKS:
        parts.append(f'<line x1="{lx}" y1="{h - 22}" x2="{lx + 14}" y2="{h - 22}" stroke="{colour}" stroke-width="2"/><text x="{lx + 17}" y="{h - 19}" font-size="9" fill="#333">{name}</text>'); lx += 70
    parts.append('</svg>')
    return ''.join(parts)

if __name__ == '__main__':
    folder = pathlib.Path(sys.argv[1]); out = pathlib.Path(sys.argv[2]); out.mkdir(parents=True, exist_ok=True)
    picks = [l.split('|') for l in open(sys.argv[3], encoding='utf-8').read().strip().splitlines()]
    index = []
    for name, title, moments in picks:
        frames, meta = load(folder / (name + '.pose.csv'))
        labs = labels(folder / (name + '.labels.csv'))
        strip = []
        for m in moments.split(';'):
            what, t = m.split('@'); strip.append(figure_svg(at(frames, float(t)), label=what + ' ' + t + 's'))
        (out / (name + '.track.svg')).write_text(track_svg(frames, labs), encoding='utf-8')
        # The moments side by side in one picture.
        inner, x, h = [], 0, 0
        for s in strip:
            import re
            w = float(re.search(r'width="([\d.]+)"', s).group(1)); h = float(re.search(r'height="([\d.]+)"', s).group(1))
            inner.append(f'<g transform="translate({x},0)">' + re.sub(r'^<svg[^>]*>|</svg>$', '', s) + '</g>'); x += w + 8
        (out / (name + '.strip.svg')).write_text(f'<svg xmlns="http://www.w3.org/2000/svg" width="{x:.0f}" height="{h:.0f}" viewBox="0 0 {x:.0f} {h:.0f}">' + ''.join(inner) + '</svg>', encoding='utf-8')
        index.append((name, title, len(strip)))
    with open(out / 'index.txt', 'w', encoding='utf-8') as f:
        for name, title, n in index: f.write(f'{name}|{title}|{n}\n')


def strip_png(frames_at, path, w=220, labels=None):
    # The same stick figures as PNG (Pillow), for viewing without an SVG renderer.
    from PIL import Image, ImageDraw
    n = len(frames_at)
    t0, aspect, _ = frames_at[0]
    h = int(w / aspect)
    img = Image.new('RGB', (n * (w + 8), h + 18), 'white')
    d = ImageDraw.Draw(img)
    for k, (t, aspect, pts) in enumerate(frames_at):
        ox = k * (w + 8)
        d.rectangle([ox, 0, ox + w - 1, h - 1], fill=(244, 241, 234), outline=(153, 153, 153))
        if pts:
            P = lambda i: (ox + pts[i][0] * w, pts[i][1] * h)
            for a, b in BONES:
                faint = pts[a][2] < .5 or pts[b][2] < .5
                colour = (42, 111, 219) if a in (23, 24, 25, 26, 27, 28) or b in (25, 26, 27, 28, 31, 32) else (51, 51, 51)
                if faint: colour = (200, 200, 200)
                d.line([P(a), P(b)], fill=colour, width=3)
            x, y = P(0); d.ellipse([x - 4, y - 4, x + 4, y + 4], fill=(51, 51, 51))
        if labels: d.text((ox + 4, h + 3), labels[k], fill=(60, 60, 60))
    img.save(path)


if __name__ == '__main__' and len(sys.argv) > 4 and sys.argv[4] == 'png':
    folder = pathlib.Path(sys.argv[1]); out = pathlib.Path(sys.argv[2])
    for name, title, moments in [l.split('|') for l in open(sys.argv[3], encoding='utf-8').read().strip().splitlines()]:
        frames, meta = load(folder / (name + '.pose.csv'))
        ms = [m.split('@') for m in moments.split(';')]
        strip_png([at(frames, float(t)) for _, t in ms], out / (name + '.strip.png'), labels=[a + ' ' + t + 's' for a, t in ms])
