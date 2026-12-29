; Facturation & Caisse - one installer, three modes (blueprint 3B): Combined, Server only, Client only.
; Build:  installer\build.ps1 (it builds the program first and passes the server address)
; The installer NEVER deletes shop data on uninstall. Data lives in C:\ProgramData\Facturation.
; Folder rights are described in src/Facturation.Platform/README.md ("who may write where").

#define AppName "Facturation & Caisse"
; The version comes from the built program (Directory.Build.props), so the two can never differ.
#define AppVersion GetStringFileInfo("..\src\Facturation.Service\bin\Release\net48\win-x64\Facturation.Service.exe", "ProductVersion")
#ifndef ServerAddress
  #define ServerAddress ""
#endif
; "-testeurs" for a build that needs no activation, otherwise empty.
#ifndef Suffix
  #define Suffix ""
#endif
#define DataDir "{commonappdata}\Facturation"

[Setup]
AppId={{D6AC0A65-906B-40B4-8DAE-76C16CD71767}
AppName={#AppName}
AppVersion={#AppVersion}
DefaultDirName={autopf}\Facturation
OutputDir=..\dist
OutputBaseFilename=FacturationSetup-{#AppVersion}{#Suffix}
VersionInfoVersion={#AppVersion}
; PrepareToInstall stops the service and the program itself.
CloseApplications=no
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
UninstallDisplayName={#AppName}

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Types]
Name: "combined"; Description: "Combiné : ce PC est le poste principal et aussi une caisse"
Name: "server";   Description: "Serveur seulement : ce PC garde la base de données"
Name: "client";   Description: "Caisse seulement : ce PC se connecte au poste principal"
Name: "custom";   Description: "Personnalisé"; Flags: iscustom

[Components]
Name: "server"; Description: "Service Facturation (base de données)"; Types: combined server
Name: "app";    Description: "Application Facturation (écrans)";      Types: combined client

[Files]
Source: "..\src\Facturation.Service\bin\Release\net48\win-x64\*"; DestDir: "{app}\service"; Components: server; Flags: recursesubdirs ignoreversion
Source: "..\src\Facturation.App\bin\Release\net48\*";             DestDir: "{app}\app";     Components: app;    Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\app\Facturation.App.exe"; Components: app
Name: "{autodesktop}\{#AppName}";  Filename: "{app}\app\Facturation.App.exe"; Components: app

[Dirs]
; Users may only READ the root. They may WRITE only where the App must write: logs, the error queue and unfinished baskets.
Name: "{#DataDir}";              Permissions: users-readexec
Name: "{#DataDir}\logs";         Permissions: users-modify
Name: "{#DataDir}\error-queue";  Permissions: users-modify
Name: "{#DataDir}\baskets";      Permissions: users-modify; Components: app
Name: "{#DataDir}\backups";          Permissions: users-readexec; Components: server
Name: "{#DataDir}\backups-incoming"; Permissions: users-modify;   Components: server
; The database folder is created only on the server and locked down below (SYSTEM and Administrators only).
Name: "{#DataDir}\data";         Components: server

[Run]
; Windows lets every user add files to a new folder of ProgramData. Remove that inherited right first; the rights given above stay.
Filename: "{sys}\icacls.exe"; Parameters: """{#DataDir}"" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX"; Flags: runhidden; StatusMsg: "Protection des données..."
; Lock the database folder: remove inherited rights, then grant SYSTEM (S-1-5-18) and Administrators (S-1-5-32-544) only.
Filename: "{sys}\icacls.exe"; Parameters: """{#DataDir}\data"" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F"; Flags: runhidden; Components: server; StatusMsg: "Protection de la base de données..."
; Register and start the service (automatic start). On upgrade "create" reports the service exists; that is fine.
Filename: "{sys}\sc.exe"; Parameters: "create FacturationService binPath= ""\""{app}\service\Facturation.Service.exe\"""" start= auto DisplayName= ""{#AppName}"""; Flags: runhidden; Components: server
; The quotation marks around the path were missing up to 0.1.3, so an upgrade corrects them.
Filename: "{sys}\sc.exe"; Parameters: "config FacturationService binPath= ""\""{app}\service\Facturation.Service.exe\"""""; Flags: runhidden; Components: server
Filename: "{sys}\sc.exe"; Parameters: "description FacturationService ""Base de données et synchronisation de Facturation & Caisse"""; Flags: runhidden; Components: server
Filename: "{sys}\sc.exe"; Parameters: "start FacturationService"; Flags: runhidden; Components: server

; Lets a phone send photos of returned goods to the app (same rule name as PhoneFirewall.cs). Removed first, so an upgrade keeps one.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Facturation - photos par telephone"""; Flags: runhidden; Components: app
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""Facturation - photos par telephone"" dir=in action=allow protocol=TCP program=""{app}\app\Facturation.App.exe"" remoteip=localsubnet profile=any"; Flags: runhidden; Components: app

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Facturation - photos par telephone"""; Flags: runhidden; RunOnceId: "ClosePhoneRule"
Filename: "{sys}\sc.exe"; Parameters: "stop FacturationService";   Flags: runhidden; RunOnceId: "StopService"
Filename: "{sys}\sc.exe"; Parameters: "delete FacturationService"; Flags: runhidden; RunOnceId: "DeleteService"

[Code]
var
  CloudPage: TInputQueryWizardPage;

// .NET Framework 4.8 is built into Windows 10 (1903+) and Windows 11. Release 528040 = 4.8.
function IsDotNet48Installed: Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
            and (Release >= 528040);
end;

function InitializeSetup: Boolean;
begin
  Result := IsDotNet48Installed;
  if not Result then
    MsgBox('Facturation & Caisse nécessite .NET Framework 4.8. Installez les mises à jour de Windows puis relancez l''installation.', mbError, MB_OK);
end;

// Runs a Windows command without a window and waits for it. A refusal is not an error here: on a first installation there is no service to stop.
procedure RunQuietly(const Name, Parameters: String);
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\') + Name, Parameters, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

// Their files cannot be replaced while they run. "net stop" waits until the service has really ended.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  RunQuietly('net.exe', 'stop FacturationService');
  RunQuietly('taskkill.exe', '/F /IM Facturation.App.exe');
  Result := '';
end;

// Whatever happened, also after an installation that was broken off, the shop must have its service again.
procedure DeinitializeSetup;
begin
  RunQuietly('sc.exe', 'start FacturationService');
end;

procedure InitializeWizard;
begin
  CloudPage := CreateInputQueryPage(wpSelectComponents, 'Serveur cloud',
    'Adresse du serveur cloud',
    'Ce serveur active le programme et reçoit les rapports d''erreurs et les sauvegardes. Si vous ne connaissez pas l''adresse, laissez vide : elle sera demandée avec la clé d''activation.');
  CloudPage.Add('Adresse (doit commencer par https://) :', False);
  CloudPage.Values[0] := '{#ServerAddress}';
end;

// Testers have no server to name.
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := ('{#Suffix}' <> '') and (PageID = CloudPage.ID);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Url: String;
begin
  Result := True;
  if CurPageID = CloudPage.ID then
  begin
    Url := Trim(CloudPage.Values[0]);
    // Reports contain customer values, so only encrypted connections are accepted. Quotes and backslashes would break the settings file.
    if (Url <> '') and ((Pos('https://', Lowercase(Url)) <> 1) or (Pos('"', Url) > 0) or (Pos('\', Url) > 0)) then
    begin
      MsgBox('L''adresse doit commencer par https:// et ne pas contenir de guillemets ni de barres obliques inverses.', mbError, MB_OK);
      Result := False;
    end;
  end;
end;

// A real GUID from Windows (Inno Setup has no GUID function, and its Random is not seeded per run).
type
  TGuidParts = record
    A, B, C, D: Cardinal;
  end;

function CoCreateGuid(var Guid: TGuidParts): Integer;
  external 'CoCreateGuid@ole32.dll stdcall';

function NewInstallationId: String;
var
  Guid: TGuidParts;
begin
  if CoCreateGuid(Guid) <> 0 then
    RaiseException('Impossible de créer l''identité de cette installation.');
  Result := 'inst-' + Format('%.8x%.8x%.8x%.8x', [Guid.A, Guid.B, Guid.C, Guid.D]);
end;

// The installer writes these two files so cashiers (who may only READ this folder) never need to create them.
// Existing files are kept, so upgrading never changes the installation identity or the cloud address.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Dir: String;
begin
  if CurStep = ssPostInstall then
  begin
    Dir := ExpandConstant('{#DataDir}');
    if not FileExists(Dir + '\installation.id') then
      SaveStringToFile(Dir + '\installation.id', NewInstallationId, False);
    if not FileExists(Dir + '\settings.json') then
      SaveStringToFile(Dir + '\settings.json',
        '{"cloud_base_url":"' + Trim(CloudPage.Values[0]) + '","shop_name":""}', False);
  end;
end;
