import csv, collections, json, pathlib, re, shutil, sys
TOOLS = pathlib.Path(__file__).resolve().parent
H = TOOLS.parents[2] / 'Builds/QA/PoseHarness'
sys.path.insert(0, str(TOOLS)); import mutants
OUT = pathlib.Path(sys.argv[1])            # docs/reports
FIG = OUT / 'pose-extreme-figures'
KO = {'Jump': '점프', 'Crouch': '숙이기', 'SideLeft': '왼쪽 사이드스텝', 'SideRight': '오른쪽 사이드스텝', 'ArmsUp': '만세', 'Cross': 'X 일시정지', 'Knee': '무릎 들기(계단)',
      'Stand': '서 있기 (걸음 0)', 'Walk': '걷기 단계', 'Run': '달리기 단계', 'Sprint': '전력 단계', 'TooClose': '너무 가까움 아이콘', 'TooFar': '너무 멂 아이콘'}
ORDER = ['Jump', 'Crouch', 'SideLeft', 'SideRight', 'ArmsUp', 'Cross', 'Knee', 'Stand', 'Walk', 'Run', 'Sprint', 'TooClose', 'TooFar']
EVENTS = {'Jump', 'Crouch', 'SideLeft', 'SideRight', 'ArmsUp', 'Cross', 'Knee'}

def rows(tag):
    return list(csv.DictReader(open(H / (tag + '.md.csv'), encoding='utf-8')))
def total(rs, pred=lambda r: True):
    t = collections.defaultdict(lambda: collections.Counter())
    for r in rs:
        if not pred(r): continue
        for k in ('expected', 'hits', 'false', 'frames', 'correct', 'cadsum', 'errsum', 'errframes', 'delaysum'):
            t[r['action']][k] += float(r[k])
    return t
def cell(t, a):
    if a not in t: return '-', '-', '-'
    c = t[a]
    if a in EVENTS:
        acc = f"{100 * c['hits'] / c['expected']:.1f}% ({int(c['hits'])}/{int(c['expected'])})" if c['expected'] else '-'
        delay = f"{c['delaysum'] / c['hits']:.2f}초" if c['hits'] else ''
        return acc, str(int(c['false'])), delay
    acc = f"{100 * c['correct'] / c['frames']:.1f}%" if c['frames'] else '-'
    if a in ('TooClose', 'TooFar'): return acc, f"{int(c['false'])}프레임", ''
    err = f"{c['errsum'] / c['errframes']:.1f}" if c['errframes'] else ''
    return acc, '', err
def table(tb, ta, title):
    out = [f'### {title}', '', '| 항목 | 바꾸기 전 | 바꾼 뒤 | 오인식 전 | 오인식 뒤 | 반응 지연 또는 걸음 오차 (전 / 뒤) |', '| --- | ---: | ---: | ---: | ---: | ---: |']
    for a in ORDER:
        if a not in tb and a not in ta: continue
        b, f = cell(tb, a), cell(ta, a)
        out.append(f'| {KO[a]} | {b[0]} | {f[0]} | {b[1]} | {f[1]} | {b[2]} / {f[2]} |')
    return '\n'.join(out) + '\n'

