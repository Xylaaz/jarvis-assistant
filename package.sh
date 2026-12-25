#!/bin/bash
# Cross-builds the portable Windows package on Linux/macOS. On Windows use build.ps1.
# usage: package.sh <windows .NET dir with host/ and shared/> <whisper bin dir> <runtime dll dir> <natural voice dir> <llama-server dir>
set -e
cd "$(dirname "$0")"; rm -rf dist/JARVIS; mkdir -p dist/JARVIS/{runtime,whisper,voices}
dotnet publish src/Jarvis.App -c Release -v q -o dist/JARVIS
rm -f dist/JARVIS/*.pdb
cp -r "$1/host" "$1/shared" dist/JARVIS/runtime/; rm -rf dist/JARVIS/runtime/shared/Microsoft.AspNetCore.App
cp "$2"/whisper-cli.exe dist/JARVIS/whisper/
mkdir -p dist/JARVIS/{brain,natural}; cp "$5"/llama-server.exe dist/JARVIS/brain/
for d in msvcp140.dll msvcp140_1.dll vcruntime140.dll vcruntime140_1.dll; do cp "$(find "$3" -iname "$d" | head -1)" dist/JARVIS/natural/; done
mkdir -p dist/JARVIS/natural; cp -r "$4"/. dist/JARVIS/natural/
cp -r voices/. dist/JARVIS/voices/; mkdir -p dist/JARVIS/licenses; cp -r docs/licenses/. dist/JARVIS/licenses/ 2>/dev/null || true
cp docs/SETUP.md dist/JARVIS/ 2>/dev/null || true
