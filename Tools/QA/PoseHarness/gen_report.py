# Builds the case list (every synthetic recording: what it imitates, the truth, what the classifier read, pass or not,
# before and after) and the summary numbers used in the docs and the PR.
import csv, collections, json, sys, pathlib
TOOLS = pathlib.Path(__file__).resolve().parent
H = TOOLS.parents[2] / 'Builds/QA/PoseHarness'
meta = {r['name']: r for r in csv.DictReader(open(H / 'meta/cases.csv', encoding='utf-8'))}
def load(tag):
    d = collections.defaultdict(dict)
    for r in csv.DictReader(open(H / (tag + '.md.csv'), encoding='utf-8')):
        d[r['name']][r['action']] = {k: (float(v) if k not in ('name', 'action', 'inrange') else v) for k, v in r.items()}
    return d
after, before = load('final'), load('before')

KO = {'Jump': '점프', 'Crouch': '숙이기', 'SideLeft': '왼쪽 사이드', 'SideRight': '오른쪽 사이드', 'ArmsUp': '만세', 'Cross': 'X', 'Knee': '무릎',
      'Stand': '서 있기', 'Walk': '걷기', 'Run': '달리기', 'Sprint': '전력', 'TooClose': '가까움 안내', 'TooFar': '멂 안내'}
EVENTS = ['Jump', 'Crouch', 'SideLeft', 'SideRight', 'ArmsUp', 'Cross']
PACE = ['Walk', 'Run', 'Sprint', 'Stand']
MOTION = {'Still': '앞뒤 이동 없음', 'InSlow': '천천히 다가옴(4초에 1m, 반복)', 'OutSlow': '천천히 멀어짐(4초에 1m, 반복)', 'InFast': '빠르게 다가옴(0.8초에 0.9m)',
          'OutFast': '빠르게 멀어짐(0.8초에 0.9m)', 'Wander': '앞뒤로 오감(6초 주기, 앞뒤 0.5m)'}
CAMERA = {'Level': '카메라 1m 높이 수평', 'LowUp': '카메라 40cm에서 10도 올려봄', 'HighDown': '카메라 1.9m에서 15도 내려봄'}
PLACE = {'Centre': '가운데', 'Edge': '화면 가장자리 쪽', 'HalfOut': '몸 절반이 화면 밖'}
SCRIPT = {'Moves': '동작 세트: 작은 숙이기, 깊은 스쿼트, 낮은 점프, 높은 점프, 왼쪽과 오른쪽 사이드스텝, 연속 점프 2번, 숙였다 바로 점프',
          'Calm': '가만히 서서 몸 흔들기, 숨쉬기, 팔 긁기, 무게 옮기기, 무릎 풀기 (어떤 동작도 아님)',
          'Run': '제자리 달리기 130걸음 7초, 점프, 전력 175걸음 7초, 점프, 서기',
          'Arms': '만세 3번, X 일시정지 2번, 숙이기, 점프',
          'Swap': '앞사람이 점프와 숙이기를 하고 옆으로 나간 뒤 다른 사람이 보정 없이 들어와 동작 세트'}
GAIT = {'Walk': '제자리 걷기 95걸음/분', 'Jog': '조깅 135걸음/분', 'Shuffle': '무릎을 낮게 들고 빠르게 종종걸음 175걸음/분', 'HighKnee': '무릎 높이 들기 160걸음/분',
        'Sprint': '전력 185걸음/분', 'JogJump': '조깅 135걸음/분 3.5초마다 점프', 'KneeBend': '서서 무릎만 번갈아 굽히기 170회/분 (걸음 0)',
        'HeelRaise': '서서 뒤꿈치만 번갈아 들기 160회/분 (걸음 0)'}
TRUE_SPM = {'Walk': 95, 'Jog': 135, 'Shuffle': 175, 'HighKnee': 160, 'Sprint': 185, 'JogJump': 135, 'KneeBend': 0, 'HeelRaise': 0}

def describe(m):
    who = f"{round(float(m['height']) * 100)}cm"
    if m['script'] == 'Swap': who = m['name'].split('-')[2].replace('to', 'cm에서 ') + 'cm로'
    what = GAIT[m['gait']] if m['script'] == 'Pace' else SCRIPT[m['script']]
    tempo = {'fast': ', 빠르고 작게', 'slow': ', 느리고 크게'}.get(m['tempo'], '') if m['script'] in ('Moves', 'Arms') else ''
    return f"{who}, {m['distance']}m, {MOTION[m['motion']]}, {CAMERA[m['camera']]}, {PLACE[m['placement']]}: {what}{tempo}"