B, A = rows('before'), rows('final')
readable = {r['name'] for r in A if r['inrange'] == '1'}
parts = []
parts.append('''# 극단 가짜 녹화로 본 동작 인식 (2026-11-30)

[합성] 아래 숫자는 모두 스크립트로 만든 3D 막대 사람(`SyntheticPoseMatrix`)과 기존 합성 녹화 8개에서 나온 값입니다. 판정 규칙이 대본대로 움직이는 몸을 어떻게 읽는지 보여 줄 뿐, 실제 사람 인식 정확도가 아닙니다. 만드는 방법과 축은 [관절 녹화와 인식 점수표](../POSE_RECORDINGS.md#극단-가짜-녹화-세트-2026-11-30), 바뀐 판정은 [몸동작 인식](../BODY_TRACKING.md#거리와-자동-기준-2026-11-30)을 보세요.

"바꾸기 전"은 `bbce2fd`(develop)의 `MotionClassifier`를 같은 점수표 코드로 돌린 값입니다. 그때는 거리 아이콘이 없었으므로 아이콘 정답률은 0%입니다.
''')
parts.append('## 점수표 전후\n')
parts.append(table(total([r for r in B if r['name'].startswith('synthetic-')] or []), total([r for r in A if r['name'].startswith('synthetic-')] or []), '기존 합성 녹화 8개') if any(r['name'].startswith('synthetic-') for r in A) else '')
parts.append(table(total(B, lambda r: r['name'] in readable), total(A, lambda r: r['name'] in readable), f'극단 세트 중 읽을 수 있는 거리 {len(readable)}개 (몸 전체가 90% 이상 화면 안에 충분히 크게)'))
parts.append(table(total(B), total(A), '극단 세트 전체 860개 (너무 가깝거나 멀거나 반쯤 나간 경우 포함)'))
open(OUT / '_tables.md', 'w', encoding='utf-8').write('\n'.join(parts))
print('\n'.join(parts))

# ---- running in place, per gait (readable) ----
meta = {r['name']: r for r in csv.DictReader(open(H / 'meta/cases.csv', encoding='utf-8'))}
TRUE = {'Walk': 95, 'Jog': 135, 'Shuffle': 175, 'HighKnee': 160, 'Sprint': 185, 'JogJump': 135, 'KneeBend': 0, 'HeelRaise': 0}
GNAME = {'Walk': '걷기', 'Jog': '조깅', 'Shuffle': '종종걸음 (무릎 낮게, 빠르게)', 'HighKnee': '무릎 높이 들기', 'Sprint': '전력', 'JogJump': '조깅 중 점프', 'KneeBend': '서서 무릎만 굽히기', 'HeelRaise': '서서 뒤꿈치만 들기'}
STAGE = {'Walk': 'Walk', 'Jog': 'Run', 'Shuffle': 'Sprint', 'HighKnee': 'Sprint', 'Sprint': 'Sprint', 'JogJump': 'Run', 'KneeBend': 'Stand', 'HeelRaise': 'Stand'}
g = ['## 제자리 달리기 걸음새별 (읽을 수 있는 거리, 걸음새마다 키 5 x 앞뒤 이동 6 = 30개 중)', '',
     '| 걸음새 | 정답 분당 걸음 | 정답 단계 | 판정 평균 분당 걸음 (전 / 뒤) | 걸음 오차 (전 / 뒤) | 단계 정답률 (전 / 뒤) | 케이스 |', '| --- | ---: | --- | ---: | ---: | ---: | ---: |']
for gait in TRUE:
    names = {n for n, m in meta.items() if m['gait'] == gait and m['readable'] == '1'}
    vals = []
    for R in (B, A):
        sel = [r for r in R if r['name'] in names and r['action'] == STAGE[gait]]
        f = sum(float(r['frames']) for r in sel); c = sum(float(r['correct']) for r in sel); cs = sum(float(r['cadsum']) for r in sel)
        e = sum(float(r['errsum']) for r in sel); ef = sum(float(r['errframes']) for r in sel)
        vals.append((cs / f if f else 0, e / ef if ef else 0, 100 * c / f if f else 0))
    g.append(f"| {GNAME[gait]} | {TRUE[gait]} | {KO[STAGE[gait]].replace(' 단계', '')} | {vals[0][0]:.0f} / {vals[1][0]:.0f} | {vals[0][1]:.1f} / {vals[1][1]:.1f} | {vals[0][2]:.1f}% / {vals[1][2]:.1f}% | {len(names)} |")
parts.append('\n'.join(g) + '\n')

