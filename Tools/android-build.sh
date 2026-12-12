#!/usr/bin/env bash
# The Google Play App Bundle: android/crosswind.aab, signed with the upload key.
#
# Unity runs in batch mode, and a project can only be open once, so this is run from a second checkout while the
# Editor keeps the main one (and stays on iOS):
#   git worktree add ../crosswind-android main            # once
#   rsync -a --exclude '*.lock' --exclude EditorInstance.json Library/ ../crosswind-android/Library/   # once: skips the long first import
#   git -C ../crosswind-android pull && ../crosswind-android/Tools/android-build.sh
# Batch mode also keeps the advert library's dependency resolver from stopping the build with a question.
#
# The upload key is not in the repo: ~/.android-keys/crosswind-upload.properties (keystore=, alias=, password=) beside
# its .jks. Nothing here prints it, and the build wipes it from the project settings when it ends. Keep a copy of
# both files somewhere safe: Play only takes bundles signed with this key.
#
# Version code: the number of commits (ANDROID_VERSION_CODE overrides); version name: the project's (APP_VERSION overrides).
set -euo pipefail
HERE="$(cd "$(dirname "$0")/.." && pwd)"
KEY_FILE="${ANDROID_KEY_PROPERTIES:-$HOME/.android-keys/crosswind-upload.properties}"
[ -r "$KEY_FILE" ] || { echo "no upload key at $KEY_FILE"; exit 1; }
if unity status 2>/dev/null | awk -v r="$HERE" '$3 == r' | grep -q .; then
  echo "an Editor has $HERE open: build from the second checkout (see the top of this script)"; exit 1
fi
EDITOR_VERSION="$(sed -n 's/^m_EditorVersion: //p' "$HERE/ProjectSettings/ProjectVersion.txt")"
UNITY_BIN="${UNITY:-$HOME/Unity/Hub/Editor/$EDITOR_VERSION/Editor/Unity}"
read_key() { sed -n "s/^$1=//p" "$KEY_FILE" | head -1; }
export ANDROID_KEYSTORE="$(read_key keystore)" ANDROID_KEY_ALIAS="$(read_key alias)" ANDROID_KEYSTORE_PASSWORD="$(read_key password)"
# Test bundles (the default) show test adverts and mark statistics test; ANDROID_DISTRIBUTION=production for the store.
export ANDROID_DISTRIBUTION="${ANDROID_DISTRIBUTION:-test}"
echo "distribution: $ANDROID_DISTRIBUTION"
export ANDROID_VERSION_CODE="${ANDROID_VERSION_CODE:-$(git -C "$HERE" rev-list --count HEAD)}"
# Only a committed state is built, and the bundle is written fresh: an old crosswind.aab can never pass for this one.
COMMIT="$(git -C "$HERE" rev-parse HEAD)"
if [ -n "$(git -C "$HERE" status --porcelain --untracked-files=no)" ] && [ -z "${ANDROID_ALLOW_DIRTY:-}" ]; then
  echo "uncommitted changes in $HERE: commit them first (ANDROID_ALLOW_DIRTY=1 for a throwaway build)"; exit 1
fi
mkdir -p "$HERE/android"
rm -f "$HERE/android/crosswind.aab" "$HERE/android/crosswind.aab.json"
LOG="$HERE/android/build.log"
rm -f "$HERE/Temp/UnityLockfile"          # a killed Editor leaves it, and batch mode then refuses the project
WAIT=()
[ -n "${UNITY_LOCK:-}" ] && WAIT=(flock "$UNITY_LOCK")       # one batch Unity at a time on this machine
began=$(date +%s)
status=0
"${WAIT[@]}" "$UNITY_BIN" -batchmode -nographics -projectPath "$HERE" -buildTarget Android \
  -executeMethod Crosswind.EditorTools.AndroidBuild.Build -logFile "$LOG" || status=$?
unset ANDROID_KEYSTORE_PASSWORD
echo "Unity ran for $(( $(date +%s) - began ))s; version code $ANDROID_VERSION_CODE"
grep "\[Crosswind\] Android build" "$LOG" | tail -2 || true
grep -E "error CS|BUILD FAILED|What went wrong" -A3 "$LOG" | head -24 || true
[ "$status" -eq 0 ] || { echo "Unity exited $status (log: $LOG)"; exit "$status"; }
[ -s "$HERE/android/crosswind.aab" ] || { echo "Unity reported success but wrote no bundle (log: $LOG)"; exit 1; }
# What this bundle is, beside it: the full commit, the version code and its SHA-256 (check before uploading).
SHA="$(sha256sum "$HERE/android/crosswind.aab" | cut -d' ' -f1)"
DIRTY=false; [ -n "${ANDROID_ALLOW_DIRTY:-}" ] && DIRTY=true
printf '{"commit":"%s","versionCode":%s,"distribution":"%s","sha256":"%s","allowedDirty":%s,"built":"%s"}\n' \
  "$COMMIT" "$ANDROID_VERSION_CODE" "$ANDROID_DISTRIBUTION" "$SHA" "$DIRTY" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" > "$HERE/android/crosswind.aab.json"
cat "$HERE/android/crosswind.aab.json"
ls -lh "$HERE/android/crosswind.aab"