def truth(name, m, lines):
    parts = []
    for a in EVENTS:
        if a in lines and lines[a]['expected'] > 0: parts.append(f"{KO[a]} {int(lines[a]['expected'])}")
    if m['script'] == 'Pace': parts.append(f"분당 {TRUE_SPM[m['gait']]}걸음")
    for a in ('TooClose', 'TooFar'):
        if a in lines and lines[a]['frames'] > 0: parts.append(f"{KO[a]} {lines[a]['frames'] / 30:.1f}초")
    return ', '.join(parts) if parts else '아무 동작 없음'

def judged(lines):
    parts = []
    for a in EVENTS:
        if a not in lines: continue
        l = lines[a]
        if l['expected'] > 0 or l['false'] > 0: parts.append(f"{KO[a]} {int(l['hits'])}/{int(l['expected'])}" + (f" 오인식 {int(l['false'])}" if l['false'] else ''))
    pf = sum(lines[a]['frames'] for a in PACE if a in lines)
    if pf:
        pc = sum(lines[a]['correct'] for a in PACE if a in lines); cs = sum(lines[a]['cadsum'] for a in PACE if a in lines if a != 'Stand')
        moving = sum(lines[a]['frames'] for a in PACE if a in lines and a != 'Stand')
        parts.append(f"걸음 단계 정답 {100 * pc / pf:.0f}%" + (f", 평균 {cs / moving:.0f}걸음/분" if moving else ''))
    for a in ('TooClose', 'TooFar'):
        if a in lines and (lines[a]['frames'] > 0 or lines[a]['false'] > 0):
            fr = lines[a]['frames']; parts.append(f"{KO[a]} {100 * lines[a]['correct'] / fr:.0f}%" if fr else f"{KO[a]} 잘못 {int(lines[a]['false'])}프레임")
    return ', '.join(parts)

def passed(m, lines):
    readable = m['readable'] == '1'
    wrong = sum(lines[a]['false'] for a in EVENTS if a in lines)
    if readable:
        if wrong > 0: return False
        for a in EVENTS:
            if a in lines and lines[a]['hits'] < lines[a]['expected']: return False
        pf = sum(lines[a]['frames'] for a in PACE if a in lines)
        if pf and sum(lines[a]['correct'] for a in PACE if a in lines) / pf < .8: return False
        return True
    off = sum(lines[a]['frames'] for a in ('TooClose', 'TooFar') if a in lines); ok = sum(lines[a]['correct'] for a in ('TooClose', 'TooFar') if a in lines)
    return off > 0 and ok / off >= .7 and wrong <= 2

rows = []
for name, m in meta.items():
    a, b = after.get(name, {}), before.get(name, {})
    rows.append({'name': name, 'readable': m['readable'], 'script': m['script'], 'gait': m['gait'], 'what': describe(m), 'truth': truth(name, m, a),
                 'after': judged(a), 'pass': passed(m, a), 'before': judged(b), 'pass_before': passed(m, b)})
out = pathlib.Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
with open(out / 'cases.csv', 'w', encoding='utf-8-sig', newline='') as f:
    w = csv.writer(f); w.writerow(['케이스', '읽을 수 있는 거리', '흉내 내는 것', '정답', '판정 (바꾼 뒤)', '통과 (바꾼 뒤)', '판정 (바꾸기 전)', '통과 (바꾸기 전)'])
    for r in rows: w.writerow([r['name'], '예' if r['readable'] == '1' else '아니오(안내 아이콘 대상)', r['what'], r['truth'], r['after'], '통과' if r['pass'] else '실패', r['before'], '통과' if r['pass_before'] else '실패'])
json.dump(rows, open(out / 'cases.json', 'w', encoding='utf-8'), ensure_ascii=False)
summary = collections.defaultdict(lambda: [0, 0, 0])
for r in rows:
    k = (r['script'] + (':' + r['gait'] if r['gait'] else ''), r['readable'])
    summary[k][0] += 1; summary[k][1] += r['pass']; summary[k][2] += r['pass_before']
tot = [sum(1 for r in rows), sum(r['pass'] for r in rows), sum(r['pass_before'] for r in rows)]
rd = [r for r in rows if r['readable'] == '1']
print('cases', tot, 'readable', len(rd), sum(r['pass'] for r in rd), sum(r['pass_before'] for r in rd))
for k in sorted(summary): print(k, summary[k])
