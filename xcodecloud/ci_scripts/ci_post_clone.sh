#!/bin/sh
# Xcode Cloud, after the clone: bring in the Xcode project Unity exported.
# Unity cannot run on Apple's build machines, so the export is made on the studio PC (Tools/ios-export.sh or its
# equivalent) and published as this repository's `ios-latest` release. The project committed beside this script is a
# stand-in so Xcode Cloud has something to open; everything in it is replaced here.
set -eu
REPO="mrnickrushing/crosswind"
HERE="$CI_PRIMARY_REPOSITORY_PATH/xcodecloud"
TMP="$(mktemp -d)"
echo "Fetching the exported Xcode project from $REPO (ios-latest)"
curl -fsSL --retry 3 -o "$TMP/ios-xcode.zip" "https://github.com/$REPO/releases/download/ios-latest/ios-xcode.zip"
shasum -a 256 "$TMP/ios-xcode.zip"
unzip -q "$TMP/ios-xcode.zip" -d "$TMP/x"
test -d "$TMP/x/ios/Unity-iPhone.xcodeproj"
[ -f "$TMP/x/ios/EXPORT.json" ] && cat "$TMP/x/ios/EXPORT.json" || true
rm -rf "$HERE/Unity-iPhone.xcodeproj"
cp -R "$TMP/x/ios/." "$HERE/"
rm -rf "$TMP"
# Apple's builders don't resolve Swift packages on their own: they need the pinned versions beside the project.
# Unity's export carries none, so the pins from the last good build are kept next to this script.
SPM="$HERE/Unity-iPhone.xcodeproj/project.xcworkspace/xcshareddata/swiftpm"
mkdir -p "$SPM" && cp "$HERE/ci_scripts/Package.resolved" "$SPM/Package.resolved"
PLIST="$HERE/Info.plist"
# Xcode Cloud counts its builds from 1, but TestFlight already holds higher numbers from the earlier build
# machines. The offset keeps every cloud build above them.
BUILD=$((CI_BUILD_NUMBER + 100))
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $BUILD" "$PLIST"
/usr/libexec/PlistBuddy -c "Add :ITSAppUsesNonExemptEncryption bool false" "$PLIST" 2>/dev/null || /usr/libexec/PlistBuddy -c "Set :ITSAppUsesNonExemptEncryption false" "$PLIST"
echo "version $(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$PLIST") build $BUILD (cloud run $CI_BUILD_NUMBER)"
