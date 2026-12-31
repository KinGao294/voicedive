#!/bin/sh
# Runs sentences against a made-up screen and prints what would be said and done. Touches no real window, mouse or keyboard.
# VOICEDIVE_ALOUD=1 also says the replies out loud, and the log tells how long each took to start. VOICEDIVE_LANG=en rehearses in English. The key comes from the environment or a separate development keychain item, never from the app's own item.
set -eu
cd "$(dirname "$0")/.."
KEY="${OPENROUTER_API_KEY:-$(security find-generic-password -s voicedive-dev-openrouter -w)}"
printf '%s\n' "$KEY" | perl -e 'alarm 40; exec @ARGV' .build/debug/VoiceDive ${VOICEDIVE_LANG:+-lang $VOICEDIVE_LANG} --rehearse "$@" 2>&1 | grep -vE 'eyes [0-9]|network'
