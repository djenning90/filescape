#!/usr/bin/env bash
# FileScape verification tiers (TEST-01, AD-29; see docs/windows-workflow.md "Verification tiers").
#   tools/fs.sh check harness   ~3 s     the harness's own judging, with test doubles (tools/verify-selftest.sh).
#   tools/fs.sh check fast      ~1.5 min app build + Core tests (Windows and WSL side by side). Every commit.
#   tools/fs.sh check smoke     ~5 min   fast + a staged export (reused for the same source state) + the short end-to-end
#                                        journeys (walk-explore, hub → project → README/editor, the planets basics).
#   tools/fs.sh check full      ~30 min  smoke + every functional journey (assertions only; measurement segments
#                                        are logged as SKIP) at UI 1.0 (planets-sound at 1.25; the 1.25 repeats are in release);
#                                        before the journeys, the Perf/Report Core tests one at a time (tests-perf, AD-90).
#   tools/fs.sh check release   ~40 min  full, with measurements, plus walk at 1.25, walk-perf, real OS input at 1.0
#                                        and 1.25 (moves the real mouse and takes focus), and the recording.
#   tools/fs.sh check journeys [--measure] NAME...   only the named steps (shell patterns, e.g. 'planets-nav*'), with a
#                                        staged build (reused) and no Core tests; real-OS-input steps (os-*) only when
#                                        named exactly. --measure keeps measurement segments; --list prints the names.
# Options: --exe=<staged FileScape.exe (Windows path)> reuses a build instead of staging one; --fresh-stage always
# exports a new one; --out=<Windows dir>. FS_LAUNCH_LOCK=/path takes that flock for each app launch, or for each
# parallel batch as a whole (shared desktop). --parallel=N (FS_JOURNEY_PARALLEL, default 3) runs up to N simulated-clock
# journeys at once; --real-time (FS_JOURNEY_CLOCK=real) runs every journey on the wall clock, one at a time, as before;
# --render-scale=F (FS_JOURNEY_RENDER_SCALE, default 0.5) draws their 3D at F of the window (1 for full-detail shots).
# Journeys (AD-91): window-only journeys run on a simulated clock (--fixed-fps 60, uncapped frames; load cannot change
# what happens in the game) N at a time; those that time real background work, audio or frames (REALTIME_JOURNEYS)
# run after them on the wall clock, one at a time; --measure, the release tier and real-OS-input probes stay serial.
# Every run ends with a timing table (each step's result and seconds, and the total), also on a failure, a timeout, an
# early exit or Ctrl+C; it is printed last and written to <out>\timing.txt (TEST-05, AD-80). A step fails on a non-zero
# exit or timeout, a missing/empty result file or one without assertions, or any FAIL (tools/verify-lib.sh).
set -uo pipefail
main() {
REPO="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=tools/verify-lib.sh
source "$REPO/tools/verify-lib.sh"
TIER="${1:-}"; shift || true
case "$TIER" in fast|smoke|full|release|journeys) ;; *) sed -n '2,25p' "$0"; exit 2 ;; esac
EXEW=""; OUTW=""; FRESH=0; MEASURE=0; LIST=0; PATTERNS=()
# AD-91: how many simulated-clock journeys run at once, and whether journeys use the simulated clock at all.
PAR="${FS_JOURNEY_PARALLEL:-3}"; SIM=1; [[ "${FS_JOURNEY_CLOCK:-sim}" == real ]] && SIM=0
RSCALE="${FS_JOURNEY_RENDER_SCALE:-0.5}"   # --render-scale=F: simulated-clock journeys draw 3D at F of the window (ProbeBase); 1 = full
# (the release tier runs on the wall clock at full resolution, so its screenshots are the ones to judge looks by)
for a in "$@"; do
  case "$a" in
    --exe=*) EXEW="${a#--exe=}" ;; --out=*) OUTW="${a#--out=}" ;; --fresh-stage) FRESH=1 ;;
    --measure) MEASURE=1 ;; --list) LIST=1 ;;
    --parallel=*) PAR="${a#--parallel=}" ;; --real-time) SIM=0 ;; --render-scale=*) RSCALE="${a#--render-scale=}" ;;
    -*) echo "verify: unknown option $a" >&2; exit 2 ;;
    *) PATTERNS+=("$a") ;;
  esac
