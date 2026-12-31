#!/bin/sh
# Builds the installer, build/VoiceDive-<version>.dmg.
#   scripts/package.sh          signs with Developer ID and has Apple notarise the app, so it opens on any Mac.
#                               Uses the paid developer account signed in to Xcode; TEAM_ID picks the team if there are several.
#                               The first run may create a Developer ID certificate in that account. The app is uploaded to Apple.
#   scripts/package.sh --resume picks up an app that Apple had not finished checking; nothing is built or uploaded again.
#                               The first app from a new account can take hours. WAIT_MINUTES (20) says how long to wait.
#   scripts/package.sh --signed signs with Developer ID but does not ask Apple: build/VoiceDive.zip, the file that scripts/install.sh downloads.
#                               macOS stops it when it comes from a browser, until the user chooses Open Anyway.
#   scripts/package.sh --local  no account, no upload; other Macs will refuse to open it.
# No password or key is read or stored by this script.
set -eu
cd "$(dirname "$0")/.."
APP=build/VoiceDive.app; A=build/notarise/VoiceDive.xcarchive   # kept, because it remembers the upload
if [ "${1:-}" = --resume ]; then
  [ -d "$A" ] || { echo "Nothing to resume."; exit 1; }
  APP=$A/Products/Applications/VoiceDive.app
else
  scripts/bundle.sh
fi
info() { /usr/libexec/PlistBuddy -c "Print $1" "$APP/Contents/Info.plist"; }
VERSION=$(info CFBundleShortVersionString); WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT

if [ "${1:-}" = --local ]; then
  DMG=build/VoiceDive-$VERSION-local.dmg
else
  DMG=build/VoiceDive-$VERSION.dmg
  DEST=upload; [ "${1:-}" != --signed ] || { DEST=export; A=$WORK/VoiceDive.xcarchive; }
  if [ "${1:-}" != --resume ]; then
  TEAM=${TEAM_ID:-$(security find-certificate -c "Apple Development" -p 2>/dev/null | openssl x509 -noout -subject 2>/dev/null | sed -nE 's/.*OU ?= ?([A-Z0-9]{10}).*/\1/p')}
  [ -n "$TEAM" ] || { echo "No developer team found. Sign in under Xcode > Settings > Accounts, or set TEAM_ID."; exit 1; }
  rm -rf "$A"; mkdir -p "$A/Products/Applications"; ditto "$APP" "$A/Products/Applications/VoiceDive.app"
  cat > "$A/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>ArchiveVersion</key><integer>2</integer>
<key>CreationDate</key><date>$(date -u +%Y-%m-%dT%H:%M:%SZ)</date>
<key>Name</key><string>VoiceDive</string>
<key>SchemeName</key><string>VoiceDive</string>
<key>ApplicationProperties</key><dict>
<key>ApplicationPath</key><string>Applications/VoiceDive.app</string>
<key>Architectures</key><array><string>arm64</string></array>
<key>CFBundleIdentifier</key><string>$(info CFBundleIdentifier)</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string>
<key>CFBundleVersion</key><string>$(info CFBundleVersion)</string>
<key>Team</key><string>$TEAM</string>
</dict></dict></plist>
P
  cat > "$WORK/options.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>method</key><string>developer-id</string>
<key>destination</key><string>$DEST</string>
<key>signingStyle</key><string>automatic</string>
<key>teamID</key><string>$TEAM</string>
</dict></plist>
P
  [ $DEST = export ] && echo "signing" || echo "signing and uploading to Apple"
  if ! xcodebuild -exportArchive -archivePath "$A" -exportOptionsPlist "$WORK/options.plist" -exportPath "$WORK/up" -allowProvisioningUpdates > "$WORK/log" 2>&1; then
    grep -E "^error" "$WORK/log" || tail -5 "$WORK/log"
    if grep -q "PLA Update" "$WORK/log"; then echo "Apple has a new developer agreement. The account holder must accept it at https://developer.apple.com/account, then run this again."; fi
    exit 1
  fi
  fi
  if [ $DEST = export ]; then
    codesign --verify --strict "$WORK/up/VoiceDive.app"; rm -f build/VoiceDive.zip
    ditto -c -k --keepParent "$WORK/up/VoiceDive.app" build/VoiceDive.zip; echo "built build/VoiceDive.zip"; exit 0
  fi
  echo "waiting for Apple to notarise it"
  end=$(($(date +%s) + ${WAIT_MINUTES:-20} * 60)); odd=0
  until xcodebuild -exportNotarizedApp -archivePath "$A" -exportPath "$WORK/done" > "$WORK/log" 2>&1; do
    if grep -q "is processing" "$WORK/log"; then odd=0; else odd=$((odd + 1)); fi
    if grep -q "^error: Rejected" "$WORK/log"; then
      echo "Apple refused it:"; for l in "$A"/Submissions/*/notarization-log.json; do plutil -extract statusSummary raw "$l"; done
      echo "Once that is put right, run scripts/package.sh again without --resume."; exit 1
    fi
    [ $odd -lt 3 ] || { grep -E "^error" "$WORK/log" || tail -5 "$WORK/log"; exit 1; }   # no answer three times running
    [ "$(date +%s)" -lt $end ] || { echo "Apple is still checking it. Run scripts/package.sh --resume later."; exit 2; }
    sleep 30
  done
  APP=$WORK/done/VoiceDive.app
  # Not spctl: it accepts anything on a Mac with Gatekeeper switched off.
  xcrun stapler validate -q "$APP"; codesign --verify --strict -R="notarized" --check-notarization "$APP"
fi

mkdir -p "$WORK/dmg/.background"; ditto "$APP" "$WORK/dmg/VoiceDive.app"; ln -s /Applications "$WORK/dmg/Applications"
# dmg.tiff is drawn by packaging/dmg.swift. dmg.DS_Store is Finder's record of the window: its size, where the icons sit, and the picture at /Volumes/VoiceDive/.background/dmg.tiff.
cp packaging/dmg.tiff "$WORK/dmg/.background/dmg.tiff"; cp packaging/dmg.DS_Store "$WORK/dmg/.DS_Store"
hdiutil create -quiet -ov -volname VoiceDive -srcfolder "$WORK/dmg" -fs APFS -format ULFO "$DMG"
echo "built $DMG"
