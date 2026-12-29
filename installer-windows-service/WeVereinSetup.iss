; Inno-Setup-Skript fuer die Windows-Dienst-Variante von WeVerein.
; Die Datei wird von scripts/New-WindowsServiceSetup.ps1 mit den veroeffentlichten
; Programmdateien unter files\ kompiliert.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef BuildDir
  #define BuildDir "."
#endif

[Setup]
AppId={{B7E4B3F5-3C8A-4D2C-9F6E-2A1B7C9D4E8F}
AppName=WeVerein
AppVersion={#AppVersion}
AppVerName=WeVerein {#AppVersion}
AppPublisher=wetcon IT Solutions
DefaultDirName={autopf}\WeVerein
DefaultGroupName=WeVerein
DisableProgramGroupPage=yes
LicenseFile=LICENSE.txt
OutputBaseFilename=WeVerein-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UsePreviousAppDir=yes
DirExistsWarning=no
UninstallDisplayName=WeVerein
UninstallDisplayIcon={app}\WeVerein.Api.exe

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
german.NewerVersionInstalled=WeVerein %1 ist bereits installiert. Dieses Setup enthält die ältere Version %2. Verwenden Sie ein Setup für die installierte oder eine neuere Version.

[InstallDelete]
Type: filesandordirs; Name: "{app}\*"; Check: IsInstallMode

[Files]
Source: "{#BuildDir}\WeVerein.Service.ps1"; DestDir: "{app}\installer"; Flags: ignoreversion; Check: IsInstallMode
Source: "{#BuildDir}\WeVerein.Service.Helpers.ps1"; DestDir: "{app}\installer"; Flags: ignoreversion; Check: IsInstallMode
Source: "{#BuildDir}\LIESMICH.md"; DestDir: "{app}"; DestName: "LIESMICH.txt"; Flags: ignoreversion isreadme; Check: IsInstallMode
Source: "files\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsInstallMode
Source: "{#BuildDir}\WeVerein.Service.ps1"; Flags: dontcopy
Source: "{#BuildDir}\WeVerein.Service.Helpers.ps1"; Flags: dontcopy

[Code]
var
  ActionPage: TInputOptionWizardPage;
  DataPage: TInputQueryWizardPage;
  BackupOptionsPage: TInputOptionWizardPage;
  BackupPage: TInputQueryWizardPage;
  NetworkOptionsPage: TInputOptionWizardPage;
  NetworkPage: TInputQueryWizardPage;
  AdminPage: TInputQueryWizardPage;
  WebPushOptionsPage: TInputOptionWizardPage;
  WebPushPage: TInputQueryWizardPage;
  CertificatePage: TInputQueryWizardPage;
  ExistingInstall: Boolean;
  ExistingInstallDirectory: String;
  ExistingDataDirectory: String;
  ExistingBackupDirectory: String;
  ExistingDatabaseFileName: String;
  ExistingHttpsEnabled: String;
  ExistingHttpsPort: String;
  ActiveMode: Integer;
  HelperExtracted: Boolean;
  UpgradePrepared: Boolean;
  UpgradeCompleted: Boolean;

function IsInstallMode: Boolean;
begin
  Result := ActiveMode = 0;
end;

function IsCertificateMode: Boolean;
begin
  Result := ActiveMode = 1;
end;

procedure ExtractHelperFiles;
begin
  if HelperExtracted then Exit;
  ExtractTemporaryFile('WeVerein.Service.ps1');
  ExtractTemporaryFile('WeVerein.Service.Helpers.ps1');
  HelperExtracted := True;
end;

function JsonEscape(const Value: String): String;
var
  Index: Integer;
  Character: Char;
  ResultValue: String;
begin
  ResultValue := '';
  for Index := 1 to Length(Value) do
  begin
    Character := Value[Index];
    if Character = '\' then ResultValue := ResultValue + '\\'
    else if Character = '"' then ResultValue := ResultValue + '\"'
    else if Character = #13 then ResultValue := ResultValue + ' '
    else if Character = #10 then ResultValue := ResultValue + ' '
    else ResultValue := ResultValue + Character;
  end;
  Result := ResultValue;
end;

function JsonString(const Value: String): String;
begin
  Result := '"' + JsonEscape(Value) + '"';
end;

function JsonBool(Value: Boolean): String;
begin
  if Value then Result := 'true' else Result := 'false';
end;

function ReadRegistryString(const ValueName, DefaultValue: String): String;
var
  Value: String;
begin
  if RegQueryStringValue(HKLM64, 'Software\WeVerein\WindowsService', ValueName, Value) then
    Result := Value
  else
    Result := DefaultValue;
end;

// Meldet, wenn die registrierte Version neuer als die Version dieses Setups ist.
function GetDowngradeError: String;
var
  InstalledVersion: String;
  InstalledPackedVersion, SetupPackedVersion: Int64;
begin
  Result := '';
  InstalledVersion := ReadRegistryString('Version', '');
  if not StrToVersion(InstalledVersion, InstalledPackedVersion) then Exit;
  if not StrToVersion('{#AppVersion}', SetupPackedVersion) then Exit;
  if ComparePackedVersion(InstalledPackedVersion, SetupPackedVersion) > 0 then
    Result := FmtMessage(CustomMessage('NewerVersionInstalled'), [InstalledVersion, '{#AppVersion}']);
end;

// Bricht vor dem Öffnen des Assistenten ab, wenn das Setup zu alt ist.
function InitializeSetup: Boolean;
var
  ErrorText: String;
begin
  ErrorText := GetDowngradeError;
  Result := ErrorText = '';
  if not Result then
    SuppressibleMsgBox(ErrorText, mbError, MB_OK, IDOK);
end;

function CurrentInstallDirectory: String;
begin
  // {app} ist erst nach der Verzeichnisseite initialisiert; bei bestehender
  // Installation wird diese Seite uebersprungen. Deshalb den gespeicherten
  // Pfad verwenden und fuer Neuinstallationen den Wizardwert lesen.
  if ExistingInstall then Result := ExistingInstallDirectory
  else Result := WizardDirValue;
end;

function CurrentDataDirectory: String;
begin
  if ExistingInstall then Result := ExistingDataDirectory
  else Result := Trim(DataPage.Values[0]);
end;

function CurrentBackupDirectory: String;
begin
  if ExistingInstall then Result := ExistingBackupDirectory
  else Result := Trim(DataPage.Values[1]);
end;

function CurrentDatabaseFileName: String;
begin
  if ExistingInstall then Result := ExistingDatabaseFileName
  else Result := Trim(DataPage.Values[2]);
end;

function IsValidWebPushSubject(const Value: String): Boolean;
var
  Subject: String;
begin
  Subject := Trim(Value);
  Result := (Length(Subject) > 0) and (Length(Subject) <= 500) and
    (((CompareText(Copy(Subject, 1, 7), 'mailto:') = 0) and (Length(Subject) > 7)) or
     ((CompareText(Copy(Subject, 1, 8), 'https://') = 0) and (Length(Subject) > 8)));
end;

function IsValidDatabaseFileName(const Value: String): Boolean;
var
  Name: String;
  Index: Integer;
  Character: Char;
begin
  Result := False;
  Name := Trim(Value);
  if Length(Name) <= 3 then Exit;
  if CompareText(Copy(Name, Length(Name) - 2, 3), '.db') <> 0 then Exit;
  for Index := 1 to Length(Name) do
  begin
    Character := Name[Index];
    if (Ord(Character) < 32) or (Character = '\') or (Character = '/') or (Character = ':') or
       (Character = '*') or (Character = '?') or (Character = '"') or (Character = '<') or
       (Character = '>') or (Character = '|') then Exit;
  end;
  Result := True;
end;

function CurrentHttpPort: String;
begin
  Result := Trim(NetworkPage.Values[0]);
end;

function CurrentHttpsEnabled: Boolean;
begin
  if ExistingInstall then Result := CompareText(ExistingHttpsEnabled, 'true') = 0
  else Result := NetworkOptionsPage.Values[0];
end;

function CurrentHttpsPort: String;
begin
  if ExistingInstall then Result := ExistingHttpsPort
  else Result := Trim(NetworkPage.Values[1]);
end;

function CurrentCertificatePath: String;
begin
  if IsCertificateMode then Result := Trim(CertificatePage.Values[0])
  else Result := Trim(NetworkPage.Values[2]);
end;

function CurrentCertificatePassword: String;
begin
  if IsCertificateMode then Result := CertificatePage.Values[1]
  else Result := NetworkPage.Values[3];
end;

function CurrentWebPushGenerateKeyPair: Boolean;
begin
  if ExistingInstall or IsCertificateMode then Result := False
  else Result := WebPushOptionsPage.Values[0];
end;

function CurrentWebPushSubject: String;
begin
  if ExistingInstall or IsCertificateMode or (not WebPushOptionsPage.Values[0]) then Result := ''
  else Result := Trim(WebPushPage.Values[0]);
end;

function BuildParametersJson: String;
var
  BackupEnabled: Boolean;
  NotifyOnSuccess: Boolean;
begin
  if ExistingInstall then BackupEnabled := True
  else BackupEnabled := BackupOptionsPage.Values[0];
  if ExistingInstall then NotifyOnSuccess := False
  else NotifyOnSuccess := BackupOptionsPage.Values[1];
  Result := '{' + #13#10 +
    '  "Version": ' + JsonString('{#AppVersion}') + ',' + #13#10 +
    '  "InstallDirectory": ' + JsonString(CurrentInstallDirectory) + ',' + #13#10 +
    '  "DataDirectory": ' + JsonString(CurrentDataDirectory) + ',' + #13#10 +
    '  "BackupDirectory": ' + JsonString(CurrentBackupDirectory) + ',' + #13#10 +
    '  "DatabaseFileName": ' + JsonString(CurrentDatabaseFileName) + ',' + #13#10 +
    '  "HttpPort": ' + Trim(NetworkPage.Values[0]) + ',' + #13#10 +
    '  "HttpsEnabled": ' + JsonBool(CurrentHttpsEnabled) + ',' + #13#10 +
    '  "HttpsPort": ' + CurrentHttpsPort + ',' + #13#10 +
    '  "CertificatePath": ' + JsonString(CurrentCertificatePath) + ',' + #13#10 +
    '  "CertificatePassword": ' + JsonString(CurrentCertificatePassword) + ',' + #13#10 +
    '  "OrganizationName": ' + JsonString(Trim(AdminPage.Values[0])) + ',' + #13#10 +
    '  "AdministratorEmail": ' + JsonString(Trim(AdminPage.Values[1])) + ',' + #13#10 +
    '  "AdministratorPassword": ' + JsonString(AdminPage.Values[2]) + ',' + #13#10 +
    '  "WebPushGenerateKeyPair": ' + JsonBool(CurrentWebPushGenerateKeyPair) + ',' + #13#10 +
    '  "WebPushSubject": ' + JsonString(CurrentWebPushSubject) + ',' + #13#10 +
    '  "BackupEnabled": ' + JsonBool(BackupEnabled) + ',' + #13#10 +
    '  "BackupSchedule": ' + Trim(BackupPage.Values[0]) + ',' + #13#10 +
    '  "BackupRetentionPeriod": ' + Trim(BackupPage.Values[1]) + ',' + #13#10 +
    '  "BackupFreeSpaceWarningBytes": ' + Trim(BackupPage.Values[2]) + ',' + #13#10 +
    '  "BackupNotificationEmail": ' + JsonString(Trim(BackupPage.Values[3])) + ',' + #13#10 +
    '  "BackupNotifyOnSuccess": ' + JsonBool(NotifyOnSuccess) + ',' + #13#10 +
    '  "BackupWorkerIntervalSeconds": ' + Trim(BackupPage.Values[4]) + #13#10 +
    '}' + #13#10;
end;

function WriteParametersFile: String;
var
  FileName: String;
begin
  FileName := ExpandConstant('{tmp}\weverein-setup-params.json');
  DeleteFile(FileName);
  SaveStringToFile(FileName, BuildParametersJson, False);
  Result := FileName;
end;

function RunHelper(const ActionName, HelperPath, ParametersFile, ResultFile: String): Integer;
var
  Arguments: String;
  ResultCode: Integer;
begin
  Arguments := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + HelperPath +
    '" -Action ' + ActionName + ' -ParametersFile "' + ParametersFile +
    '" -ResultFile "' + ResultFile + '"';
  if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Arguments, '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    Result := -1;
    Exit;
  end;
  Result := ResultCode;
end;

function RunSetupHelper(const ActionName: String): Integer;
var
  ParametersFile, ResultFile: String;
begin
  ExtractHelperFiles;
  ParametersFile := WriteParametersFile;
  ResultFile := ExpandConstant('{tmp}\weverein-setup-result.txt');
  DeleteFile(ResultFile);
  Result := RunHelper(ActionName, ExpandConstant('{tmp}\WeVerein.Service.ps1'), ParametersFile, ResultFile);
  DeleteFile(ParametersFile);
end;

function ReadHelperErrorMessage: String;
var
  FileName: String;
  Text: AnsiString;
begin
  FileName := ExpandConstant('{tmp}\weverein-setup-result.txt');
  Text := '';
  if FileExists(FileName) then
  begin
    LoadStringFromFile(FileName, Text);
    DeleteFile(FileName);
  end;
  Result := Trim(Text);
end;

procedure InitializeWizard;
var
  DefaultDataDirectory: String;
begin
  ActiveMode := 0;
  HelperExtracted := False;
  UpgradePrepared := False;
  UpgradeCompleted := False;
  DefaultDataDirectory := ExpandConstant('{commonappdata}\WeVerein');
  ExistingInstall := RegQueryStringValue(HKLM64, 'Software\WeVerein\WindowsService', 'InstallDirectory', ExistingInstallDirectory);
  if ExistingInstall then
  begin
    ExistingDataDirectory := ReadRegistryString('DataDirectory', DefaultDataDirectory);
    ExistingBackupDirectory := ReadRegistryString('BackupDirectory', ExistingDataDirectory + '\backups');
    ExistingDatabaseFileName := ReadRegistryString('DatabaseFileName', 'weverein.db');
    ExistingHttpsEnabled := ReadRegistryString('HttpsEnabled', 'false');
    ExistingHttpsPort := ReadRegistryString('HttpsPort', '8443');
  end
  else
  begin
    ExistingDataDirectory := DefaultDataDirectory;
    ExistingBackupDirectory := DefaultDataDirectory + '\backups';
    ExistingDatabaseFileName := 'weverein.db';
    ExistingHttpsEnabled := 'false';
    ExistingHttpsPort := '8443';
  end;

  ActionPage := CreateInputOptionPage(wpWelcome,
    'Aktion auswaehlen', 'WeVerein ist bereits als Windows-Dienst installiert.',
    'Bitte waehlen Sie die gewuenschte Aktion.', True, False);
  ActionPage.Add('Installation aktualisieren (Upgrade)');
  ActionPage.Add('TLS-Zertifikat aendern');
  ActionPage.Add('Deinstallation starten (ueber Apps und Features)');
  ActionPage.Values[0] := True;

  DataPage := CreateInputQueryPage(wpSelectDir,
    'Daten und Sicherung', 'Speicherorte der Datenbank und Sicherungen',
    'Bitte waehlen Sie absolute Pfade ausserhalb des Programmordners und einen Dateinamen mit der Endung .db.');
  DataPage.Add('Datenordner', False);
  DataPage.Add('Sicherungsordner', False);
  DataPage.Add('Datenbankdatei', False);
  DataPage.Values[0] := ExistingDataDirectory;
  DataPage.Values[1] := ExistingBackupDirectory;
  DataPage.Values[2] := ExistingDatabaseFileName;

  BackupOptionsPage := CreateInputOptionPage(DataPage.ID,
    'Automatische Sicherung', 'Einstellungen der lokalen Datensicherung',
    'Bitte waehlen Sie die gewuenschten Optionen.', False, False);
  BackupOptionsPage.Add('Automatische Sicherung aktivieren');
  BackupOptionsPage.Add('Erfolgreiche Sicherungen ebenfalls per E-Mail melden');
  BackupOptionsPage.Values[0] := True;
  BackupOptionsPage.Values[1] := False;

  BackupPage := CreateInputQueryPage(BackupOptionsPage.ID,
    'Sicherungseinstellungen', 'Zyklus, Aufbewahrung und Benachrichtigung',
    'Die Werte werden in der Bereitstellungskonfiguration gespeichert.');
  BackupPage.Add('Sicherungszyklus in Minuten', False);
  BackupPage.Add('Aufbewahrungsfrist in Tagen', False);
  BackupPage.Add('Freiraumschwelle in Bytes', False);
  BackupPage.Add('Benachrichtigungsadresse fuer Sicherungen', False);
  BackupPage.Add('Prueftakt des Sicherungsdienstes in Sekunden', False);
  BackupPage.Values[0] := '1440';
  BackupPage.Values[1] := '30';
  BackupPage.Values[2] := '104857600';
  BackupPage.Values[3] := '';
  BackupPage.Values[4] := '60';

  NetworkOptionsPage := CreateInputOptionPage(BackupPage.ID,
    'Netzwerk', 'HTTPS und Erreichbarkeit',
    'WeVerein ist im lokalen Netz ueber HTTP erreichbar; Zugangsdaten werden dabei unverschluesselt uebertragen. Fuer verschluesselten Zugriff HTTPS mit Zertifikat aktivieren.', False, False);
  NetworkOptionsPage.Add('HTTPS aktivieren');
  NetworkOptionsPage.Values[0] := False;

  NetworkPage := CreateInputQueryPage(NetworkOptionsPage.ID,
    'Netzwerk und Zertifikat', 'Ports und TLS-Zertifikat',
    'HTTP bindet im LAN; bei aktivem HTTPS leitet HTTP auf HTTPS um.');
  NetworkPage.Add('HTTP-Port', False);
  NetworkPage.Add('HTTPS-Port', False);
  NetworkPage.Add('Pfad zur PFX-Zertifikatsdatei', False);
  NetworkPage.Add('Zertifikatskennwort', True);
  NetworkPage.Values[0] := '8080';
  NetworkPage.Values[1] := ExistingHttpsPort;
  NetworkPage.Values[2] := '';
  NetworkPage.Values[3] := '';

  AdminPage := CreateInputQueryPage(NetworkPage.ID,
    'Erst-Einrichtung', 'Verein und Administratorkonto',
    'Diese Angaben gelten fuer eine leere Datenbank und werden nicht in Dateien gespeichert.');
  AdminPage.Add('Vereinsname', False);
  AdminPage.Add('Administrator-E-Mail', False);
  AdminPage.Add('Administratorkennwort', True);
  AdminPage.Add('Kennwort wiederholen', True);
  AdminPage.Values[0] := '';
  AdminPage.Values[1] := '';
  AdminPage.Values[2] := '';
  AdminPage.Values[3] := '';

  WebPushOptionsPage := CreateInputOptionPage(AdminPage.ID,
    'Web Push', 'VAPID-Schluesselpaar erzeugen',
    'Web Push kann direkt bei der Einrichtung mit einem neuen VAPID-Schluesselpaar konfiguriert werden. Die Schluessel werden verschluesselt in der Datenbank gespeichert.', False, False);
  WebPushOptionsPage.Add('VAPID-Schluesselpaar fuer Web Push erzeugen und hinterlegen');
  WebPushOptionsPage.Values[0] := True;

  WebPushPage := CreateInputQueryPage(WebPushOptionsPage.ID,
    'Web Push', 'Kontaktadresse',
    'Bitte eine absolute https:- oder mailto:-Adresse mit hoechstens 500 Zeichen angeben.');
  WebPushPage.Add('Kontaktadresse fuer Web Push', False);
  WebPushPage.Values[0] := '';

  CertificatePage := CreateInputQueryPage(WebPushPage.ID,
    'TLS-Zertifikat aendern', 'Neues Zertifikat auswaehlen',
    'Das Zertifikat wird in den Windows-Zertifikatsspeicher importiert und der Dienst neu gestartet.');
  CertificatePage.Add('Pfad zur PFX-Zertifikatsdatei', False);
  CertificatePage.Add('Zertifikatskennwort', True);
  CertificatePage.Values[0] := '';
  CertificatePage.Values[1] := '';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = ActionPage.ID then
  begin
    if not ExistingInstall then Result := True;
  end
  else if PageID = wpLicense then
  begin
    if ExistingInstall then Result := True;
  end
  else if PageID = wpSelectDir then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = DataPage.ID then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = BackupOptionsPage.ID then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = BackupPage.ID then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = NetworkOptionsPage.ID then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = NetworkPage.ID then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = AdminPage.ID then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if (PageID = WebPushOptionsPage.ID) or (PageID = WebPushPage.ID) then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end
  else if PageID = CertificatePage.ID then
  begin
    if not IsCertificateMode then Result := True;
  end
  else if (PageID = wpSelectComponents) or (PageID = wpSelectProgramGroup) or (PageID = wpSelectTasks) then
  begin
    if ExistingInstall or IsCertificateMode then Result := True;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  HttpPort, HttpsPort: Integer;
  HelperResult: Integer;
  ErrorText, InstallDirectory: String;
begin
  Result := True;
  if CurPageID = ActionPage.ID then
  begin
    if ActionPage.Values[2] then
    begin
      InstallDirectory := CurrentInstallDirectory;
      if FileExists(InstallDirectory + '\unins000.exe') then
      begin
        Exec(InstallDirectory + '\unins000.exe', '', '', SW_SHOWNORMAL, ewWaitUntilTerminated, HelperResult);
        MsgBox('Die Deinstallation wurde ueber den Windows-Uninstaller ausgefuehrt. Datenordner und Sicherungen bleiben erhalten.', mbInformation, MB_OK);
      end
      else
      begin
        MsgBox('Die Deinstallation erfolgt ueber Windows-Einstellungen > Apps > Apps und Features.', mbInformation, MB_OK);
      end;
      Result := False;
      Exit;
    end;
    if ActionPage.Values[1] then ActiveMode := 1 else ActiveMode := 0;
  end
  else if CurPageID = DataPage.ID then
  begin
    if not IsValidDatabaseFileName(DataPage.Values[2]) then
    begin
      MsgBox('Bitte einen Dateinamen mit der Endung .db ohne Pfadangabe eingeben.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end
  else if CurPageID = NetworkPage.ID then
  begin
    HttpPort := StrToIntDef(Trim(NetworkPage.Values[0]), 0);
    if (HttpPort < 1) or (HttpPort > 65535) then
    begin
      MsgBox('Der HTTP-Port muss zwischen 1 und 65535 liegen.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if NetworkOptionsPage.Values[0] then
    begin
      HttpsPort := StrToIntDef(Trim(NetworkPage.Values[1]), 0);
      if (HttpsPort < 1) or (HttpsPort > 65535) then
      begin
        MsgBox('Der HTTPS-Port muss zwischen 1 und 65535 liegen.', mbError, MB_OK);
        Result := False;
        Exit;
      end;
      if HttpsPort = HttpPort then
      begin
        MsgBox('HTTP-Port und HTTPS-Port muessen verschieden sein.', mbError, MB_OK);
        Result := False;
        Exit;
      end;
      if not FileExists(Trim(NetworkPage.Values[2])) then
      begin
        MsgBox('Die PFX-Zertifikatsdatei wurde nicht gefunden.', mbError, MB_OK);
        Result := False;
        Exit;
      end;
      if Length(NetworkPage.Values[3]) = 0 then
      begin
        MsgBox('Das Zertifikatskennwort darf nicht leer sein.', mbError, MB_OK);
        Result := False;
        Exit;
      end;
    end;
  end
  else if CurPageID = AdminPage.ID then
  begin
    if Trim(AdminPage.Values[0]) = '' then
    begin
      MsgBox('Der Vereinsname darf nicht leer sein.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if Pos('@', AdminPage.Values[1]) < 2 then
    begin
      MsgBox('Bitte eine gueltige Administrator-E-Mail-Adresse eingeben.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if AdminPage.Values[2] <> AdminPage.Values[3] then
    begin
      MsgBox('Die Kennwoerter stimmen nicht ueberein.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if Length(AdminPage.Values[2]) = 0 then
    begin
      MsgBox('Das Administratorkennwort darf nicht leer sein.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if (not ExistingInstall) and (not IsCertificateMode) and (Trim(WebPushPage.Values[0]) = '') then
      WebPushPage.Values[0] := 'mailto:' + Trim(AdminPage.Values[1]);
  end
  else if CurPageID = WebPushPage.ID then
  begin
    if WebPushOptionsPage.Values[0] and (not IsValidWebPushSubject(WebPushPage.Values[0])) then
    begin
      MsgBox('Bitte eine gueltige Kontaktadresse mit mailto: oder https: und hoechstens 500 Zeichen eingeben.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end
  else if CurPageID = CertificatePage.ID then
  begin
    if not FileExists(Trim(CertificatePage.Values[0])) then
    begin
      MsgBox('Die PFX-Zertifikatsdatei wurde nicht gefunden.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if Length(CertificatePage.Values[1]) = 0 then
    begin
      MsgBox('Das Zertifikatskennwort darf nicht leer sein.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end
  else if CurPageID = wpReady then
  begin
    if (not ExistingInstall) and (not IsCertificateMode) then
    begin
      HelperResult := RunSetupHelper('Validate');
      if HelperResult <> 0 then
      begin
        ErrorText := ReadHelperErrorMessage;
        if ErrorText = '' then ErrorText := 'Bitte die eingegebenen Werte pruefen.';
        MsgBox('Die Installationsparameter sind ungueltig: ' + ErrorText, mbError, MB_OK);
        Result := False;
        Exit;
      end;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  HelperResult: Integer;
begin
  NeedsRestart := False;
  Result := GetDowngradeError;
  if Result <> '' then Exit;
  if ExistingInstall and IsInstallMode then
  begin
    HelperResult := RunSetupHelper('PrepareUpgrade');
    if HelperResult <> 0 then
    begin
      Result := 'Die Vorbereitung der Aktualisierung ist fehlgeschlagen.';
      if ReadHelperErrorMessage <> '' then
        Result := Result + ' ' + ReadHelperErrorMessage;
      Exit;
    end;
    UpgradePrepared := True;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  HelperResult: Integer;
  ErrorText: String;
begin
  if CurStep = ssPostInstall then
  begin
    if IsCertificateMode then
    begin
      HelperResult := RunSetupHelper('ChangeCertificate');
      if HelperResult <> 0 then
      begin
        ErrorText := ReadHelperErrorMessage;
        if ErrorText = '' then ErrorText := 'Bitte das Protokoll pruefen.';
        RaiseException('Der Zertifikatswechsel ist fehlgeschlagen: ' + ErrorText);
      end;
    end
    else if ExistingInstall then
    begin
      HelperResult := RunSetupHelper('CompleteUpgrade');
      if HelperResult <> 0 then
      begin
        ErrorText := ReadHelperErrorMessage;
        if ErrorText = '' then ErrorText := 'Die vorherige Version wurde wiederhergestellt.';
        RaiseException('Die Aktualisierung ist fehlgeschlagen: ' + ErrorText);
      end;
      UpgradeCompleted := True;
    end
    else
    begin
      HelperResult := RunSetupHelper('Install');
      if HelperResult <> 0 then
      begin
        ErrorText := ReadHelperErrorMessage;
        if ErrorText = '' then ErrorText := 'Bitte das Protokoll pruefen.';
        RaiseException('Die Installation ist fehlgeschlagen: ' + ErrorText);
      end;
    end;
  end;
end;

procedure DeinitializeSetup;
begin
  if UpgradePrepared and (not UpgradeCompleted) then
  begin
    RunSetupHelper('RollbackUpgrade');
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and (not ExistingInstall) and IsInstallMode and WebPushOptionsPage.Values[0] then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 +
      'Web Push wurde mit einem erzeugten VAPID-Schluesselpaar eingerichtet.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ParametersFile, ResultFile, HelperPath, Arguments: String;
  ResultCode: Integer;
  Json: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    ParametersFile := ExpandConstant('{tmp}\weverein-uninstall-params.json');
    ResultFile := ExpandConstant('{tmp}\weverein-uninstall-result.txt');
    HelperPath := ExpandConstant('{app}\installer\WeVerein.Service.ps1');
    if not FileExists(HelperPath) then
    begin
      // Der Helfer fehlt, etwa nach einem frueheren fehlgeschlagenen Deinstallationslauf.
      // Den Dienst trotzdem direkt ueber den Dienstcontroller entfernen.
      Exec(ExpandConstant('{sys}\sc.exe'), 'stop WeVerein', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Exec(ExpandConstant('{sys}\sc.exe'), 'delete WeVerein', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Exit;
    end;
    Json := '{' + #13#10 +
      '  "InstallDirectory": ' + JsonString(ExpandConstant('{app}')) + ',' + #13#10 +
      '  "DataDirectory": ' + JsonString(ReadRegistryString('DataDirectory', '')) + ',' + #13#10 +
      '  "BackupDirectory": ' + JsonString(ReadRegistryString('BackupDirectory', '')) + #13#10 +
      '}' + #13#10;
    DeleteFile(ParametersFile);
    SaveStringToFile(ParametersFile, Json, False);
    DeleteFile(ResultFile);
    Arguments := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + HelperPath +
      '" -Action Uninstall -ParametersFile "' + ParametersFile + '" -ResultFile "' + ResultFile + '"';
    if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Arguments, '',
      SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      RaiseException('Der Deinstallationshelfer konnte nicht gestartet werden.');
    DeleteFile(ParametersFile);
    if ResultCode <> 0 then
    begin
      RaiseException('Die Deinstallation konnte den Dienst nicht vollstaendig entfernen.');
    end;
  end;
end;