done
# What runs: the journeys mode walks the release tier's steps and keeps only the named ones (step_wanted).
LEVEL="$TIER"; [[ "$TIER" == journeys ]] && LEVEL=release
[[ $LIST == 1 && "$TIER" != journeys ]] && { echo "verify: --list goes with the journeys mode" >&2; exit 2; }
if [[ "$TIER" == journeys ]]; then
  [[ $LIST == 1 || ${#PATTERNS[@]} -gt 0 ]] || { echo "usage: fs.sh check journeys [--measure] [--exe=...] NAME... | --list" >&2; exit 2; }
  declare -gA MATCHED=()
  # step_wanted NAME: a shell pattern matches NAME; a real-OS-input step (os-*: moves the mouse, takes focus) only by its
  # exact name. --list prints every step instead of running any.
  step_wanted() {
    local p
    if [[ $LIST == 1 ]]; then echo "$1"; return 1; fi
    for p in "${PATTERNS[@]}"; do
      if [[ "$1" == os-* ]]; then [[ "$1" == "$p" ]] || continue; else [[ "$1" == $p ]] || continue; fi
      MATCHED[$p]=1; return 0
    done
    return 1
  }
fi

LAD_W="$(cd /mnt/c && cmd.exe /d /c "echo %LOCALAPPDATA%" 2>/dev/null | tr -d '\r')"
TMP_W="$(cd /mnt/c && cmd.exe /d /c "echo %TEMP%" 2>/dev/null | tr -d '\r')"
STAMP="$(date -u +%Y%m%d-%H%M%S)"
if [[ $LIST == 1 ]]; then OUT="$(mktemp -d)"; OUTW="(list only)"
else
  OUTW="${OUTW:-$LAD_W\\FileScape\\evidence\\checks\\$TIER-$STAMP}"
  OUT="$(wslpath "$OUTW")"; mkdir -p "$OUT"
fi
SUM="$OUT/summary.txt"; : > "$SUM"
FAILS=0
T0=$(mono_s)
EXIT_NOTE=""
log() { echo "$*" | tee -a "$SUM"; }

# The timing table (TEST-05) comes from the EXIT trap, so it is printed on every way out: the end, an early exit, a
# failure, a timeout (the step's row says so) and Ctrl+C or a kill (the step in flight is stopped and marked interrupted).
declare -gA BG_PID=() BG_START=()
finish() {
  local code=$?
  trap - EXIT INT TERM
  [[ $LIST == 1 ]] && { rm -rf "$OUT"; exit "$code"; }
  interrupt_current
  pool_interrupt
  local n
  for n in "${!BG_PID[@]}"; do
    pkill -TERM -P "${BG_PID[$n]}" 2>/dev/null; kill -TERM "${BG_PID[$n]}" 2>/dev/null; wait "${BG_PID[$n]}" 2>/dev/null
    timing_record "$n" interrupted "$(secs_since "${BG_START[$n]}")" "ran in the background"
  done
  if [[ "$TIER" == journeys && $LIST == 0 && $code -le 1 ]]; then
    local p; for p in "${PATTERNS[@]}"; do [[ -n "${MATCHED[$p]:-}" ]] || { EXIT_NOTE+="${EXIT_NOTE:+; }no step matched '$p'"; code=2; }; done
  fi
  {
    echo
    timing_table "check $TIER, exit $code, failing steps $FAILS${EXIT_NOTE:+; $EXIT_NOTE}" "$(secs_since "$T0")"
    timing_log_desktop "check-$TIER" "$(printf %.1f "$DESKTOP_S")"
  } | tee "$OUT/timing.txt" | tee -a "$SUM"
  echo "timing: $OUTW\\timing.txt   summary: $OUTW\\summary.txt   session totals: tools/fs.sh timing ($(timing_log_path))"
  exit "$code"
}
trap finish EXIT
trap 'EXIT_NOTE="interrupted (SIGINT)"; exit 130' INT
trap 'EXIT_NOTE="interrupted (SIGTERM)"; exit 143' TERM

# Owned fixtures only (CLAUDE.md): the newest Wayfarer and Atlas Studio trees, and the WSL fixture.
FIX="$(wslpath "$TMP_W")/FileScape-fixtures"
WAYF="$(ls -1d "$FIX"/walk-*/Wayfarer 2>/dev/null | sort | tail -1)"
ATLAS="$(ls -1d "$FIX"/places-*/"Atlas Studio" 2>/dev/null | sort | tail -1)"
if [[ "$TIER" != fast && $LIST == 0 ]] && [[ -z "$WAYF" || -z "$ATLAS" ]]; then
  EXIT_NOTE="fixtures missing under $FIX (FileScape.Fixtures.dll create-walk / create-places)"; echo "verify: $EXIT_NOTE" >&2; exit 3
fi
W="$(wslpath -w "$WAYF" 2>/dev/null)"; R="$(wslpath -w "$ATLAS" 2>/dev/null)"
WSLFIX="$(ls -1d /tmp/filescape-wsl-fixtures/wsl-* 2>/dev/null | sort | tail -1)"
if [[ -n "$WSLFIX" ]]; then
  export FILESCAPE_WSL_FIXTURE="\\\\wsl.localhost\\${WSL_DISTRO_NAME:-Ubuntu-24.04}${WSLFIX//\//\\}"
  export WSLENV="FILESCAPE_WSL_FIXTURE/w:${WSLENV:-}"
fi

# Upper bounds for the steps that are not journeys, seconds: a hung build or export (once ~10 min, quirk 2 in
# docs/windows-workflow.md) ends as a timeout row instead of waiting for ever. Far above the usual 2 s / 90 s / 30 s.
BUILD_TIMEOUT_S=600 TESTS_TIMEOUT_S=1200 STAGE_TIMEOUT_S=1800

# step_done NAME CODE SECONDS [NOTE]: prints and records a step that is not a journey.
step_done() {
  local name="$1" code="$2" secs="$3" note="${4:-}"
  [[ $code -ne 0 ]] && FAILS=$((FAILS + 1))
  printf '%-28s %7ss  exit %s%s\n' "$name" "$secs" "$code" "${note:+  ($note)}" | tee -a "$SUM"
  timing_record "$name" "$(result_word "$code" "$( [[ $code -eq 0 ]] && echo ok)")" "$secs" "$note"
}

# step NAME TIMEOUT_S COMMAND...: run, time, and record its exit code.
step() {
  local name="$1" to="$2"; shift 2
  run_cmd "$name" "$to" 0 "$OUT/$name.out" "$@"
  step_done "$name" "$RUN_CODE" "$RUN_SECS" "${STEP_NOTE:-}"
  return "$RUN_CODE"
}

# bg_step NAME TIMEOUT_S COMMAND...: starts a step in the background (only one that launches no window and has no
# timing checks of its own that the steps beside it could disturb: the WSL Core tests); bg_wait NAME records it.
bg_step() {
  local name="$1" to="$2"; shift 2
  BG_START[$name]=$(mono_s)
  ( s=$(mono_s); timeout "$to" "$@" > "$OUT/$name.out" 2>&1; c=$?; echo "$c $(secs_since "$s")" > "$OUT/$name.code" ) &
  BG_PID[$name]=$!
  printf '%-28s %8s  started in the background\n' "$name" "" | tee -a "$SUM"
}
bg_wait() {
  local name="$1" code secs
  [[ -n "${BG_PID[$name]:-}" ]] || return 0
  wait "${BG_PID[$name]}"; unset "BG_PID[$name]"
  read -r code secs < "$OUT/$name.code" 2>/dev/null || { code=1; secs="$(secs_since "${BG_START[$name]}")"; }
  step_done "$name" "$code" "$secs" "$(test_counts "$OUT/$name.out")${BG_NOTE:+; $BG_NOTE}"
}

# test_counts FILE: "734 passed, 0 failed, 26 skipped of 760" from fs.sh test's combined line (or dotnet's own).
test_counts() {
  local l; l="$(grep -E '^Core tests .*(Passed|Failed)!' "$1" 2>/dev/null | tail -1)"
  [[ -n "$l" ]] || l="$(grep -E '(Passed|Failed)!' "$1" 2>/dev/null | tail -1)"
  [[ -n "$l" ]] || return 0
  local n; for n in Passed Failed Skipped Total; do eval "local $n=$(grep -oE "$n: *[0-9]+" <<<"$l" | grep -oE '[0-9]+$' || echo '?')"; done
  echo "$Passed passed, $Failed failed, $Skipped skipped of $Total"
}

# journey NAME LOGNAME TIMEOUT ARGS...: launch the staged build on one probe; judged by tools/verify-lib.sh (exit code
# or timeout, and a non-empty result file with assertions and no FAIL).
# AD-91: every journey is queued; run_queued runs the simulated-clock ones side by side, then the real-time ones one at a
# time. A simulated-clock launch gets the engine arguments --fixed-fps 60 --disable-vsync (every frame 1/60 s of game
# time, frames as fast as the machine draws them) and the app argument --sim-clock (the probe's waits count game time,
# its timeouts need the wall clock too, and it fails if the step is not fixed). Every launch logs to its own
# <out>\NAME\godot.log (the default Godot log is one file shared by every instance).
# REALTIME_JOURNEYS keep the wall clock and run alone, because what they check runs on the wall clock: audio playback
# and its gaps (audio-gaps, sound, music), real background work timed in wall seconds (overview-discovery's levels at
# 0/10/30 s, play-discovery's walk while listing, the synthetic scan rate of places-scan, the listing delay instrument
# --test-list-delay-ms of planets-navigation and planets-overview-enter: on a slow simulated clock the held folder
# finished before the check, 2026-11-21) and probes that are not built on ProbeBase and time themselves by the wall clock (navigation, map-journey and the places journeys); walk-perf
# measures frames. A journey moves out of this list once it passes on the simulated clock twice (docs/windows-workflow.md).
REALTIME_JOURNEYS=" planets-audio-gaps planets-sound planets-music planets-overview-discovery planets-play-discovery places-connected places-tree places-scan places-ui1.25 navigation map-journey walk-perf planets-navigation planets-overview-enter planets-stalls "
# A simulated-clock journey may run slower than real time (a GPU-bound frame takes longer than 1/60 s, more so beside
# others: 0.42–0.6× real time at 3 at once on the Radeon 890M, 2026-11-21), so its hang timeout is this many times longer.
SIM_TIMEOUT_FACTOR=3
journey() {
  local name="$1" logname="$2" to="$3"; shift 3
  [[ $LIST == 1 ]] || { wanted "$name" || return 0; mkdir -p "$OUT/$name"; }
  local tail=("$@" "--out=$OUTW\\$name" --window=1600x900)
  if [[ $SIM == 1 && "$REALTIME_JOURNEYS" != *" $name "* ]]; then
    pool_add sim "$name" "$((to * SIM_TIMEOUT_FACTOR))" "$OUT/$name/$logname" journey "sim clock" \
      "$EXE" --fixed-fps 60 --disable-vsync --log-file "$OUTW\\$name\\godot.log" -- "${tail[@]}" --sim-clock ${RSCALE:+"--sim-render-scale=$RSCALE"}
  else
    pool_add rt "$name" "$to" "$OUT/$name/$logname" journey "" "$EXE" --log-file "$OUTW\\$name\\godot.log" -- "${tail[@]}"
  fi
}

# run_queued: the queued journeys: the simulated-clock ones PAR at a time (2 s apart), then the real-time ones alone.
JOURNEY_STAGGER_S=2   # seconds between parallel launches: their start-ups (.NET, shaders, the first listing) do not coincide
run_queued() {
  pool_run sim "$PAR" "$JOURNEY_STAGGER_S"
  pool_run rt 1
}

[[ $LIST == 1 ]] || log "FileScape check $TIER${PATTERNS[*]:+ ${PATTERNS[*]}}  $(date -u +%FT%TZ)  commit $(git -C "$REPO" rev-parse --short=12 HEAD)$( [[ -n "$(git -C "$REPO" status --porcelain)" ]] && echo ' (uncommitted changes)')${FS_LAUNCH_LOCK:+  launch lock $FS_LAUNCH_LOCK}"
[[ $LIST == 1 ]] || log "out: $OUTW"

if [[ "$TIER" != journeys ]]; then
  # The WSL tests use the Linux SDK and their own obj/ and bin/ (Directory.Build.props), so they run beside the Windows
  # build, the Windows tests and the export; they are waited for before the first journey, whose timing checks must
  # not share the machine with them. Each host runs every class side by side in one process, without the Perf and
  # Report tests (tools/fs.sh core_tests, AD-90); full and release run those apart below (tests-perf).
  bg_step tests-wsl "$TESTS_TIMEOUT_S" "$REPO/tools/fs.sh" test-wsl
  step build "$BUILD_TIMEOUT_S" "$REPO/tools/fs.sh" build
  run_cmd tests-windows "$TESTS_TIMEOUT_S" 0 "$OUT/tests-windows.out" "$REPO/tools/fs.sh" test
  step_done tests-windows "$RUN_CODE" "$RUN_SECS" "$(test_counts "$OUT/tests-windows.out")"
fi

if [[ "$LEVEL" != fast ]]; then
  if [[ $LIST == 1 ]]; then EXE=/nonexistent
  else
    if [[ -z "$EXEW" ]]; then
      # The same commit and the same uncommitted changes are exported once (fs.sh stage --reuse finds the verified,
      # smoke-launched staging folder by its source_state); --fresh-stage exports again.
      STEP_NOTE=""; reuse=(--reuse); [[ $FRESH == 1 ]] && reuse=()
      run_cmd stage "$STAGE_TIMEOUT_S" 0 "$OUT/stage.out" "$REPO/tools/fs.sh" stage "${reuse[@]}"
      grep -q 'stage reused' "$OUT/stage.out" && STEP_NOTE="reused $(grep -oE 'staging-[0-9-]+' "$OUT/stage.out" | tail -1)"
      # The smoke launch's wait for FS_LAUNCH_LOCK is taken out of the step's seconds, as for the journeys.
      sw="$(grep -oE 'smoke launch lock wait [0-9.]+' "$OUT/stage.out" | grep -oE '[0-9.]+$' | tail -1)"
      [[ -n "$sw" ]] && { RUN_SECS="$(printf '%.1f' "$(echo "$RUN_SECS - $sw" | bc)")"; STEP_NOTE+="${STEP_NOTE:+; }lock wait $sw s"; }
      step_done stage "$RUN_CODE" "$RUN_SECS" "$STEP_NOTE"
      EXEW="$(grep -oE '[A-Z]:\\[^ ]*staging-[^ ]*\\FileScape.exe' "$OUT/stage.out" | tail -1)"
    fi
    EXE="$(wslpath "$EXEW" 2>/dev/null)"
    [[ -n "$EXEW" && -x "$EXE" ]] || { EXIT_NOTE="no staged exe ($EXEW)"; log "verify: $EXIT_NOTE"; exit 4; }
    log "build: $(grep '^build ' "$(dirname "$EXE")/build-info.txt" | cut -d' ' -f2-)  ($EXEW)"
  fi
  BG_NOTE="ran beside build, tests-windows and stage"; bg_wait tests-wsl
  # TEST-11 (AD-90): the wall-clock bounds and measurement tables, one test at a time, now that nothing else of ours runs
  # (the parallel tests and the stage are done; no journey yet). On Windows, the host the game ships for.
  if [[ $LIST == 0 && ( "$TIER" == full || "$TIER" == release ) ]]; then
    run_cmd tests-perf "$TESTS_TIMEOUT_S" 0 "$OUT/tests-perf.out" "$REPO/tools/fs.sh" test-perf
    step_done tests-perf "$RUN_CODE" "$RUN_SECS" "$(test_counts "$OUT/tests-perf.out")"
  fi
  F=(--tier=functional)
  [[ "$LEVEL" == release && ( "$TIER" == release || $MEASURE == 1 ) ]] && F=()
  # Measurements need the wall clock and an uncontended machine: no simulated clock and nothing side by side (AD-91).
  [[ ${#F[@]} -eq 0 ]] && { SIM=0; PAR=1; }
  [[ $LIST == 1 ]] || log "journeys: $( [[ $SIM == 1 ]] && echo "simulated clock, up to $PAR at once; real-time ones alone after them" || echo "wall clock, one at a time")"

  journey explore-ui1.0 walk-explore.log 300 --automate=walk-explore "--root=$W" --ui-scale=1 "${F[@]}"
  journey project-ui1.0 walk-project.log 300 --automate=walk-project --root=hub "--project-root=$W\\Projects" --ui-scale=1 "${F[@]}"
  # The planetary world (PLANET-10..16): the first minutes on the Starter Sky (the app's own sample of real files),
  # opening recorded by the test shell (nothing starts).
  journey planets-ui1.0 planets-journey.log 300 --automate=planets-journey --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # 2026-11-11 (DJ's playtest): launcher discovery on a crowded world, labels during a full camera turn, overview travel.
  journey planets-flows planets-flows.log 300 --automate=planets-flows --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # 2026-11-14: world characters, the repository workbench (jump, spin, E) and the depth bands on the Starter Sky.
  journey planets-route planets-route.log 300 --automate=planets-route --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # 2026-11-15 (the first public playtest): the walkthrough, played through, and the black-hole world (safe route, a fall, re-entry).
  journey planets-tutorial planets-tutorial.log 300 --automate=planets-tutorial --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # The walkthrough's target cues (PLANET-38): beacon on screen, edge arrow when behind, horizon, approach, Leave.
  journey planets-tutorial-cues planets-tutorial-cues.log 300 --automate=planets-tutorial-cues --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # 2026-11-17 (FOLLOW-1): the overview from the routes into the sample draws worlds you can see (DJ saw it blank).
  journey planets-overview-sample planets-overview-routes.log 300 --automate=planets-overview-routes --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  journey planets-overview-hub planets-overview-routes.log 300 --automate=planets-overview-routes --root=hub --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # PLANET-110..112 (AD-82): Shift in the overview, Esc's way back down traced frame by frame, the legacy view round trip.
  journey planets-overview-controls planets-overview-controls.log 240 --automate=planets-overview-controls --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # FOLLOW-2: no audio gaps at startup, in travel, or while the main loop stalls (the Windows move/resize loop).
  journey planets-audio-gaps planets-audio-gaps.log 300 --automate=planets-audio-gaps --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  journey planets-hazard planets-hazard.log 300 --automate=planets-hazard --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # 2026-11-16 (PLANET-47): the sound button and N; travel, inspect, the warning and a fall measured silent while muted.
  journey planets-sound planets-sound.log 300 --automate=planets-sound --root=sample --vis=planets --test-shell=record --ui-scale=1.25 "${F[@]}"
fi

if [[ "$LEVEL" == full || "$LEVEL" == release ]]; then
  journey walk-ui1.0 walk.log 420 --automate=walk "--root=$W" --ui-scale=1 "${F[@]}"
  journey places-connected places.log 300 --automate=places "--root=$R" --ui-scale=1 "${F[@]}"
  journey places-tree places.log 300 --automate=places "--root=$R" --scan=tree --ui-scale=1 --tier=functional
  journey places-scan places-scan.log 300 --automate=places-scan --synthetic=50000 --synthetic-rate=10000 --ui-scale=1
  journey navigation navigation.log 300 --automate=navigation --ui-scale=1
  journey map-journey journey.log 400 --automate=journey --ui-scale=1
  # AERIAL-07: a deliberately small aerial budget, the current place outside breadth-first (kept), then beyond it (recovery).
  journey aerial-limit-24 walk-aerial-limit.log 200 --automate=walk-aerial-limit "--root=$W" --test-max-islands=24 --ui-scale=1
  journey aerial-limit-8 walk-aerial-limit.log 200 --automate=walk-aerial-limit "--root=$W" --test-max-islands=8 --ui-scale=1
  # UI scale 1.25 in this tier: planets-sound (above) runs at 1.25; the full repeats of explore, places and planets at
  # 1.25 are in the release tier (AD-88).
  # The same planetary system on the bounded real fixture: links, an empty room, and a WSL folder.
  journey planets-fixture planets-fixture.log 300 --automate=planets-fixture "--root=$W" --vis=planets --test-shell=record --ui-scale=1 "--wsl-root=${FILESCAPE_WSL_FIXTURE:-}" --tier=functional
  # PLANET-76..78: the overview discovers by itself (deep fixture, treated as a broad place so only discovery lists it):
  # levels at 0/10/30 s, no jumps, select/zoom/pause/land/return during discovery. FileScape.Fixtures create-deep makes it.
  DEEP="$(ls -1d "$FIX"/deep-*/"Deep Atlas" 2>/dev/null | sort | tail -1)"
  if [[ -n "$DEEP" ]]; then
    # --test-play-discovery=off (PLANET-90): the 0 s picture stays the visit's own listings, so 0/10/30 s measure the overview.
    journey planets-overview-discovery planets-overview-discovery.log 300 --automate=planets-overview-discovery "--root=$(wslpath -w "$DEEP")" --test-broad --test-play-discovery=off --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
    # PLANET-90..93 (AD-77): discovery while walking, then the overview's level of detail and navigation, on the same fixture.
    journey planets-play-discovery planets-play-discovery.log 200 --automate=planets-play-discovery "--root=$(wslpath -w "$DEEP")" --test-broad --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
    journey planets-overview-navigate planets-overview-navigate.log 200 --automate=planets-overview-navigate "--root=$(wslpath -w "$DEEP")" --test-broad --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  else
    skip_step planets-overview-discovery "no deep fixture under $FIX (FileScape.Fixtures create-deep)"
  fi
  # PLANET-101..107 (AD-81): the overview follows attention at any depth on the vast fixture (16 regions, ≈ 46,000
  # folders, routes 18 deep): distant branches, a route 14 levels down, land and reopen, return; every neighbourhood
  # complete and drawn; the indicator fits at UI 1.0 and 1.25. FileScape.Fixtures create-vast makes it.
  VAST="$(ls -1d "$FIX"/vast-*/"Vast Reach" 2>/dev/null | sort | tail -1)"
  if [[ -n "$VAST" ]]; then
    journey planets-overview-attention planets-overview-attention.log 400 --automate=planets-overview-attention "--root=$(wslpath -w "$VAST")" --test-broad --test-play-discovery=off --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
    # PLANET-178 (AD-96): the stall guard. Walking 20 s at the vast root while background discovery lists (--test-broad:
    # nothing is listed ahead), then six landings: no frame over 250 ms, and no world in the sky composed on the main
    # thread. Wall-clock frames, so it runs alone (REALTIME_JOURNEYS); with --measure the distributions are the record.
    journey planets-stalls planets-stalls.log 200 --automate=planets-stalls "--root=$(wslpath -w "$VAST")" --test-broad --stalls-route=walk,land --stalls-walk-seconds=20 --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
    # LSKY-12 (AD-107): the surface sky at the Vast root once its visit has listed it: at least 600 far bodies drawn one by
    # one, the nebula kept, a later merge taken in (planets-living-sky --part=vast).
    journey planets-living-sky-vast planets-living-sky.log 300 --automate=planets-living-sky --part=vast "--root=$(wslpath -w "$VAST")" --vis=planets --test-shell=record --ui-scale=1 --tier=functional --test-celestial=subtle
  else
    skip_step planets-overview-attention "no vast fixture under $FIX (FileScape.Fixtures create-vast)"
    skip_step planets-stalls "no vast fixture under $FIX (FileScape.Fixtures create-vast)"
    skip_step planets-living-sky-vast "no vast fixture under $FIX (FileScape.Fixtures create-vast)"
  fi
  # Finding "home" on the WSL distribution's root from the arrival (lists only the root's own entries; never enters home;
  # --test-play-discovery=off: a real root, so nothing is listed in the background while the probe stands there).
  journey planets-discover-wsl-root planets-discover.log 200 --automate=planets-discover "--root=\\\\wsl.localhost\\${WSL_DISTRO_NAME:-Ubuntu-24.04}\\" --find=home --test-play-discovery=off --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # PLANET-58: a near and a far launcher lined up on a crowded world (a fixture shaped like a distribution's root, made
  # if missing, and Constellations on the Starter Sky): both named, attached, the near one larger, both clickable.
  ROOTLIKE="$(ls -1d /tmp/filescape-wsl-fixtures/rootlike-* 2>/dev/null | sort | tail -1)"
  [[ -z "$ROOTLIKE" && $LIST == 0 ]] && "$REPO/tools/make-wsl-fixture.sh" --root-like >/dev/null && ROOTLIKE="$(ls -1d /tmp/filescape-wsl-fixtures/rootlike-* 2>/dev/null | sort | tail -1)"
  journey planets-near-far-root planets-near-far.log 200 --automate=planets-near-far "--root=\\\\wsl.localhost\\${WSL_DISTRO_NAME:-Ubuntu-24.04}${ROOTLIKE//\//\\}" --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  journey planets-near-far-sample planets-near-far.log 250 --automate=planets-near-far --root=sample --world=Constellations --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # PLANET-59: ordinary worlds' relief on a small and a large Starter Sky world: pads and landings level, feet on the
  # ground every frame of a walk up the highest nearby rise.
  journey planets-relief planets-relief.log 250 --automate=planets-relief --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # PLANET-60: the sky's slow turn (far below camera drift standing still) and a shooting star standing and in flight;
  # none just after a landing or in the overview.
  journey planets-sky planets-sky.log 200 --automate=planets-sky --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # CMOT-1..21 (AD-106): the worlds' slow motion: its Settings row by mouse and keys, the clock through Off, a background
  # window, the overview and a skip; then the surface's and the overview's own checks.
  journey planets-celestial planets-celestial.log 300 --automate=planets-celestial --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # LSKY-1..23 (AD-107): the living surface sky, --part=all (PlanetsProbe.LivingSky*.cs): the clock (F); pace, calm, rest,
  # pads, tidal, landing, off (M); field, discovery (U); pick, occlusion, labels, rings, focus, doubleclick, travel-far (N);
  # transition (I). Subtle is fixed so a system asking for less motion cannot stop the clock. The parts vast (VAST block
  # below), stress (--test-sky-population, the performance runner) and clip (recordings) run only when named.
  journey planets-living-sky planets-living-sky.log 700 --automate=planets-living-sky --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional --test-celestial=subtle
  # PLANET-67/68: vertical look (drags up and down) on arrival, after and while walking, the overlook view, after a
  # landing, a Hazard World and the overview; every step of a sweep tilts the view; the wheel zooms during the arrival.
  journey planets-look planets-look.log 250 --automate=planets-look --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # This computer -> the WSL root -> the WSL fixture's real repository (workbench) -> a child folder -> home (never C:\).
  # PLANET-42..44: file actions on the workbench, world icons and pads (double-click opens through the deliberate Open,
  # recorded; a faked refusal is reported); the arrival framing in motion; reading a long real README (needs
  # FILESCAPE_WSL_README, the path tools/make-wsl-fixture.sh --readme prints; without it that step is left out).
  journey planets-actions planets-actions.log 300 --automate=planets-actions --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  journey planets-arrival planets-arrival.log 300 --automate=planets-arrival --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  if [[ -n "${FILESCAPE_WSL_README:-}" ]]; then journey planets-reading planets-reading.log 200 --automate=planets-reading "--root=$FILESCAPE_WSL_README" --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  else skip_step planets-reading "FILESCAPE_WSL_README not set (tools/make-wsl-fixture.sh --readme)"; fi
  journey planets-route-hub planets-route-hub.log 300 --automate=planets-route-hub --root=hub --vis=planets --test-shell=record --ui-scale=1 "--repo=${FILESCAPE_WSL_FIXTURE:+$FILESCAPE_WSL_FIXTURE\\project}" --tier=functional
  # PLANET-45: the root landmarks (solid; E: terminal here, the path's forms, places) on fixture folders whose names have
  # spaces, shown with a root's look (never C:\ itself); the WSL panel's "/" goes to the distribution's real root.
  [[ $LIST == 1 ]] || for d in "$FIX/dir with spaces" "/tmp/filescape-wsl-fixtures/dir with spaces"; do
    mkdir -p "$d/src" "$d/docs"; [[ -f "$d/README.md" ]] || echo "# A folder with spaces" > "$d/README.md"; [[ -f "$d/notes.txt" ]] || echo notes > "$d/notes.txt"
  done
  journey planets-landmarks planets-landmarks.log 300 --automate=planets-landmarks "--root=$(wslpath -w "$FIX/dir with spaces")" "--wsl-root=\\\\wsl.localhost\\${WSL_DISTRO_NAME:-Ubuntu-24.04}\\tmp\\filescape-wsl-fixtures\\dir with spaces" --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # PLANET-55/56: the telescope's cue on the walk up and E there; the bell tower walked onto and under, rung by a twirl
  # underneath (not by a jump, not beside it), swinging, opening nothing.
  journey planets-lookouts planets-lookouts.log 300 --automate=planets-lookouts --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # AD-79 (PLANET-97/98): which music plays where: the world's arrangement as before, the Lydian overlook up at the
  # telescope, the star chart in the overview, the world's music back after each, a return resuming the overlook, and the
  # minimum dwell through quick hops; no underruns in the ≈ 4 min run.
  journey planets-music planets-music.log 420 --automate=planets-music --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # 2026-11-16 (PLANET-39..41): the Destinations tree, trips hop by hop and their Stop, Locations, favourites; one folder
  # held "still listing" by the delay instrument; then the fixture's inaccessible folder as the list shows it.
  journey planets-navigation planets-navigation.log 300 --automate=planets-navigation --root=sample --vis=planets --test-shell=record --ui-scale=1 --test-list-delay-ms=12000 "--test-list-delay-match=Pressed Flowers" --tier=functional
  journey planets-navigation-denied planets-navigation-denied.log 200 --automate=planets-navigation-denied "--root=$R" --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # 2026-11-17 (PLANET-51..53): typing in Destinations never reaches a shortcut, the keyboard route through its results;
  # the reader at both sizes (wheel, keys, Expand, Enter/Open, links). The reader needs FILESCAPE_WSL_README (from
  # tools/make-wsl-fixture.sh --readme, which now also writes guide.md); without it that step is left out.
  journey planets-destinations-keys planets-destinations-keys.log 300 --automate=planets-destinations-keys --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # 2026-11-19 (PLANET-69/70, AD-68): every keyboard panel (Destinations, Locations, Open location, Settings, the reader),
  # opened by shortcut and toolbar, typed into key by key at once and from its results, after travel and in the overview.
  journey planets-dialog-keys planets-dialog-keys.log 420 --automate=planets-dialog-keys --root=sample --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  # 2026-11-29 (SHOT-01..13, AD-100/101): F12 and the camera button in Planets, the overview, the telescope and Places; the picture is
  # clean (no interface) and still (frozen while walking); file and recorded clipboard agree; a burst and the bound;
  # Settings and Destinations open; a folder that is a file. Its folder is under --out (a Unicode name, its own prefs).
  journey planets-screenshot planets-screenshot.log 300 --automate=planets-screenshot --root=sample --vis=planets --test-shell=record "--prefs=$OUTW\\planets-screenshot\\prefs.json" --ui-scale=1 --tier=functional
  # 2026-11-19 (fifth follow-up): departures from the pad and feet-first landings (PLANET-81/82); the overview's Enter lands
  # or says why, on the root-like fixture with the home listing held back (PLANET-83); the selection card's actions in every
  # view (PLANET-87); the picture gallery and its bounded viewer (PLANET-96).
  journey planets-travel planets-travel.log 300 --automate=planets-travel --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  journey planets-overview-enter planets-overview-enter.log 420 --automate=planets-overview-enter "--root=\\\\wsl.localhost\\${WSL_DISTRO_NAME:-Ubuntu-24.04}${ROOTLIKE//\//\\}" --test-list-delay-ms=6000 --test-list-delay-match=home --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  journey planets-selection-actions planets-selection-actions.log 300 --automate=planets-selection-actions --root=sample --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  journey planets-gallery planets-gallery.log 300 --automate=planets-gallery --root=gallery --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  # 2026-11-20 (sixth pass, stream 6): the same journey on the stress fixture with its crowds of 3, 30 and 300 pictures
  # (PLANET-130..136: Windows' thumbnails, the bounds at every count, inheritance, the stray highlight).
  GALLERYFIX="$(ls -1d "$FIX"/gallery-*/"Picture Gallery" 2>/dev/null | sort | tail -1)"
  if [[ -n "$GALLERYFIX" && -d "$(dirname "$GALLERYFIX")/Crowd of 300" ]]; then
    journey planets-gallery-fixture planets-gallery.log 420 --automate=planets-gallery "--root=$(wslpath -w "$GALLERYFIX")" --vis=planets --test-shell=record --ui-scale=1 "${F[@]}"
  else skip_step planets-gallery-fixture "no gallery fixture with crowds (FileScape.Fixtures.dll create-gallery)"; fi
  if [[ -n "${FILESCAPE_WSL_README:-}" ]]; then journey planets-reader planets-reader.log 200 --automate=planets-reader "--root=$FILESCAPE_WSL_README" --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  else skip_step planets-reader "FILESCAPE_WSL_README not set (tools/make-wsl-fixture.sh --readme)"; fi
  # 2026-11-20 (seventh pass, stream T, PLANET-152..156): every text surface on names and texts that look like markup,
  # each fitted and screenshotted at the representative window sizes and UI scales (FileScape.Fixtures create-markup).
  MARKUPFIX="$(ls -1d "$FIX"/markup-*/"Markup Names" 2>/dev/null | sort | tail -1)"
  if [[ -n "$MARKUPFIX" ]]; then journey planets-text planets-text.log 420 --automate=planets-text "--root=$(wslpath -w "$MARKUPFIX")" --vis=planets --test-shell=record --ui-scale=1 --tier=functional
  else skip_step planets-text "no markup-names fixture under $FIX (FileScape.Fixtures.dll create-markup)"; fi
fi

if [[ "$LEVEL" == release ]]; then
  # UI scaling changes the HUD, signs, drawer and picking geometry: these journeys repeat at 1.25. AD-88 (TEST-08): their
  # assertions are the same as at 1.0 (the 2026-11-20 full run: identical PASS lines), so they moved here from full
  # (≈ 136 s of every full run); planets-sound keeps a 1.25 run in the smoke tier and up.
  journey explore-ui1.25 walk-explore.log 300 --automate=walk-explore "--root=$W" --ui-scale=1.25 --tier=functional
  journey places-ui1.25 places.log 300 --automate=places "--root=$R" --ui-scale=1.25 --tier=functional
  journey planets-ui1.25 planets-journey.log 300 --automate=planets-journey --root=sample --vis=planets --test-shell=record --ui-scale=1.25 --tier=functional
  journey planets-celestial-settings-ui1.25 planets-celestial.log 200 --automate=planets-celestial --celestial-part=settings --root=sample --vis=planets --test-shell=record --ui-scale=1.25 --tier=functional
  journey walk-ui1.25 walk.log 420 --automate=walk "--root=$W" --ui-scale=1.25 --tier=functional
  run_queued   # the journeys so far (AD-91), before the measurement and the real-input probes
  journey walk-perf walk-perf.log 200 --automate=walk-perf "--root=$W" --ui-scale=1
  run_queued   # walk-perf (real-time) runs alone, after the queued journeys; its lines are read next
  grep -h 'perf ' "$OUT/walk-perf/walk-perf.log" 2>/dev/null | sed 's/^/    /' | tee -a "$SUM"
  TOOLS_W="$OUTW\\tools"; mkdir -p "$OUT/tools"; cp "$REPO"/tools/os-walk-probe.ps1 "$REPO"/tools/os-input-probe.ps1 "$REPO"/tools/os-righthold-repeat.ps1 "$REPO"/tools/os-planets-probe.ps1 "$OUT/tools/"
  for sc in 1 1.25; do
    probe_step "os-ui$sc" 360 "$OUT/os-ui$sc/os-walk-results.txt" "real OS input" \
      powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$TOOLS_W\\os-walk-probe.ps1" -Exe "$EXEW" -Root "$W" -Out "$OUTW\\os-ui$sc" -UiScale $sc -ChainRoot "$W\\Journeys\\Coast\\Harbour\\Pier"
  done
  # Planets with real input (2026-11-15): controls (drags, clicks, focus), the sample route, and a person's first launch
  # with the walkthrough on a clean settings profile. Input goes only to the FileScape these probes start.
  for mode in Controls Route Tutorial Hazard; do
    a=(); [[ $mode != Controls ]] && a=("-$mode")
    probe_step "os-planets-$mode" 600 "$OUT/os-planets-$mode/os-planets.log" "real OS input" \
      powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$TOOLS_W\\os-planets-probe.ps1" -Exe "$EXEW" -Out "$OUTW\\os-planets-$mode" "${a[@]}"
  done
  recording_step planets-recording 400 "$OUT/planets-recording.avi" \
    "$EXE" --write-movie "$OUTW\\planets-recording.avi" --fixed-fps 30 -- --automate=planets-reel --root=sample --vis=planets --test-shell=record "--out=$OUTW\\planets-recording" --window=1280x720 --ui-scale=1 --tier=functional
  # CMOT-18 (AD-106): celestial motion at its real speed, to judge by eye: standing on the Starter Sky, its overview, a flight out and back.
  for clip in surface overview flight; do
    recording_step "planets-celestial-clip-$clip" 400 "$OUT/planets-celestial-clip-$clip.avi" \
      "$EXE" --write-movie "$OUTW\\planets-celestial-clip-$clip.avi" --fixed-fps 30 -- --automate=planets-celestial "--celestial-part=clip-$clip" --root=sample --vis=planets --test-shell=record "--out=$OUTW\\planets-celestial-clip-$clip" --window=1280x720 --ui-scale=1 --tier=functional
  done
  recording_step recording 400 "$OUT/explore-recording.avi" \
    "$EXE" --write-movie "$OUTW\\explore-recording.avi" --fixed-fps 30 -- --automate=walk-explore "--root=$W" "--out=$OUTW\\recording" --window=1280x720 --ui-scale=1
fi

run_queued   # the smoke and full tiers' journeys (AD-91; the release tier ran its own above)
BG_NOTE="ran beside build and tests-windows"; bg_wait tests-wsl   # the fast tier (the others waited before the journeys)
APPDATA_W="$(cd /mnt/c && cmd.exe /d /c "echo %APPDATA%" 2>/dev/null | tr -d '\r')"
[[ $LIST == 0 && -n "$APPDATA_W" && -d "$(wslpath "$APPDATA_W")/FileScape" ]] && log "note: %APPDATA%\\FileScape exists (your preferences; probes never read or write it)"
exit $(( FAILS > 0 ? 1 : 0 ))
}
# Bash reads a script as it runs; wrapping the body in main() means an edit during a run cannot change the run.
main "$@"