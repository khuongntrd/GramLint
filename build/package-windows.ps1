# Builds a self-contained GramLint for Windows. Usage: build\package-windows.ps1 [-Rid win-x64|win-arm64]
param([string]$Rid = "win-x64")
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\.."
$out = "$root\artifacts\$Rid"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish "$root\src\GramLint\GramLint.csproj" -c Release -r $Rid --self-contained -o "$out\GramLint"
Compress-Archive -Path "$out\GramLint\*" -DestinationPath "$out\GramLint-$Rid.zip"
Write-Host "Built $out\GramLint\GramLint.exe and $out\GramLint-$Rid.zip"