# ---- cases ----
cases = json.load(open(H / 'report/cases.json', encoding='utf-8'))
grp = collections.OrderedDict()
SK = {'Moves': '동작 세트', 'Calm': '가만히 (오인식 0이어야 함)', 'Run': '달리기와 점프', 'Arms': '만세와 X', 'Swap': '사람 바뀜', 'Pace': '걸음새'}
for c in cases:
    k = SK[c['script']] + (' ' + GNAME[c['gait']] if c['gait'] else '')
    for kind in ('읽을 수 있는 거리', '안내 아이콘 대상'):
        if (c['readable'] == '1') != (kind == '읽을 수 있는 거리'): continue
        grp.setdefault((k, kind), [0, 0, 0])
        v = grp[(k, kind)]; v[0] += 1; v[1] += c['pass']; v[2] += c['pass_before']
t = ['## 케이스별 통과', '', '통과 기준: 읽을 수 있는 거리에서는 라벨의 모든 동작을 맞히고 오인식 0, 걸음 단계 정답률 80% 이상. 안내 아이콘 대상(너무 가깝거나 멀거나 반쯤 나감)은 그 구간 70% 이상에서 아이콘이 켜지고 오인식 2 이하. 860개 전체 목록(케이스 이름, 흉내 내는 것, 정답, 판정, 통과, 바꾸기 전 판정과 통과)은 [pose-extreme-cases.csv](pose-extreme-cases.csv)에 있습니다.', '',
     '| 묶음 | 구분 | 케이스 | 통과 (바꾼 뒤) | 통과 (바꾸기 전) |', '| --- | --- | ---: | ---: | ---: |']
for (k, kind), v in grp.items(): t.append(f'| {k} | {kind} | {v[0]} | {v[1]} | {v[2]} |')
rd = [c for c in cases if c['readable'] == '1']
t.append(f"| **합계** | 읽을 수 있는 거리 | {len(rd)} | {sum(c['pass'] for c in rd)} | {sum(c['pass_before'] for c in rd)} |")
t.append(f"| **합계** | 전체 | {len(cases)} | {sum(c['pass'] for c in cases)} | {sum(c['pass_before'] for c in cases)} |")
parts.append('\n'.join(t) + '\n')

# ---- figures ----
FIG.mkdir(parents=True, exist_ok=True)
fig = ['## 가짜 몸이 사람처럼 움직이는지', '', '각 묶음에서 하나씩, 게임이 받는 카메라 화면(4:3) 그대로 그린 막대 사람과 관절 높이 궤적입니다. 점선은 화면 밖이거나 신뢰도가 낮은 관절입니다. 궤적의 색 띠는 라벨 구간이고, 아래 빨강과 파랑 띠는 너무 가까움과 너무 멂 구간입니다.', '']
for line in open(H / 'figs/index.txt', encoding='utf-8'):
    name, title, n = line.strip().split('|')
    shutil.copy(H / 'figs' / (name + '.strip.svg'), FIG / (name + '.strip.svg'))
    shutil.copy(H / 'figs' / (name + '.track.svg'), FIG / (name + '.track.svg'))
    fig += [f'### {title}', '', f'`{name}`', '', f'![{title} 막대 사람](pose-extreme-figures/{name}.strip.svg)', '', f'![{title} 관절 궤적](pose-extreme-figures/{name}.track.svg)', '']
parts.append('\n'.join(fig))

# ---- mutants ----
m = ['## 일부러 판정을 망가뜨렸을 때', '', '테스트가 항상 통과만 하는 껍데기가 아닌지 보려고, 판정 규칙을 하나씩 일부러 망가뜨린 소스 복사본으로 같은 테스트(EditMode의 몸동작 테스트, 기존 합성 8개 점수표 하한, 극단 세트 점수표 하한)를 다시 돌렸습니다. 망가뜨리지 않은 원본은 모두 통과하고, 망가뜨린 판정마다 최소 한 개 테스트가 실패해야 합니다.', '',
     '| 망가뜨린 것 | 실패한 테스트 수 | 실패한 테스트 (일부) |', '| --- | ---: | --- |']
