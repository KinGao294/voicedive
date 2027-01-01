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
        foreach (\$l in @(@('open-notepad', 'Open Notepad.'), @('write', 'Write: buy some milk tomorrow morning.'), @('scroll-down', 'Scroll down.'), @('question', 'What is this text about?'))) { \$s.SetOutputToWaveFile(\"\$pwd\\voices\\en\\\$(\$l[0]).wav\", \$f); \$s.Speak(\$l[1]); \$s.SetOutputToNull() }"
    cp -r windows/Tests/voices/zh voices/zh
}

case "$1" in
rules) dotnet test windows/Tests/Tests.csproj --logger "console;verbosity=minimal" ;;
desktop)
    ps "(Get-CimInstance Win32_OperatingSystem).Caption; Add-Type -AssemblyName System.Windows.Forms; [string][Windows.Forms.Screen]::PrimaryScreen.Bounds; Get-WindowsCapability -Online | Where-Object { \$_.Name -match 'OCR.*(en-US|zh-CN)|TextToSpeech.*(en-US|zh-CN)' } | Format-Table Name, State" || true
    model; app "测试 app" true; voices; bench/Bench.exe hear model voices/en/*.wav voices/zh/*.wav; bad=0
    for l in en zh; do echo "== $l"; bench/Bench.exe drive "测试 app/VoiceDive.exe" voices/$l out/$l $l || bad=1; done; exit $bad ;;
sound) echo "later" ;;
package) echo "later" ;;
esac
