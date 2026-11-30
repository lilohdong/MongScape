#!/bin/bash
# score.sh <build> <tag> [set] : scores one build (after, prev, before, mut-*) on a set (train default) into <tag>.md/.csv.
T="$(cd "$(dirname "$0")" && pwd)"; W="$T/../../../Builds/QA/PoseHarness"
(cd "$W/out/$1" && POSE_SET="${3:-train}" dotnet harness.dll matrix "../../$2.md" >/dev/null)
