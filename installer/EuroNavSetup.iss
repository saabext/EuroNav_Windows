; EuroNav Telemetry — Inno Setup 6 Windows Installer Script
; Produces: dist\EuroNav-Windows-Setup.exe
; Requires: Inno Setup 6 (https://jrsoftware.org/isinfo.php)

#define MyAppName "EuroNav Telemetry Bridge"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "EuroNav Telemetry"
#define MyAppExeName "EuroNav.WindowsBridge.exe"

[Setup]
AppId={{8D4F6A2E-1B9C-4E7A-9F31-7A42D98E2C11}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\EuroNav Telemetry Bridge
DefaultGroupName={#MyAppName}
OutputDir=..\dist
OutputBaseFilename=EuroNav-Windows-Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Additional shortcuts:"
Name: "startup"; Description: "Start EuroNav Bridge automatically when Windows signs in"; GroupDescription: "Background service:"
Name: "firewall"; Description: "Allow TCP port 25555 in Windows Firewall (required for Android LAN connection)"; GroupDescription: "Local Network Access:"

[Files]
Source: "..\publish\win-x64\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{#MyAppName} (Demo Mode)"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--demo"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userstartup}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: startup

[Run]
Filename: "netsh"; Parameters: "advfirewall firewall add rule name=""EuroNav ETS2 Telemetry (TCP 25555)"" dir=in action=allow protocol=TCP localport=25555 profile=private"; Flags: runhidden; Tasks: firewall; StatusMsg: "Configuring Windows Firewall for local Wi-Fi telemetry..."
Filename: "netsh"; Parameters: "http add urlacl url=http://+:25555/ user=Everyone"; Flags: runhidden; Tasks: firewall; StatusMsg: "Reserving LAN HTTP/WebSocket port 25555..."
Filename: "{app}\{#MyAppExeName}"; Description: "Launch EuroNav Telemetry Bridge now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "netsh"; Parameters: "advfirewall firewall delete rule name=""EuroNav ETS2 Telemetry (TCP 25555)"""; Flags: runhidden
Filename: "netsh"; Parameters: "http delete urlacl url=http://+:25555/"; Flags: runhidden
