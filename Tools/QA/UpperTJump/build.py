import sys, subprocess, pathlib, json, os, argparse
# build.py [--domain DIR] [--out DIR]: compiles a Domain folder (default the repo's) + Core + the synthetic matrix (with
# the upper-body set) + Main.cs into an exe. Run it: dotnet.exe <out>/uppert.dll <label> <outdir>.
T = pathlib.Path(__file__).resolve().parent; repo = T.parents[2]; game = repo / 'Unity/Assets/Game'
ap = argparse.ArgumentParser(); ap.add_argument('--domain', default=str(game / 'Domain')); ap.add_argument('--out', default=str(repo / 'Builds/QA/UpperTJump'))
a = ap.parse_args()
out = pathlib.Path(a.out); out.mkdir(parents=True, exist_ok=True)
def unity_data():
    if os.environ.get('MONGSCAPE_UNITY_DATA'): return pathlib.Path(os.environ['MONGSCAPE_UNITY_DATA'])
    hub = pathlib.Path(os.environ.get('APPDATA', '')) / 'UnityHub/secondaryInstallPath.json'
    if hub.exists():
        p = pathlib.Path(json.loads(hub.read_text(encoding='utf-8'))) / '6000.3.10f1/Editor/Data'
        if p.exists(): return p
    return pathlib.Path('C:/Program Files/Unity/Hub/Editor/6000.3.10f1/Editor/Data')
u = unity_data(); dotnet = u / 'NetCoreRuntime/dotnet.exe'; csc = u / 'DotNetSdkRoslyn/csc.dll'
fw = sorted((u / 'NetCoreRuntime/shared/Microsoft.NETCore.App').iterdir())[-1]
files = sorted(pathlib.Path(a.domain).glob('*.cs')) + sorted((game / 'Core').glob('*.cs')) + [game / 'Tests/EditMode/SyntheticPoseMatrix.cs', game / 'Tests/EditMode/SyntheticPoseMatrixUpper.cs', T / 'Main.cs']
refs = [str(p) for p in fw.glob('*.dll') if (p.name.startswith('System.') or p.name in ('netstandard.dll', 'mscorlib.dll')) and 'Native' not in p.name]
rsp = out / 'build.rsp'
rsp.write_text('\n'.join(['-nologo', '-target:exe', '-langversion:9', '-optimize+', '-nowarn:1701,1702,0649,0169,0414,0219,8632,0162', '-out:' + str(out / 'uppert.dll')] + ['-r:"%s"' % r for r in refs] + ['"%s"' % f for f in files]), encoding='utf-8')
r = subprocess.run([str(dotnet), str(csc), '@' + str(rsp)], capture_output=True, text=True)
print(r.stdout[-5000:], r.stderr[-2000:])
if r.returncode: sys.exit(1)
(out / 'uppert.runtimeconfig.json').write_text(json.dumps({"runtimeOptions": {"tfm": "net6.0", "framework": {"name": "Microsoft.NETCore.App", "version": "6.0.0"}}}))
print('built', out, dotnet)
