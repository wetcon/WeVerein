# Prueft die reinen Hilfsfunktionen des Windows-Dienst-Setups ohne administrative Aenderungen.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
. (Join-Path $root 'installer-windows-service/WeVerein.Service.Helpers.ps1')

# Bricht den Test ab, wenn die Bedingung nicht erfuellt ist.
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "Pruefung fehlgeschlagen: $Message" }
    Write-Host "OK: $Message"
}

# Erstellt gueltige Testparameter fuer die Installationspruefung.
function New-TestParameters([string]$RootDirectory) {
    return [pscustomobject]@{
        Version = '1.1.27'
        InstallDirectory = (Join-Path $RootDirectory 'Program Files/WeVerein')
        DataDirectory = (Join-Path $RootDirectory 'WeVerein-Daten')
        BackupDirectory = (Join-Path $RootDirectory 'WeVerein-Daten/backups')
        HttpPort = 18080
        HttpsEnabled = $false
        HttpsPort = 18443
        CertificatePath = ''
        CertificatePassword = ''
        OrganizationName = 'Testverein'
        AdministratorEmail = 'admin@example.org'
        AdministratorPassword = 'Test-Passwort-2026!'
        WebPushGenerateKeyPair = $true
        WebPushSubject = 'mailto:admin@example.org'
        BackupEnabled = $true
        BackupSchedule = 1440
        BackupRetentionPeriod = 30
        BackupFreeSpaceWarningBytes = 104857600
        BackupNotificationEmail = 'betrieb@example.org'
        BackupNotifyOnSuccess = $false
        BackupWorkerIntervalSeconds = 60
    }
}

# Prueft die Erzeugung und das Speichern der Bereitstellungskonfiguration ohne BOM.
function Test-DeploymentConfiguration([string]$RootDirectory) {
    $parameters = New-TestParameters $RootDirectory
    $values = Assert-InstallParameters $parameters -SkipPortCheck $true
    $values.BackupEnabled = $true
    $values.BackupNotifyOnSuccess = $false
    $values.Version = '1.1.27'
    $configuration = New-DeploymentConfiguration $values 'AABBCCDD'
    Assert-True ($configuration.ConnectionStrings.Database.StartsWith('Data Source=')) 'Datenbankpfad wird gesetzt'
    Assert-True ($configuration.Kestrel.Endpoints.Http.Url -eq 'http://0.0.0.0:18080') 'HTTP-Endpunkt bindet an alle Netzwerkschnittstellen'
    Assert-True ($null -eq $configuration.Kestrel.Endpoints.Https) 'Ohne HTTPS kein HTTPS-Endpunkt'
    Assert-True ($configuration.Deployment.RedirectHttpToHttps -eq $false) 'Ohne HTTPS keine Weiterleitung'
    Assert-True ($configuration.Deployment.DataProtectionKeysPath -eq (Join-Path $RootDirectory 'WeVerein-Daten/keys')) 'Schluesselpfad liegt im Datenordner'
    Assert-True ($configuration.Backup.TargetPath -eq $parameters.BackupDirectory) 'Sicherungsordner wird gesetzt'
    $configDirectory = Join-Path $RootDirectory 'config'
    New-Item -ItemType Directory -Force -Path $configDirectory | Out-Null
    $configPath = Join-Path $configDirectory 'weverein.json'
    Write-JsonFile $configPath $configuration
    $bytes = [System.IO.File]::ReadAllBytes($configPath)
    Assert-True (-not ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)) 'Konfiguration ist UTF-8 ohne BOM'
}

