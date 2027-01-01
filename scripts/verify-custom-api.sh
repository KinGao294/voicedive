#!/bin/bash
# Run from a checkout containing the change. No signing, installation, TCC changes or live API.
set -euo pipefail
cd "$(dirname "$0")/.."
base=${BASE_REV:-9cbafe3ea746c2e975093fda0f9b9ee4ae16786d}
[[ $(uname -s) == Darwin ]] || { echo "Requires macOS 26 and Swift 6.2+" >&2; exit 2; }
out=$(mktemp -d "${TMPDIR:-/tmp}/voicedive-check.XXXXXX")
echo "Evidence: $out"
exec > >(tee "$out/check.log") 2>&1
sw_vers
swift --version
unset OPENROUTER_API_KEY VOICEDIVE_ALOUD VOICEDIVE_FIXTURE_PORT VOICEDIVE_FILM
mkdir "$out/original"
git archive "$base" | tar -x -C "$out/original"
echo "=== baseline $base ==="
( cd "$out/original"; swift build; swift test )
echo "=== candidate $(git rev-parse HEAD) ==="
swift build --scratch-path "$out/build"
swift test --scratch-path "$out/build"
bin="$(swift build --scratch-path "$out/build" --show-bin-path)/VoiceDive"
python3 scripts/check-custom-api.py "$bin"
if [[ ${GALLERY:-0} == 1 ]]; then
    for lang in zh en; do
        for name in welcome-2 welcome-form welcome-custom; do
            "$bin" -lang "$lang" --gallery "$out/$lang" "$name" </dev/null
            test -s "$out/$lang/$name.png"
        done
        "$out/original/.build/debug/VoiceDive" -lang "$lang" --gallery "$out/original-$lang" welcome-2 </dev/null
        test -s "$out/original-$lang/welcome-2.png"
    done
    echo "Review $out/{zh,en,original-zh,original-en}/*.png for layout and legibility."
else
    echo "SKIP gallery (requires existing Screen Recording access and a GUI session; set GALLERY=1)"
fi
echo "PASS builds, Swift tests and mock rehearsal"
