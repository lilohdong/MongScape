#!/bin/bash
# make_report.sh : everything behind docs/reports/POSE_EXTREME_SYNTHETIC.md, without Unity (about 5 minutes, most of it
# the mutation check): scores before and after, the case list, the stick-figure pictures, the mutation check, the report.
set -e
T="$(cd "$(dirname "$0")" && pwd)"; W="$T/../../../Builds/QA/PoseHarness"; R="$T/../../../docs/reports"
bash "$T/run.sh" final
python "$T/gen_report.py" "$W/report"
(cd "$W/out/after" && dotnet harness.dll dump ../../dump $(cut -d'|' -f1 "$T/picks.txt"))
python "$T/figures.py" "$W/dump" "$W/figs" "$T/picks.txt"
bash "$T/mutate.sh" | tee "$W/mutate.txt"
mkdir -p "$R"
python "$T/gen_md.py" "$R"