# Prueft Zertifikatswechsel und die Erhaltung unbekannter Konfigurationsabschnitte.
function Test-CertificateUpdate([string]$RootDirectory) {
    $parameters = New-TestParameters $RootDirectory
    $values = Assert-InstallParameters $parameters -SkipPortCheck $true
    $values.BackupEnabled = $true
    $values.BackupNotifyOnSuccess = $false
    $values.Version = '1.1.27'
    $configuration = New-DeploymentConfiguration $values 'AABBCCDD'
    $configuration.Kestrel.Endpoints.Https = [ordered]@{ Url = 'https://0.0.0.0:18443' }
    $configuration.Deployment.RedirectHttpToHttps = $true
    $configuration.Deployment.TlsCertificate = [ordered]@{ Store = 'My'; Location = 'LocalMachine'; Thumbprint = 'AABBCCDD' }
    $configDirectory = Join-Path $RootDirectory 'config-zertifikat'
    New-Item -ItemType Directory -Force -Path $configDirectory | Out-Null
    $configPath = Join-Path $configDirectory 'weverein.json'
    Write-JsonFile $configPath $configuration
    $json = Read-JsonFile $configPath
    Set-JsonProperty $json @('Custom', 'Abschnitt') 'bleibt'
    Write-JsonFile $configPath $json
    Update-DeploymentCertificate $configPath '11223344' 18443
    $updated = Read-JsonFile $configPath
    Assert-True ($updated.Deployment.TlsCertificate.Thumbprint -eq '11223344') 'Fingerabdruck wird aktualisiert'
    Assert-True ($updated.Custom.Abschnitt -eq 'bleibt') 'Unbekannte Abschnitte bleiben erhalten'
    Assert-True ($updated.Kestrel.Endpoints.Http.Url -eq 'http://0.0.0.0:18080') 'HTTP-Endpunkt bleibt im LAN erhalten'
    Assert-True ($updated.Kestrel.Endpoints.Https.Url -eq 'https://0.0.0.0:18443') 'HTTPS-Endpunkt wird gesetzt'
    $baseUrl = Get-LocalBaseUrlFromConfiguration $configPath
    Assert-True ($baseUrl -eq 'https://127.0.0.1:18443') 'Lokale Basisadresse verwendet HTTPS'
}

# Prueft die Firewallregeln fuer HTTP und optional HTTPS.
function Test-FirewallRuleDefinitions([string]$RootDirectory) {
    $executable = Get-ExecutablePath (Join-Path $RootDirectory 'Program Files/WeVerein')
    $httpOnly = @(Get-FirewallRuleDefinitions $executable 18080 0)
    Assert-True ($httpOnly.Count -eq 1) 'Ohne HTTPS wird eine Firewallregel angelegt'
    Assert-True ($httpOnly[0].Name -eq 'WeVerein-HTTP') 'HTTP-Firewallregel hat den vorgesehenen Namen'
    Assert-True ($httpOnly[0].DisplayName -eq 'WeVerein HTTP (TCP 18080)') 'HTTP-Firewallregel traegt den Port in der Anzeige'
    Assert-True ($httpOnly[0].Port -eq 18080) 'HTTP-Firewallregel verwendet den HTTP-Port'

    $withHttps = @(Get-FirewallRuleDefinitions $executable 18080 18443)
    Assert-True ($withHttps.Count -eq 2) 'Mit HTTPS werden Firewallregeln fuer HTTP und HTTPS angelegt'
    Assert-True (@($withHttps | Where-Object { $_.Name -eq 'WeVerein-HTTP' -and $_.Port -eq 18080 }).Count -eq 1) 'HTTP-Firewallregel bleibt bei aktivem HTTPS erhalten'
    Assert-True (@($withHttps | Where-Object { $_.Name -eq 'WeVerein-HTTPS' -and $_.Port -eq 18443 }).Count -eq 1) 'HTTPS-Firewallregel verwendet den HTTPS-Port'
}

# Prueft die gequotete Kommandozeile fuer Pfade mit Leerzeichen.
function Test-ServiceBinaryPath([string]$RootDirectory) {
    $installDirectory = Join-Path $RootDirectory 'Program Files/WeVerein'
    $configPath = Join-Path $RootDirectory 'Daten/config/weverein.json'
    $expected = '"' + (Get-ExecutablePath $installDirectory) + '" --Deployment:ConfigFile "' + $configPath + '"'
    Assert-True ((Get-ServiceBinaryPath $installDirectory $configPath) -eq $expected) 'Dienstpfade mit Leerzeichen werden quotiert'
}

