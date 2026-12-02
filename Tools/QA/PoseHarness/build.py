import sys, subprocess, pathlib, re, shutil, json
# build.py <after|before|prev|r2|mut-NAME> : compiles the harness exe into Builds/QA/PoseHarness/out/<mode>
#   after: today's Domain code, the synthetic generators and the pose EditMode tests (the ones that need no Unity types)
#   before: the classifier and rules of develop bbce2fd with today's scorecard, so both are scored the same way
#   mut-NAME: the after sources with one deliberate break from mutants.py applied
mode = sys.argv[1]
TOOLS = pathlib.Path(__file__).resolve().parent
repo = TOOLS.parents[2]
H = repo / 'Builds/QA/PoseHarness'
game = repo / 'Unity/Assets/Game'
# The Unity install's own compiler and .NET runtime: MONGSCAPE_UNITY_DATA, else the Hub's custom install folder, else the default.
def unity_data():
    import os
    if os.environ.get('MONGSCAPE_UNITY_DATA'): return pathlib.Path(os.environ['MONGSCAPE_UNITY_DATA'])
    hub = pathlib.Path(os.environ.get('APPDATA', '')) / 'UnityHub/secondaryInstallPath.json'
    if hub.exists():
        p = pathlib.Path(json.loads(hub.read_text(encoding='utf-8'))) / '6000.3.10f1/Editor/Data'
        if p.exists(): return p
    return pathlib.Path('C:/Program Files/Unity/Hub/Editor/6000.3.10f1/Editor/Data')
unity = unity_data()
dotnet = unity / 'NetCoreRuntime/dotnet.exe'
csc = unity / 'DotNetSdkRoslyn/csc.dll'
fw = unity / 'NetCoreRuntime/shared/Microsoft.NETCore.App/6.0.21'
nunit = unity / 'Resources/PackageManager/BuiltInPackages/com.unity.ext.nunit/net40/unity-custom/nunit.framework.dll'
out = H / 'out' / mode
out.mkdir(parents=True, exist_ok=True)
src = H / 'src' / mode
if src.exists(): shutil.rmtree(src)
src.mkdir(parents=True)
after = mode not in ('before', 'prev', 'r2')
patches = []
if mode.startswith('mut-'):
    sys.path.insert(0, str(TOOLS)); import mutants
    patches = mutants.MUTANTS[mode[4:]]['patches']
def copy(path, text=None):
    text = path.read_text(encoding='utf-8') if text is None else text
    for (fname, find, repl) in patches:
        if fname == path.name:
            if find not in text: raise SystemExit('patch not found in ' + fname + ': ' + find)
            text = text.replace(find, repl)
    p = src / path.name; p.write_text(text, encoding='utf-8'); return p
files = []
if mode in ('before', 'prev', 'r2'):
    # Old classifier and rules from the base commit; the new scorecard and label format so both sides are scored the same way.
    # before: develop bbce2fd; prev: PR #52's first round (aa42768), the baseline of the second tuning round; r2: the second
    # round (a236b95), the baseline of the third.
    commit = {'before': 'bbce2fd', 'prev': 'aa42768', 'r2': 'a236b95'}[mode]
    names = subprocess.run(['git', 'ls-tree', '--name-only', commit, 'Unity/Assets/Game/Domain/', 'Unity/Assets/Game/Core/'], cwd=repo, capture_output=True, text=True).stdout.split()
    for n in names:
        if not n.endswith('.cs'): continue
        base = pathlib.Path(n).name
        if base in ('PoseScorecard.cs', 'PoseRecording.cs'):
            text = (game / 'Domain' / base).read_text(encoding='utf-8')
        else:
            text = subprocess.run(['git', 'show', commit + ':' + n], cwd=repo, capture_output=True, text=True, encoding='utf-8').stdout
        p = src / base; p.write_text(text, encoding='utf-8'); files.append(p)
    stub = src / 'DistanceStub.cs'
    if mode != 'before': stub = None
    stub.write_text('''namespace Mongscape.Domain {
 public enum DistanceState { Ok, TooClose, TooFar }
 // Before: there was no distance icon.
 public sealed class DistanceGuide { public DistanceState Update(PoseFrame f, PlayStyle s, double now) => DistanceState.Ok; }
}''', encoding='utf-8') if stub else None
    if stub: files.append(stub)
else:
    files += [copy(f) for f in sorted((game / 'Domain').glob('*.cs')) + sorted((game / 'Core').glob('*.cs'))]
files += [game / 'Tests/EditMode/SyntheticPoseRecordings.cs', game / 'Tests/EditMode/SyntheticPoseMatrix.cs', game / 'Tests/EditMode/SyntheticPoseMatrixUpper.cs', TOOLS / 'Main.cs'] + ([TOOLS / 'Debug.cs'] if after else [])
refs = [str(p) for p in fw.glob('*.dll') if (p.name.startswith('System.') or p.name in ('netstandard.dll','mscorlib.dll')) and 'Native' not in p.name]
if after:
    refs.append(str(nunit))
    for t in ['BigMoveTests', 'BodyTrackingTests', 'CadenceAndJumpTests', 'CadencePaceTests', 'MineRescueTests', 'PoseScorecardTests', 'SyntheticPoseMatrixTests', 'CalibrationGateTests']:
        f = game / 'Tests/EditMode' / (t + '.cs')
        if not f.exists(): continue
        text = f.read_text(encoding='utf-8')
        text = text.replace('using Mongscape.Infrastructure;', '')
        # Drop the tests that need Unity types (PoseTracker, files on disk via UnityEngine.Application).
        lines = text.split('\n'); outl = []; i = 0
        while i < len(lines):
            l = lines[i]
            if re.match(r'\s*\[Test', l):
                j = i; depth = 0; started = False; block = []
                while j < len(lines):
                    block.append(lines[j]); depth += lines[j].count('{') - lines[j].count('}')
                    if '{' in lines[j]: started = True
                    j += 1
                    if started and depth <= 0: break
                b = '\n'.join(block)
                if re.search(r'PoseTracker|PoseGameInput|PoseRecordingFiles|PlayerProgressStore|UnityEngine|Mongscape.Presentation|Folder|ReportPath', b): i = j; continue
                outl += block; i = j; continue
            outl.append(l); i += 1
        text = '\n'.join(outl)
        text = re.sub(r'public static string (Folder|ReportPath) =>.*\n', '', text)
        text = re.sub(r'        // Camera stand-in for PoseTracker.*?\n        }\n', '', text, flags=re.S)
        p = src / f.name; p.write_text(text, encoding='utf-8'); files.append(p)
rsp = src / 'build.rsp'
rsp.write_text('\n'.join(['-nologo', '-target:exe'] + (['-define:AFTER'] if after else []) + ['-langversion:9', '-optimize+', '-nowarn:1701,1702,0649,0169,0414,0219,8632,0162', '-out:' + str(out / 'harness.dll')] + ['-r:"%s"' % r for r in refs] + ['"%s"' % f for f in files]), encoding='utf-8')
r = subprocess.run([str(dotnet), str(csc), '@' + str(rsp)], capture_output=True, text=True)
print(r.stdout[-6000:], r.stderr[-3000:])
if r.returncode: sys.exit(1)
(out / 'harness.runtimeconfig.json').write_text(json.dumps({"runtimeOptions": {"tfm": "net6.0", "framework": {"name": "Microsoft.NETCore.App", "version": "6.0.0"}}}))
if after: shutil.copy(nunit, out / 'nunit.framework.dll')
print('built', out)
