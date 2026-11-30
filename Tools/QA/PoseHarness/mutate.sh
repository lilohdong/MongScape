#!/bin/bash
# mutate.sh : the clean build must pass every test; every deliberate break in mutants.py must fail at least one.
T="$(cd "$(dirname "$0")" && pwd)"; W="$T/../../../Builds/QA/PoseHarness"; mkdir -p "$W"
python "$T/build.py" after | grep -i " error" | head -3
(cd "$W/out/after" && dotnet harness.dll tests > ../../mut-clean.txt)
tail -1 "$W/mut-clean.txt"
for m in $(cd "$T" && python -c "import mutants; print(' '.join(mutants.MUTANTS))"); do
  python "$T/build.py" mut-$m | grep -i " error\|patch not found" | head -3
  (cd "$W/out/mut-$m" && dotnet harness.dll tests > ../../mut-$m.txt)
  echo "$m: $(tail -1 "$W/mut-$m.txt")"
done
