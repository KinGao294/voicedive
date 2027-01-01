#!/bin/bash
# What the Windows machine in the cloud does: windows/ci.sh rules | desktop | sound | package. Results go to out/.
set -euo pipefail
cd "$(dirname "$0")/.."; mkdir -p out
MODEL=sherpa-onnx-x-asr-160ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05
ps() { powershell -NoProfile -ExecutionPolicy Bypass -Command "$1"; }

model() {
    dotnet build windows/Bench/Bench.csproj -c Release -v q -o bench
    [ -f model/bpe.vocab ] && return
    curl -sSfL "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/$MODEL.tar.bz2" | tar xj
    mkdir -p model && (cd "$MODEL" && mv encoder.int8.onnx decoder.onnx joiner.int8.onnx tokens.txt bpe.model ../model/); bench/Bench.exe vocabulary model
}
app() { dotnet publish windows/App/App.csproj -c Release -v q -p:Testing=$2 -o "$1"; cp -r model "$1/model"; du -sh "$1"; }
# Windows reads the English sentences itself; the Chinese ones are in Tests/voices, made with an open voice model.
voices() {
    ps "Add-Type -AssemblyName System.Speech; \$s = New-Object Speech.Synthesis.SpeechSynthesizer; \$f = New-Object Speech.AudioFormat.SpeechAudioFormatInfo 16000, Sixteen, Mono; New-Item -ItemType Directory -Force voices\\en | Out-Null
        foreach (\$l in @(@('open-notepad', 'Open Notepad.'), @('write', 'Type buy some milk tomorrow.'), @('scroll-down', 'Scroll down.'), @('click', 'Click Format.'), @('question', 'What is this text about?'))) { \$s.SetOutputToWaveFile(\"\$pwd\\voices\\en\\\$(\$l[0]).wav\", \$f); \$s.Speak(\$l[1]); \$s.SetOutputToNull() }"
    cp -r windows/Tests/voices/zh voices/zh
}

case "$1" in
rules) dotnet test windows/Tests/Tests.csproj --logger "console;verbosity=minimal" ;;
desktop)
    ps "(Get-CimInstance Win32_OperatingSystem).Caption; Add-Type -AssemblyName System.Windows.Forms; [string][Windows.Forms.Screen]::PrimaryScreen.Bounds;"
    model; app "测试 app" true; voices; bench/Bench.exe hear model voices/en/*.wav voices/zh/*.wav; bad=0
    for l in en zh; do echo "== $l"; bench/Bench.exe drive "测试 app/VoiceDive.exe" voices/$l out/$l $l || bad=1; done
    echo "== en, on a sharp screen"; bench/Bench.exe display 1920 1080 150; bench/Bench.exe drive "测试 app/VoiceDive.exe" voices/en out/sharp en || bad=1; exit $bad ;;
sound)   # a cable from the speaker to the microphone: the app hears the recordings, and also its own voice, through the real sound system
    git clone -q --depth 1 https://github.com/LABSN/sound-ci-helpers && powershell -NoProfile -ExecutionPolicy Bypass -File sound-ci-helpers/windows/setup_sound.ps1
    ps "Get-CimInstance Win32_SoundDevice | Format-Table Name, Status"
    # A PC in China has these; this machine has to fetch them, which takes long, so it begins right away.
    timeout 600 powershell -NoProfile -Command "foreach (\$n in 'TextToSpeech', 'OCR') { Add-WindowsCapability -Online -Name \"Language.\$n~~~zh-CN~0.0.1.0\" | Out-Null; \"\$n is here\" }" & fetch=$!
    model; app app true; voices; bad=0; bench/Bench.exe drive app/VoiceDive.exe voices/en out/en en aloud || bad=1
    wait $fetch || echo "no Chinese voice today"
    bench/Bench.exe drive app/VoiceDive.exe voices/zh out/zh zh aloud || bad=1; exit $bad ;;
package)
    model; app app false; version=$(sed -n 's/.*<Version>\(.*\)<.*/\1/p' windows/Directory.Build.props)
    # The hooks for tests must not be in what people get.
    if tr -d '\0' < app/VoiceDive.dll | grep -qa VOICEDIVE_; then echo "test hooks in the app"; exit 1; fi; rm -f app/*.pdb
    inno="/c/Program Files (x86)/Inno Setup 6"; curl -sSfL -o windows/ChineseSimplified.isl https://raw.githubusercontent.com/jrsoftware/issrc/is-6_7_1/Files/Languages/Unofficial/ChineseSimplified.isl
    MSYS_NO_PATHCONV=1 "$inno/ISCC.exe" /Qp "/DFiles=..\\app" "/DVersion=$version" windows/setup.iss; ls -l out
    setup() { ps "\$p = Start-Process '$1' '/VERYSILENT /SUPPRESSMSGBOXES /LOG=$(cygpath -w "$PWD/out/$2.txt")' -PassThru -Wait; '$2 ended with ' + \$p.ExitCode; exit \$p.ExitCode"; }
    there="$LOCALAPPDATA/Programs/VoiceDive"; new="out\\VoiceDive-$version-Windows-Setup.exe"; setup "$new" install; bench/Bench.exe welcome "$there/VoiceDive.exe" out
    # A newer version over one that is running, and everything gone afterwards, except what the user taught it.
    "$there/VoiceDive.exe" & sleep 4; setup "$new" update; "$there/VoiceDive.exe" --quiet & sleep 4; tasklist | grep VoiceDive
    taskkill //F //IM VoiceDive.exe; setup "$(cygpath -w "$there/unins000.exe")" uninstall; sleep 3; ls "$there" 2>/dev/null && exit 1; ls "$APPDATA/VoiceDive" ;;
esac
