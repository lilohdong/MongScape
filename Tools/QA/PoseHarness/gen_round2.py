# Round 2 report (docs/reports/POSE_ROUND2.md): tuning and validation scorecards for develop and rounds 1, 2 and 3, the
# running gaits, the real clip read-out, the deliberate breaks. Reads Builds/QA/PoseHarness/r2-*.md(.csv), mutate.txt and
# Builds/QA/PoseFromVideo/out/seg2-*.csv.
import csv, collections, re, shutil, sys, pathlib
TOOLS = pathlib.Path(__file__).resolve().parent
W = TOOLS.parents[2] / 'Builds/QA/PoseHarness'
V = TOOLS.parents[2] / 'Builds/QA/PoseFromVideo/out'
OUT = pathlib.Path(sys.argv[1])
FIG = OUT / 'pose-round2'
FIG.mkdir(parents=True, exist_ok=True)
sys.path.insert(0, str(TOOLS)); import mutants

KO = {'Jump': '점프', 'Crouch': '숙이기', 'SideLeft': '왼쪽 사이드스텝', 'SideRight': '오른쪽 사이드스텝', 'ArmsUp': '만세', 'Cross': 'X 일시정지',
      'Stand': '서 있기 (걸음 0)', 'Walk': '걷기 단계', 'Run': '달리기 단계', 'Sprint': '전력 단계'}
EVENTS = ['Jump', 'Crouch', 'SideLeft', 'SideRight', 'ArmsUp', 'Cross']
PACE = ['Stand', 'Walk', 'Run', 'Sprint']
BUILDS = [('before', 'develop'), ('prev', '1차 (PR #52 첫 판)'), ('r2', '2차'), ('after', '3차 (검수 뒤)')]
# Score files: develop and round 1 from the second round's runs; round 2 (a236b95) and round 3 from the third round's.
FILES = {'before': 'r2-{}-before', 'prev': 'r2-{}-prev', 'r2': 'r3-{}-r2', 'after': 'r3-{}-after'}

def rows(tag): return [r for r in csv.DictReader(open(W / (tag + '.md.csv'), encoding='utf-8'))]
def build_rows(set_name, b): return rows(FILES[b].format(set_name))
def tot(rs):
    t = collections.defaultdict(collections.Counter)
    for r in rs:
        for k in ('expected', 'hits', 'false', 'frames', 'correct', 'cadsum', 'errsum', 'errframes', 'delaysum'): t[r['action']][k] += float(r[k])
    return t

def table(set_name):
    data = {b: build_rows(set_name, b) for b, _ in BUILDS}
    readable = {b: [r for r in data[b] if r['inrange'] == '1'] for b in data}
    t = {b: tot(readable[b]) for b in data}
    n = len({r['name'] for r in readable['after']})
    out = [f'| 항목 ({n}개, 읽을 수 있는 거리) | ' + ' | '.join(name for _, name in BUILDS) + ' |', '| --- |' + ' ---: |' * len(BUILDS)]
    for a in EVENTS:
        cells = []
        for b, _ in BUILDS:
            c = t[b][a]
            cells.append(f"{100 * c['hits'] / c['expected']:.1f}% (오인식 {int(c['false'])})" if c['expected'] else '-')
        out.append(f'| {KO[a]} | ' + ' | '.join(cells) + ' |')
    for a in PACE:
        cells = []
        for b, _ in BUILDS:
            c = t[b][a]
            err = f", 오차 {c['errsum'] / c['errframes']:.1f}" if c['errframes'] else ''
            cells.append(f"{100 * c['correct'] / c['frames']:.1f}%{err}" if c['frames'] else '-')
        out.append(f'| {KO[a]} | ' + ' | '.join(cells) + ' |')
    cells = []
    for b, _ in BUILDS:
        f = sum(t[b][a]['frames'] for a in PACE); c = sum(t[b][a]['correct'] for a in PACE)
        e = sum(t[b][a]['errsum'] for a in PACE); ef = sum(t[b][a]['errframes'] for a in PACE)
        cells.append(f'{100 * c / f:.1f}%, 오차 {e / ef:.1f}')
    out.append('| 걸음 단계 전체 (프레임), 분당 걸음 오차 | ' + ' | '.join(cells) + ' |')
    cells = []
    for b, _ in BUILDS:
        cells.append(str(int(sum(t[b][a]['false'] for a in EVENTS))))
    out.append('| 오인식 합계 | ' + ' | '.join(cells) + ' |')
    cells = []
    for b, _ in BUILDS:
        icon = sum(float(r['correct']) + float(r['false']) for r in readable[b] if r['action'] in ('TooClose', 'TooFar'))
        cells.append(f'{int(icon)}프레임')
    out.append('| 거리 아이콘이 켜진 프레임 | ' + ' | '.join(cells) + ' |')
    return '\n'.join(out) + '\n'

def gaits(set_name):
    stage = {'Walk': 'Walk', 'Jog': 'Run', 'Shuffle': 'Sprint', 'HighKnee': 'Sprint', 'Sprint': 'Sprint', 'JogJump': 'Run', 'KneeBend': 'Stand', 'HeelRaise': 'Stand'}
    names = {'Walk': '걷기 95', 'Jog': '조깅 135', 'Shuffle': '종종걸음 178 (무릎 낮게)', 'HighKnee': '무릎 높이 165', 'Sprint': '전력 185', 'JogJump': '조깅 중 점프', 'KneeBend': '서서 무릎만 굽히기 (0)', 'HeelRaise': '서서 뒤꿈치만 들기 (0)'}
    out = ['| 걸음새 (정답 분당 걸음) | ' + ' | '.join(name for _, name in BUILDS) + ' |', '| --- |' + ' ---: |' * len(BUILDS)]
    data = {b: build_rows(set_name, b) for b, _ in BUILDS}
    for g in stage:
        cells = []
        for b, _ in BUILDS:
            sel = [r for r in data[b] if r['inrange'] == '1' and f'-pace-{g.lower()}-' in r['name'] and r['action'] in PACE]
            f = sum(float(r['frames']) for r in sel); c = sum(float(r['correct']) for r in sel)
            e = sum(float(r['errsum']) for r in sel); ef = sum(float(r['errframes']) for r in sel)
            cells.append(f'{100 * c / f:.0f}%, 오차 {e / ef:.1f}' if f else '-')
        out.append(f'| {names[g]} | ' + ' | '.join(cells) + ' |')
    return '\n'.join(out) + '\n'

