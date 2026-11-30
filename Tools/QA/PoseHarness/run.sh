#!/bin/bash
# run.sh [tag] : builds the before (develop bbce2fd classifier) and after harness, scores the 8 seeds and the 860-case
# set with both, and writes Builds/QA/PoseHarness/before.md, <tag>.md and their .csv.
T="$(cd "$(dirname "$0")" && pwd)"; W="$T/../../../Builds/QA/PoseHarness"; mkdir -p "$W"
python "$T/build.py" after | grep -i " error" | head -5
python "$T/build.py" before | grep -i " error" | head -5
(cd "$W/out/before" && dotnet harness.dll matrix ../../before.md >/dev/null)
(cd "$W/out/after" && dotnet harness.dll matrix "../../${1:-final}.md" >/dev/null)
(cd "$W/out/after" && dotnet harness.dll dump ../../meta meta)