# Prueft den Datenbankdateinamen, seine Verwendung in der Konfiguration und die Ablehnung ungueltiger Namen.
function Test-DatabaseFileName([string]$RootDirectory) {
    $parameters = New-TestParameters $RootDirectory
    $parameters | Add-Member -NotePropertyName DatabaseFileName -NotePropertyValue 'verein-2026.db' -Force
    $values = Assert-InstallParameters $parameters -SkipPortCheck $true
    Assert-True ($values.DatabaseFileName -eq 'verein-2026.db') 'Benutzerdefinierter Datenbankdateiname wird uebernommen'
    $configuration = New-DeploymentConfiguration $values
    $expectedPath = Join-Path $RootDirectory 'WeVerein-Daten\data\verein-2026.db'
    Assert-True ($configuration.ConnectionStrings.Database -like "*$expectedPath*") 'Konfiguration verwendet den benutzerdefinierten Datenbankpfad'

    $sourceDirectory = Join-Path $RootDirectory 'db-custom-source'
    $destinationDirectory = Join-Path $RootDirectory 'db-custom-backup'
    New-Item -ItemType Directory -Force -Path $sourceDirectory, $destinationDirectory | Out-Null
    foreach ($suffix in @('', '-wal', '-shm')) {
        [System.IO.File]::WriteAllText((Join-Path $sourceDirectory ('verein-2026.db' + $suffix)), 'inhalt' + $suffix)
    }
    Copy-DatabaseFiles $sourceDirectory $destinationDirectory 'verein-2026.db'
    foreach ($suffix in @('', '-wal', '-shm')) {
        Assert-True (Test-Path -LiteralPath (Join-Path $destinationDirectory ('verein-2026.db' + $suffix))) "Benutzerdefinierte Datenbankdatei mit Endung '$suffix' wird kopiert"
    }

    $defaults = Assert-InstallParameters (New-TestParameters $RootDirectory) -SkipPortCheck $true
    Assert-True ($defaults.DatabaseFileName -eq 'weverein.db') 'Ohne Angabe gilt der Standard-Datenbankdateiname'

    foreach ($invalidName in @('', 'verein.sqlite', 'pfad/verein.db', 'pfad\verein.db', 'verein?.db')) {
        # Leere Angabe faellt auf den Standard zurueck; ungueltige Namen werden abgelehnt.
        $invalid = New-TestParameters $RootDirectory
        $invalid | Add-Member -NotePropertyName DatabaseFileName -NotePropertyValue $invalidName -Force
        if ($invalidName -eq '') {
            Assert-True ((Assert-InstallParameters $invalid -SkipPortCheck $true).DatabaseFileName -eq 'weverein.db') 'Leerer Datenbankdateiname faellt auf den Standard zurueck'
            continue
        }
        $failed = $false
        try { Assert-InstallParameters $invalid -SkipPortCheck $true | Out-Null } catch { $failed = $true }
        Assert-True $failed "Ungueltiger Datenbankdateiname '$invalidName' wird abgelehnt"
    }
}

# Prueft Kennwortrichtlinie und Parameterabweisungen des Setups.
function Test-InstallationParameters([string]$RootDirectory) {
    Assert-True (Test-PasswordPolicy 'Test-Passwort-2026!') 'Gueltiges Kennwort wird akzeptiert'
    Assert-True (-not (Test-PasswordPolicy 'kurz')) 'Zu kurzes Kennwort wird abgelehnt'
    Assert-True (-not (Test-PasswordPolicy 'nurkleinbuchstaben1!')) 'Kennwort ohne Grossbuchstaben wird abgelehnt'

    $invalid = New-TestParameters $RootDirectory
    $invalid.DataDirectory = Join-Path $invalid.InstallDirectory 'Daten'
    $failed = $false
    try { Assert-InstallParameters $invalid -SkipPortCheck $true } catch { $failed = $true }
    Assert-True $failed 'Datenordner im Installationsordner wird abgelehnt'

    $invalid = New-TestParameters $RootDirectory
    $invalid.HttpPort = 18443
    $invalid.HttpsEnabled = $true
    $invalid.CertificatePath = (Join-Path $RootDirectory 'cert.pfx')
    $invalid.CertificatePassword = 'geheim'
    $failed = $false
    try { Assert-InstallParameters $invalid -SkipPortCheck $true } catch { $failed = $true }
    Assert-True $failed 'Gleiche Ports werden abgelehnt'

    $invalid = New-TestParameters $RootDirectory
    $invalid.AdministratorPassword = 'zu-schwach'
    $failed = $false
    try { Assert-InstallParameters $invalid -SkipPortCheck $true } catch { $failed = $true }
    Assert-True $failed 'Schwaches Administratorkennwort wird abgelehnt'
}

