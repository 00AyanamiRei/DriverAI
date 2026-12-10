#define MyAppName "DriverAI"
#define MyAppVersion "0.3.0"
#define MyAppPublisher "DriverAI"
#define MyAppExeName "DriverAI.App.exe"
#define MyAppAUMID "DriverAI.Desktop.App"

[Setup]
AppId={{A2B2C2B0-4F10-49D1-BFC1-76C6220F3EB0}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
; Встановлення виключно в Program Files (без вибору користувачем)
DefaultDirName={commonpf}\{#MyAppName}
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultGroupName={#MyAppName}
OutputDir=..\artifacts\installer
OutputBaseFilename=DriverAI-Setup-{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; Шлях до зібраного self-contained або framework-dependent релізу
Source: "..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Dirs]
Name: "{commonappdata}\DriverAI"
Name: "{commonappdata}\DriverAI\Logs"
Name: "{commonappdata}\DriverAI\Backups"

[Icons]
; Ярлик у меню «Пуск» із заданим AppUserModelID для Toast-сповіщень
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "{#MyAppAUMID}"

[Run]
; Суворий ACL на %ProgramData%\DriverAI\:
; /inheritance:r — прибираємо успадковані права (щоб Users не могли писати)
; SYSTEM і Administrators — повний доступ (F), Users — лише читання і виконання (RX)
Filename: "icacls.exe"; Parameters: """{commonappdata}\DriverAI"" /inheritance:r /grant:r ""*S-1-5-18:(OI)(CI)F"" ""*S-1-5-32-544:(OI)(CI)F"" ""*S-1-5-32-545:(OI)(CI)RX"""; Flags: runhidden waituntilterminated

; Опційний запуск після встановлення
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
