#!/usr/bin/env bash
# Exports the iOS Xcode project from the running Editor (local Unity license) and publishes it as the
# `ios-latest` GitHub release assets that Codemagic's crosswind-testflight workflow (train app) builds and signs:
# ios-xcode.zip and ios-export.json, its stamp (the commit it was built from, the version, this run's id and the
# zip's SHA-256). The signing job runs Tools/check-export.py and refuses an export that doesn't match its stamp, isn't
# from a commit on main, or isn't the commit it was started for (EXPECT_COMMIT).
#   Tools/ios-export.sh            # needs the iOS Build Support module: unity install-modules -m ios
#   Tools/ios-export.sh --local    # export only, no upload (allowed with uncommitted edits)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
LOCAL=0; [ "${1:-}" = "--local" ] && LOCAL=1
cd "$ROOT"
# Only a committed state on main is published, so the stamp says exactly what is in it. The Unity Pipeline package
# and the Editor's own settings are local and don't change the game.
LOCAL_ONLY='^(Packages/manifest\.json|Packages/packages-lock\.json|ProjectSettings/EditorSettings\.asset|ProjectSettings/Packages/com\.unity\.pipeline/.*)$'
DIRTY=$(git status --porcelain --untracked-files=no | cut -c4- | grep -Ev "$LOCAL_ONLY" || true)
COMMIT=$(git rev-parse HEAD)
if [ "$LOCAL" = 0 ]; then
  [ -z "$DIRTY" ] || { echo "uncommitted edits; commit and merge them first, or use --local:"; echo "$DIRTY" | sed 's/^/  /'; exit 1; }
  git fetch -q origin main
  git merge-base --is-ancestor "$COMMIT" origin/main || { echo "$COMMIT is not on origin/main: merge it first"; exit 1; }
fi
VERSION=$(awk '/^  bundleVersion:/ { print $2 }' ProjectSettings/ProjectSettings.asset)
RUN="$(date -u +%Y%m%dT%H%M%SZ)-$$"
echo "exporting $COMMIT (version $VERSION), run $RUN"
LOG=~/.config/unity3d/Editor.log
# With a second Unity project open, Editor.log belongs to whichever Editor started last; read the log of the
# Editor that has this project open instead (its stdout, even if the file has since been renamed or deleted).
PID=$(unity status 2>/dev/null | awk -v r="$ROOT" '$3 == r { print $5 }' | head -1)
[ -n "$PID" ] && [ -r "/proc/$PID/fd/1" ] && LOG="/proc/$PID/fd/1"
unity command --project-path "$ROOT" editor.playmode stop >/dev/null 2>&1 || true
unity status --until-ready >/dev/null
START=$(date +%s)
# The eval's own timeout is short; the build carries on in the Editor, so wait for its result line in the log.
unity command --project-path "$ROOT" script eval --timeout 3000 --code \
  'UnityEditor.PlayerSettings.iOS.appleDeveloperTeamID = "PH4AKDQ4Q7"; Crosswind.EditorTools.BuildScript.BuildIos(); return 0;' >/dev/null 2>&1 || true
for i in $(seq 1 360); do
  [ "$(stat -c %Y "$ROOT/ios/Info.plist" 2>/dev/null || echo 0)" -ge "$START" ] && grep -q "\[Crosswind\] iOS build" "$LOG" && break
  sleep 5
done
grep "\[Crosswind\] iOS build" "$LOG" | tail -1
grep "\[Crosswind\] iOS build" "$LOG" | tail -1 | grep -q "Succeeded"
PLIST_VERSION=$(python3 -c "import plistlib,sys; print(plistlib.load(open(sys.argv[1],'rb'))['CFBundleShortVersionString'])" "$ROOT/ios/Info.plist")
[ "$PLIST_VERSION" = "$VERSION" ] || { echo "the export says version $PLIST_VERSION, the project $VERSION: an Editor still holding older settings?"; exit 1; }
# The build rewrites these; the project's own copies are the ones to keep.
(cd "$ROOT" && git checkout -q Assets/Settings ProjectSettings/ProjectSettings.asset ProjectSettings/TimeManager.asset 2>/dev/null || true; rm -rf Assets/Resources/PerformanceTestRun*)
[ "${1:-}" = "--local" ] && exit 0
mkdir -p "${TMPDIR:-/tmp}/crosswind-export"
ZIP="${TMPDIR:-/tmp}/crosswind-export/ios-xcode.zip"   # the asset keeps this file name
rm -f "$ZIP"
(cd "$ROOT" && zip -qry "$ZIP" ios -x "ios/*_DoNotShip/*")
ls -lh "$ZIP"
cd "$ROOT"
STAMP="$(dirname "$ZIP")/ios-export.json"
SHA=$(sha256sum "$ZIP" | cut -d' ' -f1)
python3 -c "import json,sys; json.dump(dict(commit=sys.argv[1], version=sys.argv[2], run=sys.argv[3], zip_sha256=sys.argv[4], exported_at=sys.argv[5]), open(sys.argv[6], 'w'), indent=1)" \
  "$COMMIT" "$VERSION" "$RUN" "$SHA" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$STAMP"
cat "$STAMP"; echo
gh release view ios-latest >/dev/null 2>&1 || gh release create ios-latest --prerelease --title "iOS Xcode export" --notes "Exported Xcode project for Codemagic (Tools/ios-export.sh), with its stamp ios-export.json."
gh release upload ios-latest "$ZIP" "$STAMP" --clobber
# The same pair under the commit's own tag: an EAS build fetches the export of the commit it was started from, never
# whatever ios-latest holds by the time it runs.
PINNED="ios-${COMMIT:0:12}"
gh release view "$PINNED" >/dev/null 2>&1 || gh release create "$PINNED" --prerelease --title "iOS Xcode export ${COMMIT:0:12}" --notes "Exported Xcode project of $COMMIT (Tools/ios-export.sh)." >/dev/null
gh release upload "$PINNED" "$ZIP" "$STAMP" --clobber
gh release edit ios-latest --notes "Exported Xcode project for Codemagic (Tools/ios-export.sh). Commit $COMMIT, version $VERSION, run $RUN, ios-xcode.zip SHA-256 $SHA." >/dev/null
echo "uploaded $COMMIT; start crosswind-testflight in Codemagic (train app, branch codemagic/crosswind) with EXPECT_COMMIT=$COMMIT"
