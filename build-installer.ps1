# One-Click Windows Installer Builder
# Outputs: dist\EuroNav-Windows-Setup.exe
$ErrorActionPreference = "Stop"

Write-Host "==> 1/2 Publishing self-contained single-file .NET 8 Windows executable..." -ForegroundColor Cyan
dotnet publish .\EuroNav.WindowsBridge.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\publish\win-x64

Write-Host "==> 2/2 Compiling Windows Installer (.exe) via Inno Setup 6..." -ForegroundColor Cyan
$iscc = @(
  "$env:ProgramFiles(x86)\Inno Setup 6\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
  Write-Host "Inno Setup 6 not found. Install via: winget install JRSoftware.InnoSetup" -ForegroundColor Yellow
  Write-Host "Standalone executable is ready at: publish\win-x64\EuroNav.WindowsBridge.exe" -ForegroundColor Green
  exit 0
}

& $iscc ".\installer\EuroNavSetup.iss"
Write-Host ""
Write-Host "SUCCESS! Installer created at: dist\EuroNav-Windows-Setup.exe" -ForegroundColor Green
