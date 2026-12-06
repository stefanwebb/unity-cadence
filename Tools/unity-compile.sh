#!/bin/bash
# Compiles the Unity project in batch mode and prints C# compiler errors/warnings from the package
# and Assets. Usage: Tools/unity-compile.sh [projectPath] [-- extra Unity args, e.g. -executeMethod X.Y]
# A machine-wide lock serialises runs so parallel agents never start two Editors at once.
# Exit code: 0 = compiled cleanly, 1 = compile errors, 2 = Unity failed for another reason.
set -u
PROJECT="${1:-$(cd "$(dirname "$0")/.." && pwd)}"
shift || true
[ "${1:-}" = "--" ] && shift
UNITY="/Applications/Unity/Hub/Editor/6000.6.8f1/Unity.app/Contents/MacOS/Unity"
LOCK="/tmp/sonority-unity.lock"
LOG="$PROJECT/Logs/batch-compile.log"
mkdir -p "$PROJECT/Logs"

# Acquire lock (mkdir is atomic). Steal a lock older than 30 minutes.
waited=0
until mkdir "$LOCK" 2>/dev/null; do
  if [ -n "$(find "$LOCK" -maxdepth 0 -mmin +30 2>/dev/null)" ]; then rm -rf "$LOCK"; continue; fi
  [ $waited -eq 0 ] && echo "Waiting for another Unity batch run to finish..."
  waited=1; sleep 5
done
trap 'rm -rf "$LOCK"' EXIT

# Refuse to run if an interactive Editor already has this project open.
if [ -f "$PROJECT/Temp/UnityLockfile" ] && pgrep -f "Unity.app/Contents/MacOS/Unity.*$PROJECT" >/dev/null; then
  echo "An Editor already has $PROJECT open; close it first." ; exit 2
fi

"$UNITY" -batchmode -nographics -quit -projectPath "$PROJECT" -logFile "$LOG" "$@"
code=$?

errors=$(grep -E "error CS[0-9]+" "$LOG" | sort -u)
warnings=$(grep -E "warning CS[0-9]+" "$LOG" | grep -E "com.stefanwebb.sound|Assets/" | sort -u)
[ -n "$warnings" ] && { echo "== Warnings =="; echo "$warnings"; }
if [ -n "$errors" ]; then echo "== Errors =="; echo "$errors"; exit 1; fi
if [ $code -ne 0 ]; then
  echo "Unity exited with code $code. Last log lines:"; grep -E "Exception|Error|error" "$LOG" | tail -30; exit 2
fi
grep -E "^\[Sonority\]" "$LOG" | tail -50
echo "Compiled OK ($LOG)"
