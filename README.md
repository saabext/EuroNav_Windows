# EuroNav Windows Installer (.exe) Build Kit

Produces a standalone Windows installer (**EuroNav-Windows-Setup.exe**) that installs the self-contained C# .NET 8 ETS2 telemetry extractor, adds Start Menu & Startup shortcuts, and configures Windows Firewall + HTTP URL ACL for TCP port `25555`.

## Option A — Build Automatically on GitHub (No Local Tools Required)
1. Upload this folder to a GitHub repository.
2. Open the **Actions** tab → run **Build Windows Installer (.exe)**.
3. Download `EuroNav-Windows-Setup.exe` from the workflow artifacts.

## Option B — Build Locally on Windows 10 / 11
1. Install **.NET 8 SDK** (`winget install Microsoft.DotNet.SDK.8`) and **Inno Setup 6** (`winget install JRSoftware.InnoSetup`).
2. Right-click `build-installer.ps1` → **Run with PowerShell** (or run `./build-installer.ps1`).
3. Your installer will be generated at `dist\EuroNav-Windows-Setup.exe`.

## ETS2 Plugin Prerequisite
Place `scs-telemetry.dll` (from RenCloud's `scs-sdk-plugin`) inside:
`C:\Program Files (x86)\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\plugins\`

## Offline ts-map Tiles & POI Data
Copy your `ts-map` export folder as `tiles\` next to `EuroNav.WindowsBridge.exe` (containing `Tiles\{z}\{x}\{y}.png`, `TileMapInfo.json`, `Cities.json`, and `Overlays.json`).
The bridge automatically serves `http://<PC-IP>:25555/tiles/` with CORS enabled on the same port as live telemetry.