# Prueft die VAPID-Kontaktadresse und die Bootstrap-Umgebung fuer Web Push.
function Test-WebPushParameters([string]$RootDirectory) {
    Assert-True (Test-WebPushSubject 'mailto:admin@example.org') 'mailto:-Kontaktadresse wird akzeptiert'
    Assert-True (Test-WebPushSubject 'https://verein.example/kontakt') 'https:-Kontaktadresse wird akzeptiert'
    Assert-True (-not (Test-WebPushSubject 'keine-adresse')) 'Unbekanntes Schema wird abgelehnt'
    Assert-True (-not (Test-WebPushSubject ('mailto:' + ('a' * 501)))) 'Zu lange Kontaktadresse wird abgelehnt'

    $parameters = New-TestParameters $RootDirectory
    $values = Assert-InstallParameters $parameters -SkipPortCheck $true
    Assert-True ($values.WebPushGenerateKeyPair -and $values.WebPushSubject -eq 'mailto:admin@example.org') 'VAPID-Option wird in die Installationswerte uebernommen'
    $environment = @(Get-WeVereinBootstrapEnvironment $values)
    Assert-True ($environment -contains 'Bootstrap__WebPushGenerateKeyPair=true') 'Bootstrap aktiviert die VAPID-Erzeugung'
    Assert-True ($environment -contains 'Bootstrap__WebPushSubject=mailto:admin@example.org') 'Bootstrap uebergibt die Kontaktadresse'

    $disabled = New-TestParameters $RootDirectory
    $disabled.WebPushGenerateKeyPair = $false
    $disabled.WebPushSubject = ''
    $disabledValues = Assert-InstallParameters $disabled -SkipPortCheck $true
    $disabledEnvironment = @(Get-WeVereinBootstrapEnvironment $disabledValues)
    Assert-True (-not ($disabledEnvironment -contains 'Bootstrap__WebPushGenerateKeyPair=true')) 'Ohne Option wird keine VAPID-Erzeugung aktiviert'

    $invalid = New-TestParameters $RootDirectory
    $invalid.WebPushSubject = 'keine-adresse'
    $failed = $false
    try { Assert-InstallParameters $invalid -SkipPortCheck $true | Out-Null } catch { $failed = $true }
    Assert-True $failed 'Ungueltige Web-Push-Kontaktadresse wird abgelehnt'
}

