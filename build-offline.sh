#!/usr/bin/env bash
# Mission Map plugin: offline build + all quality gates on Linux (Mono + .NET SDK, no network).
#   ./build-offline.sh           full pipeline (Long soak tests + 2x40 s benchmark)
#   ./build-offline.sh --quick   skips [Category("Long")] tests and the benchmark
set -euo pipefail

ROOT="$(realpath "$(dirname "${BASH_SOURCE[0]}")")"
cd "$ROOT"
QUICK=0
[[ "${1:-}" == "--quick" ]] && QUICK=1

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 LANG=C.UTF-8
mkdir -p /tmp/emptyfeed
P=(-c Release --nologo -v q --source /tmp/emptyfeed -p:FrameworkPathOverride=/usr/lib/mono/4.7.2-api -p:AutomaticallyUseReferenceAssemblyPackages=false)
OUT="$ROOT/out"
rm -rf "$OUT"; mkdir -p "$OUT/plugin" "$OUT/plugin-side-by-side" "$OUT/previews" "$OUT/logs"

step() { echo; echo "=== $*"; }
# run a test command (in a folder) into a log; show everything except PASS lines; fail on non-zero exit
gate() {
  local dir="$1" log="$2"; shift 2
  local rc=0
  (cd "$dir" && "$@") >"$log" 2>&1 || rc=$?
  grep -vE "^  PASS|Gtk not found|X locale" "$log" || true
  [[ $rc == 0 ]] || { echo "FAILED (exit $rc): $*"; exit 1; }
}
build() {
  local log; log="$OUT/logs/build-$(basename "$1" .csproj)${3:-}.log"
  if ! dotnet build "$1" "${P[@]}" ${2:-} >"$log" 2>&1; then cat "$log"; echo "BUILD FAILED: $1"; exit 1; fi
  if grep -E "warning [A-Z]+[0-9]+" "$log" | grep -v "NU1" >/dev/null; then grep -E "warning [A-Z]+[0-9]+" "$log"; echo "WARNINGS in $1 (must be zero)"; exit 1; fi
}

step "Build"
build src/MissionMap.Core/MissionMap.Core.csproj
build src/MissionMap.Plugin/MissionMap.Plugin.csproj "-p:UseRefStubs=true"
build src/MissionMap.Plugin/MissionMap.Plugin.csproj "-p:UseRefStubs=true -p:SideBySide=true" "-sbs"
build tests/MissionMap.Tests/MissionMap.Tests.csproj "-p:UseNUnitShim=true"
build tests/MissionMap.Plugin.Tests/MissionMap.Plugin.Tests.csproj "-p:UseNUnitShim=true -p:UseRefStubs=true"
build tools/E2E/StubRelease/MissionPlanner.StubRelease.csproj
build tools/E2E/StubDev/MissionPlanner.StubDev.csproj
build tools/E2E/Harness/MissionMap.E2E.csproj
build tools/Audit/MissionMap.Audit.csproj
CECIL=/usr/lib/mono/gac/Mono.Cecil/0.11.0.0__0738eb9f132ed756/Mono.Cecil.dll
[[ -f tools/Audit/bin/Release/Mono.Cecil.dll ]] || cp "$CECIL" tools/Audit/bin/Release/
cp src/MissionMap.Plugin/bin/Release/MissionMap.dll "$OUT/plugin/"
cp src/MissionMap.Plugin/bin.sbs/Release/MissionMap2.dll "$OUT/plugin-side-by-side/"
echo "built: $(ls -l "$OUT/plugin/MissionMap.dll" | awk '{print $5}') bytes, zero warnings"

# one shared Xvfb for all UI work; we only ever wait on / kill our own PID
DISP=":$(( 90 + RANDOM % 400 ))"
Xvfb "$DISP" -screen 0 2400x1600x24 -nolisten tcp >/dev/null 2>&1 &
XPID=$!
trap 'kill "$XPID" 2>/dev/null || true' EXIT
sleep 1
export DISPLAY="$DISP"
QARG=(); [[ $QUICK == 1 ]] && QARG=(--quick)

step "Gate 1: Core tests$([[ $QUICK == 1 ]] && echo ' (quick)')"
gate tests/MissionMap.Tests/bin/Release "$OUT/logs/core-tests.log" mono MissionMap.Tests.exe "${QARG[@]}"

step "Gate 2: UI tests (rendering, hit-testing, menus, partial repaint, leaks)"
export MM_PREVIEW_DIR="$OUT/previews"
gate tests/MissionMap.Plugin.Tests/bin/Release "$OUT/logs/ui-tests.log" mono MissionMap.Plugin.Tests.exe "${QARG[@]}"

step "Gate 3: read-only audit of the compiled DLLs"
gate . "$OUT/logs/audit.log" mono tools/Audit/bin/Release/MissionMap.Audit.exe "$OUT/plugin/MissionMap.dll" tools/Audit/approved-strings.txt
gate . "$OUT/logs/audit-sbs.log" mono tools/Audit/bin/Release/MissionMap.Audit.exe "$OUT/plugin-side-by-side/MissionMap2.dll" tools/Audit/approved-strings-sbs.txt

step "Gate 4+5: E2E against release and development shapes, side-by-side edition loaded next to the release"
for shape in Release Dev; do
  gate tools/E2E/Harness/bin/Release "$OUT/logs/e2e-$shape.log" mono MissionMap.E2E.exe e2e "$ROOT/tools/E2E/Stub$shape/bin/Release" "$OUT/plugin/MissionMap.dll" "$OUT/plugin-side-by-side/MissionMap2.dll"
  grep -q "ALL PASSED" "$OUT/logs/e2e-$shape.log" || { echo "E2E $shape failed"; exit 1; }
done

if [[ $QUICK == 0 ]]; then
  step "Gate 6: performance (baseline, previous release, new; back to back, twice, 40 s each)"
  OLD="$ROOT/tools/bench-baseline/MissionMap-1.5.0.dll"
  : > "$OUT/logs/bench.log"
  for round in 1 2; do
    for what in none "$OLD" "$OUT/plugin/MissionMap.dll"; do
      (cd tools/E2E/Harness/bin/Release && mono MissionMap.E2E.exe bench "$ROOT/tools/E2E/StubRelease/bin/Release" "$what" 40 2>&1) \
        | grep BENCH | sed "s#plugin=MissionMap.dll#plugin=new#; s#plugin=MissionMap-1.5.0.dll#plugin=old#" | tee -a "$OUT/logs/bench.log"
    done
  done
  python3 - "$OUT/logs/bench.log" <<'PY'
import sys
rows = [dict(kv.split("=") for kv in l.split()[1:]) for l in open(sys.argv[1]) if l.startswith("BENCH")]
def col(name, key="cpu_pct_of_core", f=float): return [f(r[key]) for r in rows if r["plugin"] == name]
base, old, new = col("none"), col("old"), col("new")
do = [o - b for o, b in zip(old, base)]; dn = [n - b for n, b in zip(new, base)]
print("CPU over baseline (%% of one core) old 1.5.0: %s  new: %s" % (", ".join("%.2f" % x for x in do), ", ".join("%.2f" % x for x in dn)))
print("mean old %.2f %%, new %.2f %%, difference %+.2f %%; gen0 GCs per 40 s old %s new %s" % (sum(do)/len(do), sum(dn)/len(dn), sum(dn)/len(dn) - sum(do)/len(do), col("old","gc0",int), col("new","gc0",int)))
PY
fi

echo
echo "ALL GATES PASSED$([[ $QUICK == 1 ]] && echo ' (quick)')"
