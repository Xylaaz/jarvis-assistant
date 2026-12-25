# Builds JARVIS on Windows. Needs the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0
# usage:  ./build.ps1 [-Package C:\path\to\extracted\JARVIS]
param([string]$Package = "")
$ErrorActionPreference = "Stop"; Set-Location $PSScriptRoot
dotnet run --project tests/Jarvis.Tests -c Release; if ($LASTEXITCODE) { throw "Tests failed" }
$out = "dist/JARVIS"; dotnet publish src/Jarvis.App -c Release -o $out; if ($LASTEXITCODE) { throw "Build failed" }
Copy-Item voices $out -Recurse -Force
# Reuse the speech engine and private runtime from the portable package.
if ($Package) { foreach ($d in "whisper","runtime","natural","brain") { Copy-Item (Join-Path $Package $d) $out -Recurse -Force } }
else { Write-Host "No -Package given: voice input needs the 'whisper' folder, and the app will use the .NET 10 Desktop Runtime installed on this PC." }
Write-Host "Done. Start $out\JARVIS.exe"