# Prueft eine echte lokale TLS-Verbindung mit einem nur auf den DNS-Namen ausgestellten Zertifikat.
function Test-LocalHttpsReadiness([string]$RootDirectory) {
    if (-not ('WeVereinTestTls' -as [type])) {
        Add-Type -TypeDefinition @'
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.IO;
using System.Threading.Tasks;
/// <summary>Simuliert den HTTPS-Endpunkt des Dienstes auf einem freien lokalen Port.</summary>
public static class WeVereinTestTls {
    /// <summary>Beantwortet eine einzelne Setup-Anfrage ohne PowerShell auf dem Hintergrundthread.</summary>
    public static Task Serve(TcpListener listener, X509Certificate2 cert, bool login) {
        return Task.Run(() => {
            using (var client = listener.AcceptTcpClient())
            using (var tls = new SslStream(client.GetStream())) {
                tls.ReadTimeout = 5000;
                tls.AuthenticateAsServer(cert, false, SslProtocols.Tls12, false);
                var reader = new StreamReader(tls);
                var expected = login ? "POST /api/auth/login HTTP/1.1" : "GET /api/health/ready HTTP/1.1";
                if (reader.ReadLine() != expected) throw new IOException("Unexpected request");
                while (!string.IsNullOrEmpty(reader.ReadLine())) {}
                var bytes = System.Text.Encoding.ASCII.GetBytes(login
                    ? "HTTP/1.1 204 No Content\r\nSet-Cookie: setup=test; Path=/; Secure\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK");
                tls.Write(bytes, 0, bytes.Length);
            }
        });
    }
}
'@
    }
    $key = [Security.Cryptography.RSA]::Create(2048)
    $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=weverein.test', $key,
        [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    # Schannel unter Windows PowerShell 5.1 braucht einen benannten privaten Schluessel.
    $temporary = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddDays(1))
    try { $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new($temporary.Export('Pfx')) }
    finally { $temporary.Dispose() }
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $listener.Start()
        $port = $listener.LocalEndpoint.Port
        $path = Join-Path $RootDirectory 'tls-test.json'
        $config = @{ Kestrel = @{ Endpoints = @{ Https = @{ Url = "https://0.0.0.0:$port" } } }; Deployment = @{ TlsCertificate = @{ Thumbprint = $cert.Thumbprint } } }
        Write-TextFile $path ($config | ConvertTo-Json -Depth 6)
        $server = [WeVereinTestTls]::Serve($listener, $cert, $false)
        try { $url = Wait-HealthReady $path 2 }
        catch { if ($server.IsFaulted) { throw $server.Exception.GetBaseException() }; throw }
        Assert-True ($server.Wait(5000) -and $url -eq "https://127.0.0.1:$port") 'Lokaler HTTPS-Test akzeptiert das konfigurierte DNS-Zertifikat'
        $validator = New-LocalCertificateValidator ('0' * 40)
        Assert-True (!$validator.Invoke($null, $cert, $null, 0)) 'Auch bei fehlerfreier Kette wird ein anderer Fingerabdruck abgelehnt'
        $cookies = [Net.CookieContainer]::new()
        $server = [WeVereinTestTls]::Serve($listener, $cert, $true)
        Test-LocalLogin $url 'admin@example.com' 'example' $cert.Thumbprint $cookies
        Assert-True ($server.Wait(5000) -and $cookies.GetCookieHeader([uri]$url) -eq 'setup=test') 'HTTPS-Anmeldung verarbeitet HTTP 204 und das Sitzungscookie'
    }
    finally {
        $listener.Stop()
        $cert.Dispose()
        $key.Dispose()
    }
}

# Prueft, dass die Deinstallation den Dienst entfernt und Fehler nicht verschluckt.
function Test-ServiceRemoval([string]$RootDirectory) {
    $script:testServiceExists = $true
    $script:testDeleteCalls = 0
    $script:testStopCalls = 0
    function Test-ServiceExists { return $script:testServiceExists }
    function Stop-WeVereinService { $script:testStopCalls++ }
    function Get-CimInstance { return $null }
    function sc.exe {
        $script:testDeleteCalls++
        # 1072 bedeutet: Dienst ist bereits zur Loeschung markiert.
        $global:LASTEXITCODE = 1072
        $script:testServiceExists = $false
    }
    $previousExitCode = $global:LASTEXITCODE
    try { Remove-WeVereinService }
    finally { $global:LASTEXITCODE = $previousExitCode }
    Assert-True ($script:testStopCalls -eq 1) 'Dienst wird vor dem Entfernen gestoppt'
    Assert-True ($script:testDeleteCalls -eq 1) 'Dienst wird ueber sc.exe delete entfernt'
    Assert-True (-not $script:testServiceExists) 'Dienst gilt nach der Loeschung als entfernt'

    function Assert-Administrator { }
    function Get-InstallRegistryValues { return $null }
    function Remove-WeVereinService { throw 'Testfehler beim Entfernen' }
    $propagated = $false
    try { Uninstall-WeVereinService @{} }
    catch { $propagated = $_.Exception.Message -like '*Testfehler beim Entfernen*' }
    Assert-True $propagated 'Fehler beim Entfernen des Dienstes wird nicht verschluckt'
}