def seeds():
    out = ['| 기존 합성 8개 | ' + ' | '.join(name for _, name in BUILDS) + ' |', '| --- |' + ' ---: |' * len(BUILDS)]
    data = {b: [r for r in build_rows('train', b) if r['inrange'] == 's'] for b, _ in BUILDS}
    t = {b: tot(data[b]) for b in data}
    for a in ['Jump', 'Crouch', 'Knee', 'SideLeft', 'SideRight'] + PACE:
        cells = []
        for b, _ in BUILDS:
            c = t[b][a]
            if a in PACE: cells.append(f"{100 * c['correct'] / c['frames']:.1f}%" if c['frames'] else '-')
            else: cells.append(f"{100 * c['hits'] / c['expected']:.0f}% (오인식 {int(c['false'])})" if c['expected'] else '-')
        out.append(f"| {KO.get(a, '무릎 들기(계단)')} | " + ' | '.join(cells) + ' |')
    return '\n'.join(out) + '\n'

def clip():
    runs = [list(csv.DictReader(open(V / f, encoding='utf-8'))) for f in ('seg2-prev.csv', 'seg3-r2.csv', 'seg3-after.csv')]
    def read(r):
        parts = []
        for k, ko in (('jumps', '점프'), ('crouches', '숙이기 시작'), ('left', '왼쪽'), ('right', '오른쪽'), ('arms_up', '만세'), ('x', 'X')):
            if float(r[k]) > 0: parts.append(f'{ko} {int(float(r[k]))}')
        if float(r['crouch_share']) > .05: parts.append(f"숙인 채 {float(r['crouch_share']) * 100:.0f}%")
        st = max(('standing', 'walk', 'run', 'sprint'), key=lambda k: float(r[k]))
        parts.append(f"분당 {r['mean_spm']}걸음, 주로 {dict(standing='서 있음', walk='걷기', run='달리기', sprint='전력')[st]}")
        return ', '.join(parts)
    out = ['| 구간 | 시각(초) | 1차 판정 | 2차 판정 | 3차 판정 |', '| --- | --- | --- | --- | --- |']
    for a, b, c in zip(*runs): out.append(f"| {c['segment']} | {c['start']}~{c['end']} | {read(a)} | {read(b)} | {read(c)} |")
    return '\n'.join(out) + '\n'

def breaks():
    lines = open(W / 'mutate.txt', encoding='utf-8').read().splitlines()
    out = [f"원본: {lines[0].replace('TESTS: ', '').replace('passed', '통과').replace('failed', '실패')}", '', '| 일부러 망가뜨린 것 | 실패한 테스트 수 |', '| --- | ---: |']
    for key, info in mutants.MUTANTS.items():
        txt = open(W / f'mut-{key}.txt', encoding='utf-8', errors='replace').read().splitlines()
        last = [l for l in txt if l.startswith('TESTS:')][-1]
        out.append(f"| {info['what']} | {re.search(r'(\d+) failed', last).group(1)} |")
    return '\n'.join(out) + '\n'

for src, dst in [('dump4/matrix-pace-jog-170-28-still-lowup-centre.strip.png', 'jog-strip.png'), ('dump4/track-jog-170-28-still-lowup-centre.png', 'jog-track.png'),
                 ('dump4/matrix-pace-shuffle-130-22-still-lowup-centre.strip.png', 'shuffle-strip.png'), ('dump4/track-shuffle-130-22-still-lowup-centre.png', 'shuffle-track.png'),
                 ('dump4/matrix-pace-kneebend-170-22-still-level-centre.strip.png', 'kneebend-strip.png'), ('dump4/track-kneebend-170-22-still-level-centre.png', 'kneebend-track.png')]:
    shutil.copy(W / src, FIG / dst)
for src, dst in [('tracks-a.png', 'owner-clip-0-40s.png'), ('tracks-b.png', 'owner-clip-38-79s.png'), ('clip-run-17.9.png', 'clip-run-17.9.png'), ('clip-jump-27.9.png', 'clip-jump-27.9.png'),
                 ('clip-runstart-7.9.png', 'clip-runstart-7.9.png'), ('clip-smalljog-67.png', 'clip-smalljog-67.png'), ('clip-tracks-17-21.png', 'clip-tracks-17-21.png'), ('clip-tracks-27-30.png', 'clip-tracks-27-30.png')]:
    shutil.copy(V / src, FIG / dst)

text = open(TOOLS / 'round2_template.md', encoding='utf-8').read()
for key, value in {'TRAIN': table('train'), 'VAL': table('val'), 'GAIT_TRAIN': gaits('train'), 'GAIT_VAL': gaits('val'), 'SEEDS': seeds(), 'CLIP': clip(), 'BREAKS': breaks()}.items():
    text = text.replace('{{' + key + '}}', value)
open(OUT / 'POSE_ROUND2.md', 'w', encoding='utf-8', newline='\n').write(text)
print('written', OUT / 'POSE_ROUND2.md')
