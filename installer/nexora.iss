#define AppName "NEXORA"
#define AppVersion "0.1.0"

[Setup]
AppId={{B7C3F6B2-5C1E-4C57-9A1B-6E8E4A6F2A10}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=NEXORA
DefaultDirName={autopf}\NEXORA
DefaultGroupName=NEXORA
OutputDir=..\dist
OutputBaseFilename=NEXORA-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\src\Nexora.Desktop\Assets\nexora.ico
UninstallDisplayIcon={app}\Nexora.exe
PrivilegesRequired=admin
WizardStyle=modern

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Запускать NEXORA вместе с Windows"; Flags: unchecked
Name: "firewall"; Description: "Разрешить NEXORA доступ в частных сетях (нужно для подключения телефона по Wi-Fi)"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\NEXORA"; Filename: "{app}\Nexora.exe"
Name: "{autodesktop}\NEXORA"; Filename: "{app}\Nexora.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "NEXORA"; ValueData: """{app}\Nexora.exe"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "netsh.exe"; Parameters: "advfirewall firewall add rule name=""NEXORA"" dir=in action=allow program=""{app}\Nexora.exe"" enable=yes profile=private"; Flags: runhidden; Tasks: firewall
Filename: "{app}\Nexora.exe"; Description: "Запустить NEXORA"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "netsh.exe"; Parameters: "advfirewall firewall delete rule name=""NEXORA"""; Flags: runhidden