# Prueft die Erkennung einer vorhandenen SQLite-Datenbank im Datenordner.
function Test-ExistingDatabaseDetection([string]$RootDirectory) {
    $dataDirectory = Join-Path $RootDirectory 'existing-database'
    New-Item -ItemType Directory -Force -Path (Join-Path $dataDirectory 'data') | Out-Null
    Assert-True (-not (Test-ExistingDatabase $dataDirectory)) 'Ohne Datenbankdatei wird keine vorhandene Datenbank erkannt'
    $databasePath = Join-Path $dataDirectory 'data/weverein.db'
    [System.IO.File]::WriteAllBytes($databasePath, [byte[]]@())
    Assert-True (-not (Test-ExistingDatabase $dataDirectory)) 'Leere Datenbankdatei wird nicht als vorhandene Datenbank erkannt'
    $header = [System.Text.Encoding]::ASCII.GetBytes("SQLite format 3`0")
    [System.IO.File]::WriteAllBytes($databasePath, $header)
    Assert-True (Test-ExistingDatabase $dataDirectory) 'Vorhandene SQLite-Datenbank wird erkannt'
    Assert-True (Test-ExistingDatabase $dataDirectory 'weverein.db') 'Vorhandene SQLite-Datenbank wird mit Dateinamen erkannt'
    [System.IO.File]::WriteAllBytes($databasePath, [System.Text.Encoding]::ASCII.GetBytes('keine datenbank'))
    Assert-True (-not (Test-ExistingDatabase $dataDirectory)) 'Fremde Datei wird nicht als SQLite-Datenbank erkannt'
}

# Prueft, dass die erste Sicherung als ZIP-Archiv erkannt wird.
function Test-BackupArtifactDetection([string]$RootDirectory) {
    $backupDirectory = Join-Path $RootDirectory 'backups'
    New-Item -ItemType Directory -Force -Path $backupDirectory | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $backupDirectory 'weverein-weverein-20261229-120000-abc.zip'), 'archiv')
    $found = Wait-BackupArtifact $backupDirectory 5
    Assert-True ($found -like '*.zip') 'Erste Sicherung wird als ZIP-Archiv erkannt'

    $dbOnly = Join-Path $RootDirectory 'backups-db-only'
    New-Item -ItemType Directory -Force -Path $dbOnly | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $dbOnly 'weverein-weverein-20261229-120000-abc.db'), 'alt')
    $failed = $false
    try { Wait-BackupArtifact $dbOnly 1 | Out-Null } catch { $failed = $true }
    Assert-True $failed 'Alte Sicherung als .db wird nicht mehr als aktuelle Sicherung erkannt'
}

# Prueft die Sicherung der SQLite-Datenbank samt WAL- und SHM-Dateien.
function Test-DatabaseCopy([string]$RootDirectory) {
    $sourceDirectory = Join-Path $RootDirectory 'db-source'
    $destinationDirectory = Join-Path $RootDirectory 'db-backup'
    New-Item -ItemType Directory -Force -Path $sourceDirectory, $destinationDirectory | Out-Null
    foreach ($suffix in @('', '-wal', '-shm')) {
        [System.IO.File]::WriteAllText((Join-Path $sourceDirectory ('weverein.db' + $suffix)), 'inhalt' + $suffix)
    }
    Copy-DatabaseFiles $sourceDirectory $destinationDirectory
    foreach ($suffix in @('', '-wal', '-shm')) {
        Assert-True (Test-Path -LiteralPath (Join-Path $destinationDirectory ('weverein.db' + $suffix))) "Datenbankdatei mit Endung '$suffix' wird kopiert"
    }
}

$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('weverein-helper-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $temporaryRoot | Out-Null
try {
    Test-DeploymentConfiguration $temporaryRoot
    Test-CertificateUpdate $temporaryRoot
    Test-LocalHttpsReadiness $temporaryRoot
    Test-FirewallRuleDefinitions $temporaryRoot
    Test-ServiceBinaryPath $temporaryRoot
    Test-DatabaseFileName $temporaryRoot
    Test-ExistingDatabaseDetection $temporaryRoot
    Test-InstallationParameters $temporaryRoot
    Test-WebPushParameters $temporaryRoot
    Test-BackupArtifactDetection $temporaryRoot
    Test-DatabaseCopy $temporaryRoot
    $previousExitCode = $global:LASTEXITCODE
    try {
        foreach ($exitCode in @(0, 42)) {
            $global:LASTEXITCODE = $exitCode
            Test-ServiceRemoval $temporaryRoot
            Assert-True ($global:LASTEXITCODE -eq $exitCode) "Dienstprüfung erhält den Exit-Code $exitCode"
        }
    }
    finally { $global:LASTEXITCODE = $previousExitCode }
    Write-Host 'Die Hilfsfunktionen des Windows-Dienst-Setups wurden erfolgreich geprueft.'
}
finally {
    Remove-Item -LiteralPath $temporaryRoot -Recurse -Force -ErrorAction SilentlyContinue
}
