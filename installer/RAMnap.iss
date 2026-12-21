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

[Code]
{ Penghentian graceful: minta instance berjalan keluar via sinyal bernama
  (RAMnap.exe --exit — jalur yang sama dengan menu tray "Keluar", termasuk
  membangunkan semua proses beku), lalu --wake-all dari disk sebagai jaring
  pengaman bila UI macet. SENGAJA tanpa taskkill /F: proses beku tidak boleh
  ditinggalkan menggantung. Catatan: binary versi lama (sebelum dukungan
  --exit/--wake-all) tidak merespons sinyal ini; saat upgrade dari versi lama
  setup akan menawarkan dialog file sedang dipakai bawaan Inno seperti biasa. }
procedure GracefulStopRAMnap();
var
  ResultCode: Integer;
  ExePath: String;
begin
  ExePath := ExpandConstant('{app}\{#MyAppExeName}');
  if FileExists(ExePath) then
  begin
    Exec(ExePath, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(3000);
    Exec(ExePath, '--wake-all', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(500);
  end;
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
  GracefulStopRAMnap();
  RemoveOldInstall();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    GracefulStopRAMnap();
end;
