; RAMnap — Inno Setup installer script
; Build: .\build-installer.ps1  (publish dulu ke dist\, lalu kompilasi script ini)
; Install per-user ke %LOCALAPPDATA%\Programs\RAMnap.
; Data aplikasi tetap di %LOCALAPPDATA%\RAMnap\settings.json dan TIDAK ikut terhapus saat uninstall.

#define MyAppName "RAMnap"
#define MyAppExeName "RAMnap.exe"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{9C8512EA-0232-4095-8ADC-DA685B88BAD3}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppPublisher=Adnan Syarif D.
DefaultDirName={localappdata}\Programs\RAMnap
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\dist-installer
OutputBaseFilename=RAMnap-Setup
SetupIconFile=..\Assets\RAMnap.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
WizardStyle=modern
SolidCompression=yes

[Languages]
Name: "indonesian"; MessagesFile: "Indonesian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Jalankan RAMnap otomatis saat login Windows (startup)"; GroupDescription: "Startup:"
Name: "desktopicon"; Description: "Buat shortcut di Desktop"; GroupDescription: "Shortcut:"; Flags: unchecked

[Files]
Source: "..\dist\RAMnap.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Startup per-user: muncul di Task Manager tab Startup, jalan dengan --background (langsung ke tray)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RAMnap"; ValueData: """{app}\{#MyAppExeName}"" --background"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Jalankan RAMnap"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM {#MyAppExeName} /F"; Flags: runhidden; RunOnceId: "KillRAMnap"

[Code]
procedure KillRAMnap();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM RAMnap.exe /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(300);
end;

procedure RemoveOldInstall();
var
  ResultCode: Integer;
begin
  { Migrasi dari install.ps1 lama: Scheduled Task 'RAMnap' + binary di folder data }
  Exec(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN RAMnap /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  DeleteFile(ExpandConstant('{localappdata}\RAMnap\RAMnap.exe'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  KillRAMnap();
  RemoveOldInstall();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    KillRAMnap();
end;