lines = open(H / 'mutate.txt', encoding='utf-8').read().splitlines()
m.insert(4, f"원본: {lines[0].replace('TESTS: ', '').replace('passed', '통과').replace('failed', '실패')}")
m.insert(5, '')
for key, info in mutants.MUTANTS.items():
    txt = open(H / f'mut-{key}.txt', encoding='utf-8', errors='replace').read().splitlines()
    fails = sorted({re.sub(r'\(.*', '', l[5:].split(':')[0]) for l in txt if l.startswith('FAIL ')})
    last = [l for l in txt if l.startswith('TESTS:')][-1]
    nfail = int(re.search(r'(\d+) failed', last).group(1))
    m.append(f"| {info['what']} | {nfail} | {', '.join(f.split('.')[-1] for f in fails[:4])}{' 외' if len(fails) > 4 else ''} |")
parts.append('\n'.join(m) + '\n')

parts.append('''## 거리 안내 아이콘 (개발 빌드 실제 화면)

`RuntimeUiReview` 캡처(`--mongscape-uicapture`)에서 미리보기로 켠 모습입니다. 카메라 방식에서는 오른쪽 아래 카메라 창 바로 위, 플레이어 모습 옆에 나옵니다(이 캡처는 키보드 방식이라 카메라 창이 없음). 글자는 없습니다.

| 너무 가까움 | 너무 멂 |
| --- | --- |
| ![너무 가까움](pose-extreme-figures/hud-too-close.png) | ![너무 멂](pose-extreme-figures/hud-too-far.png) |
''')
parts.append('''## 알려진 약점 (가짜 녹화가 찾은 것)

- **서서 무릎만 굽히기**(걸음 0이어야 함): 읽을 수 있는 거리에서도 절반쯤 걸음으로 셉니다(바꾸기 전과 같음). 걸음의 몸 들썩임 기준 `StepBob` 0.012 몸통이 2~3m 거리에서 관절 떨림(약 1px)과 비슷한 크기라 떨림만으로 넘습니다. 수평 카메라에서는 거의 막히고, 기울어진 카메라에서 많이 샙니다.
- **무릎을 낮게 드는 종종걸음**: 무릎 들림이 `StepLift` 0.06에 못 미쳐 걸음을 덜 세고 전력 대신 걷기나 서 있음으로 읽힙니다(바꾸기 전과 같음).
- **빠르게 다가오면서 점프**: 0.3초에 몸 크기가 8% 넘게 변하면 점프를 받지 않으므로, 빠르게 걸어 들어오며 뛴 점프는 놓칩니다(대신 다가오는 것을 점프로 오인하지 않음).
- **너무 가깝거나 먼 경우의 걸음 수**: 발이 화면 가장자리에 걸리는 동안 걸음이 생기는 경우가 있어, 그런 케이스(아이콘이 뜨는 경우)만 모으면 "서 있기" 정답률이 바꾸기 전보다 조금 낮습니다. 읽을 수 있는 거리에서는 올랐습니다.
- 모든 숫자는 가짜 몸에서 나온 것이라 실제 웹캠, 실제 사람에서 다시 확인해야 합니다(`team/` 녹화).

## 다시 만들기

- Unity EditMode `SyntheticPoseMatrixTests.ExtremeSetScorecard`가 `Unity/Logs/PoseScorecardExtreme.md`를 씁니다.
- 이 보고서의 전후 비교, 케이스 목록, 그림, 망가뜨리기 결과는 Unity 없이 같은 `Domain` 코드를 컴파일해 돌리는 작업용 도구로 만들었습니다(저장소에는 넣지 않음). 같은 결과는 Unity 테스트로도 확인됩니다.
''')
open(OUT / 'POSE_EXTREME_SYNTHETIC.md', 'w', encoding='utf-8').write('\n'.join(p for p in parts if p))
shutil.copy(H / 'report/cases.csv', OUT / 'pose-extreme-cases.csv')
(OUT / '_tables.md').unlink()
print('written')
