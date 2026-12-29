# Installiert, aktualisiert oder entfernt WeVerein auf einem Rechner mit Docker Compose.
# Meldungen verzichten auf Umlaute: Windows PowerShell 5.1 liest UTF-8 ohne BOM als Windows-1252.
[CmdletBinding(DefaultParameterSetName = 'Install')]
param(
    [string]$InstallDirectory = 'C:\WeVerein',
    [Parameter(ParameterSetName = 'Update', Mandatory = $true)][switch]$Update,
    [Parameter(ParameterSetName = 'Uninstall', Mandatory = $true)][switch]$Uninstall,
    [string]$Version = '',
    [string]$ImagePrefix = 'ghcr.io/wetcon',
    [string]$ProjectName = 'weverein',
    [switch]$SkipPull
)

$ErrorActionPreference = 'Stop'
$ComposeBase = Join-Path $InstallDirectory 'docker-compose.deploy.yml'
$ComposeHttps = Join-Path $InstallDirectory 'docker-compose.deploy.https.yml'
$EnvFile = Join-Path $InstallDirectory '.env'
$DefaultDatabaseFileName = 'weverein.db'

# Fragt einen Text ab und liefert bei leerer Eingabe den Vorgabewert.
function Read-Value([string]$Prompt, [string]$Default = '') {
    $suffix = if ($Default) { " [$Default]" } else { '' }
    $value = "$(Read-Host "$Prompt$suffix")".Trim()
    if ([string]::IsNullOrWhiteSpace($value)) { return $Default }
    return $value
}

# Stellt eine Ja/Nein-Frage; ohne Eingabe gilt Nein, mit DefaultYes Ja.
function Read-YesNo([string]$Prompt, [switch]$DefaultYes) {
    $suffix = if ($DefaultYes) { '(J/n)' } else { '(j/N)' }
    $answer = "$(Read-Host "$Prompt $suffix")".Trim()
    if ([string]::IsNullOrWhiteSpace($answer)) { return [bool]$DefaultYes }
    return $answer -match '^(j|y)$'
}

# Prueft eine VAPID-Kontaktadresse auf absolute https:- oder mailto:-Angabe bis 500 Zeichen.
function Test-WebPushSubject([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value) -or $Value.Trim().Length -gt 500) { return $false }
    $uri = $null
    if (-not [System.Uri]::TryCreate($Value.Trim(), [System.UriKind]::Absolute, [ref]$uri)) { return $false }
    return $uri.Scheme -eq 'https' -or $uri.Scheme -eq 'mailto'
}

# Fragt ein Kennwort verdeckt ab und liefert es als Klartext fuer den laufenden Prozess.
function Read-Secret([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

# Fragt eine ganze Zahl ab, bis sie im zulaessigen Bereich liegt.
function Read-Integer([string]$Prompt, [long]$Default, [long]$Minimum, [long]$Maximum) {
    while ($true) {
        $number = [long]0
        if ([long]::TryParse((Read-Value $Prompt "$Default"), [ref]$number) -and $number -ge $Minimum -and $number -le $Maximum) {
            return $number
        }
        Write-Host "Bitte eine ganze Zahl zwischen $Minimum und $Maximum eingeben."
    }
}

# Prueft, ob der Port auf diesem Rechner noch frei ist.
function Test-PortFree([int]$Port) {
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $Port)
    try { $listener.Start(); return $true }
    catch { return $false }
    finally { try { $listener.Stop() } catch { } }
}

# Fragt einen freien Port ab, der sich vom bereits vergebenen Port unterscheidet.
function Read-Port([string]$Prompt, [int]$Default, [int]$Used = 0) {
    while ($true) {
        $number = [int](Read-Integer $Prompt $Default 1 65535)
        if ($number -eq $Used) { Write-Host 'HTTP- und HTTPS-Port muessen verschieden sein.'; continue }
        if (-not (Test-PortFree $number)) { Write-Host "Der Port $number ist bereits belegt."; continue }
        return $number
    }
}

# Legt den Ordner bei Bedarf an und stellt sicher, dass er absolut und beschreibbar ist.
function Assert-AbsolutePath([string]$Value, [string]$Label) {
    if (-not [System.IO.Path]::IsPathRooted($Value)) { throw "$Label muss ein absoluter Pfad sein." }
    if (-not (Test-Path -LiteralPath $Value)) { New-Item -ItemType Directory -Force -Path $Value | Out-Null }
    $probe = Join-Path $Value ('.weverein-write-test-' + [Guid]::NewGuid().ToString('N'))
    try {
        [System.IO.File]::WriteAllText($probe, 'test')
        Remove-Item -LiteralPath $probe -Force
    }
    catch { throw "$Label ist nicht beschreibbar: $Value" }
    return (Resolve-Path -LiteralPath $Value).Path
}

# Fragt den Dateinamen der SQLite-Datenbank ab und verlangt einen Dateinamen mit der Endung .db ohne Pfadangabe.
function Read-DatabaseFileName([string]$Default) {
    while ($true) {
        $name = Read-Value 'Datenbankdatei' $Default
        $hasInvalidChars = $name.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -ge 0
        if ($name -and -not $hasInvalidChars -and [System.IO.Path]::GetFileName($name) -eq $name -and $name -notin @('.', '..') -and $name -imatch '\.db$') {
            return $name
        }
        Write-Host 'Bitte einen Dateinamen mit der Endung .db ohne Pfadangabe eingeben.'
    }
}

# Schreibt Zeilen als UTF-8 ohne BOM.
function Write-Lines([string]$Path, [string[]]$Lines) {
    [System.IO.File]::WriteAllText($Path, ($Lines -join "`n") + "`n", [System.Text.UTF8Encoding]::new($false))
}

# Wandelt einen Host-Pfad in die von Compose erwartete Schreibweise fuer die .env-Datei um.
function ConvertTo-EnvPath([string]$Path) {
    return "'" + ($Path -replace '\\', '/') + "'"
}

# Liest einen Wert aus der .env-Datei der Installation.
function Get-EnvValue([string]$Key, [string]$Default = '') {
    foreach ($line in [System.IO.File]::ReadAllLines($EnvFile)) {
        if ($line.StartsWith("$Key=")) { return $line.Substring($Key.Length + 1).Trim().Trim("'") }
    }
    return $Default
}

# Aendert einen Wert der .env-Datei und laesst alle anderen Zeilen unveraendert.
function Set-EnvValue([string]$Key, [string]$Value) {
    $found = $false
    $lines = @([System.IO.File]::ReadAllLines($EnvFile) | ForEach-Object {
        if ($_.StartsWith("$Key=")) { $found = $true; "$Key=$Value" } else { $_ }
    })
    if (-not $found) { $lines += "$Key=$Value" }
    Write-Lines $EnvFile $lines
}

# Fuehrt Docker Compose mit den Dateien der Installation aus und meldet Fehler als Ausnahme.
function Invoke-Compose([string[]]$Arguments) {
    $all = @('compose', '-p', $script:ProjectName, '--env-file', $EnvFile, '-f', $ComposeBase)
    if (Test-Path -LiteralPath $ComposeHttps) { $all += @('-f', $ComposeHttps) }
    & docker @all @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Docker Compose ist mit Exit-Code $LASTEXITCODE fehlgeschlagen." }
}

# Laedt mitgelieferte Images aus dem Ordner images des Pakets, sonst aus der GitHub Container Registry.
function Get-Images {
    if ($SkipPull) { return }
    $archives = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'images/*') -Include '*.tar', '*.tar.gz' -File -ErrorAction SilentlyContinue)
    if ($archives.Count -gt 0) {
        foreach ($archive in $archives) {
            Write-Host "Mitgelieferte Docker-Images werden geladen: $($archive.Name)"
            & docker load -i $archive.FullName
            if ($LASTEXITCODE -ne 0) { throw "Die mitgelieferten Docker-Images konnten nicht geladen werden: $($archive.Name)" }
        }
        $prefix = Get-EnvValue 'WEVEREIN_IMAGE_PREFIX'
        $tag = Get-EnvValue 'WEVEREIN_VERSION'
        foreach ($image in @("$prefix/weverein-api:$tag", "$prefix/weverein-web:$tag")) {
            if (-not (& docker image ls -q $image)) { throw "Das Paket enthaelt das benoetigte Docker-Image nicht: $image" }
        }
        return
    }
    try { Invoke-Compose @('pull') }
    catch {
        throw 'Die Docker-Images konnten nicht geladen werden. Pruefen Sie die Internetverbindung. Bei nicht oeffentlichen Images melden Sie sich zuerst mit "docker login ghcr.io" an.'
    }
}

# Startet beide Container und prueft die Anwendung ueber den Webserver.
function Start-Stack([switch]$Recreate) {
    $arguments = @('up', '-d', '--wait', '--wait-timeout', '180')
    if ($Recreate) { $arguments += '--force-recreate' }
    Invoke-Compose $arguments
    $url = if (Test-Path -LiteralPath $ComposeHttps) { 'https://127.0.0.1:8443' } else { 'http://127.0.0.1:8080' }
    Invoke-Compose @('exec', '-T', 'web', 'wget', '-q', '-O', '/dev/null', '--no-check-certificate', "$url/api/health/ready")
}

# Prueft, ob Docker mit Compose vorhanden ist und laeuft; bietet andernfalls die Installation an.
function Assert-Docker {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        if (Read-YesNo 'Docker fehlt. Soll Docker Desktop ueber winget installiert werden?') {
            & winget install -e --id Docker.DockerDesktop
            if ($LASTEXITCODE -ne 0) { throw 'Docker konnte nicht ueber winget installiert werden.' }
            throw 'Docker wurde installiert. Bitte starten Sie den Rechner neu und fuehren Sie den Installer erneut aus.'
        }
        throw 'Docker mit Compose-Erweiterung ist erforderlich.'
    }
    & docker compose version | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Die Docker-Compose-Erweiterung ist nicht verfuegbar.' }
    & docker info --format '{{.ServerVersion}}' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Docker laeuft nicht. Bitte starten Sie Docker Desktop und fuehren Sie den Installer erneut aus.' }
}

# Bestimmt die Version aus dem Parameter, der Datei VERSION des Pakets oder dem Tag latest.
function Get-TargetVersion {
    $versionFile = Join-Path $PSScriptRoot 'VERSION'
    $value = if ($Version) { $Version }
    elseif (Test-Path -LiteralPath $versionFile) { [System.IO.File]::ReadAllText($versionFile).Trim() }
    else { 'latest' }
    if ($value -notmatch '^[A-Za-z0-9_][A-Za-z0-9_.-]*$') { throw "Ungueltige Version: $value" }
    return $value
}

# Laedt das PFX-Zertifikat zur Probe und verlangt einen privaten Schluessel.
function Assert-Certificate([string]$Path, [string]$Password) {
    if ([string]::IsNullOrEmpty($Password)) { throw 'Das Zertifikatskennwort darf nicht leer sein.' }
    try {
        $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($Path, $Password)
        $hasPrivateKey = $certificate.HasPrivateKey
        $certificate.Dispose()
    }
    catch { throw "Das Zertifikat konnte nicht geladen werden: $($_.Exception.Message)" }
    if (-not $hasPrivateKey) { throw 'Das Zertifikat enthaelt keinen privaten Schluessel.' }
}

# Kopiert die Datenbank samt WAL-Dateien von einem Ordner in einen anderen.
function Copy-Database([string]$Source, [string]$Destination, [string]$FileName) {
    foreach ($suffix in @('', '-wal', '-shm')) {
        $file = Join-Path $Source ($FileName + $suffix)
        if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $Destination -Force }
    }
}

# Entfernt Container und Bereitstellungsdateien; Daten und Sicherungen bleiben erhalten.
function Uninstall-WeVerein {
    Invoke-Compose @('down', '--remove-orphans')
    Remove-Item $EnvFile, $ComposeBase, $ComposeHttps -Force -ErrorAction SilentlyContinue
    Write-Host 'Container und Bereitstellungsdateien wurden entfernt. Daten und Sicherungen bleiben erhalten.'
}

# Aktualisiert die Installation mit vorheriger Datenbankkopie und kehrt bei einem Fehler zur alten Version zurueck.
function Update-WeVerein {
    $newVersion = Get-TargetVersion
    $dataDirectory = Get-EnvValue 'DATA_DIRECTORY'
    $databaseFileName = Get-EnvValue 'DATABASE_FILE_NAME' $DefaultDatabaseFileName
    $timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $copyDirectory = Join-Path (Get-EnvValue 'BACKUP_DIRECTORY') "vor-update-$timestamp"
    $configuration = @($EnvFile, $ComposeBase, $ComposeHttps) | Where-Object { Test-Path -LiteralPath $_ }
    $stopped = $false
    $copied = $false
    Write-Host "Aktualisierung von $(Get-EnvValue 'WEVEREIN_VERSION') auf $newVersion"
    if (Test-Path -LiteralPath $ComposeHttps) {
        $env:TLS_CERT_PASSWORD = Read-Secret 'Zertifikatskennwort'
        Assert-Certificate (Get-EnvValue 'TLS_CERT_FILE') $env:TLS_CERT_PASSWORD
    }
    New-Item -ItemType Directory -Force -Path $copyDirectory | Out-Null
    Copy-Item -LiteralPath $configuration -Destination $copyDirectory -Force
    try {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docker-compose.deploy.yml') -Destination $ComposeBase -Force
        if (Test-Path -LiteralPath $ComposeHttps) {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docker-compose.deploy.https.yml') -Destination $ComposeHttps -Force
        }
        Set-EnvValue 'WEVEREIN_VERSION' $newVersion
        Get-Images
        $stopped = $true
        Invoke-Compose @('stop')
        Copy-Database $dataDirectory $copyDirectory $databaseFileName
        $copied = $true
        Start-Stack -Recreate
    }
    catch {
        $reason = $_.Exception.Message
        Write-Host "Aktualisierung fehlgeschlagen: $reason"
        Write-Host 'Die vorherige Version wird wiederhergestellt.'
        if ($stopped) { Invoke-Compose @('stop') }
        foreach ($file in $configuration) {
            Copy-Item -LiteralPath (Join-Path $copyDirectory (Split-Path -Leaf $file)) -Destination $file -Force
        }
        if ($copied) {
            foreach ($suffix in @('', '-wal', '-shm')) {
                Remove-Item -LiteralPath (Join-Path $dataDirectory ($databaseFileName + $suffix)) -Force -ErrorAction SilentlyContinue
            }
            Copy-Database $copyDirectory $dataDirectory $databaseFileName
        }
        if ($stopped) { Start-Stack -Recreate }
        throw "Die Aktualisierung wurde zurueckgenommen: $reason"
    }
    Write-Host "WeVerein wurde auf $newVersion aktualisiert."
    Write-Host "Datenbank und Konfiguration vor der Aktualisierung: $copyDirectory"
}

# Fragt alle Werte ab, richtet die Container ein und entfernt sie bei einem Fehler wieder.
function Install-WeVerein {
    $targetVersion = Get-TargetVersion

    Write-Host 'Netzwerk'
    $httpPort = Read-Port 'HTTP-Port' 8080
    $httpsEnabled = Read-YesNo 'HTTPS aktivieren? Erforderlich fuer den Zugriff von anderen Geraeten.'
    $httpsPort = 8443
    if ($httpsEnabled) {
        $httpsPort = Read-Port 'HTTPS-Port' 8443 $httpPort
        $useAcme = Read-YesNo 'Zertifikat per Let''s Encrypt ueber acme.sh (IONOS) ausstellen?'
        if ($useAcme) {
            $tlsCertFile = Join-Path $InstallDirectory 'certs\site.pfx'
            $tlsCertPassword = Read-Secret 'Zertifikatskennwort fuer die PFX-Datei'
            $acmeScript = Join-Path $PSScriptRoot 'New-WeVereinAcmeCertificate.ps1'
            if (-not (Test-Path -LiteralPath $acmeScript -PathType Leaf)) {
                throw 'Das Skript New-WeVereinAcmeCertificate.ps1 fehlt im Installationspaket.'
            }
            $securePassword = ConvertTo-SecureString $tlsCertPassword -AsPlainText -Force
            & $acmeScript -PfxPath $tlsCertFile -PfxPassword $securePassword
            Assert-Certificate $tlsCertFile $tlsCertPassword
        }
        else {
            do {
                $tlsCertFile = Read-Value 'Pfad zur PFX-Zertifikatsdatei'
                $certificateFound = $tlsCertFile -and (Test-Path -LiteralPath $tlsCertFile -PathType Leaf)
                if (-not $certificateFound) { Write-Host 'Die Zertifikatsdatei wurde nicht gefunden.' }
            } while (-not $certificateFound)
            $tlsCertFile = (Resolve-Path -LiteralPath $tlsCertFile).Path
            $tlsCertPassword = Read-Secret 'Zertifikatskennwort'
            Assert-Certificate $tlsCertFile $tlsCertPassword
        }
    }

    Write-Host 'Daten und Sicherung'
    $dataDirectory = Assert-AbsolutePath (Read-Value 'Datenverzeichnis' (Join-Path $InstallDirectory 'data')) 'Datenverzeichnis'
    $databaseFileName = Read-DatabaseFileName $DefaultDatabaseFileName
    $backupDirectory = Assert-AbsolutePath (Read-Value 'Sicherungsordner' (Join-Path $InstallDirectory 'backups')) 'Sicherungsordner'
    if ([System.IO.Path]::GetPathRoot($dataDirectory) -ieq [System.IO.Path]::GetPathRoot($backupDirectory)) {
        Write-Host 'Hinweis: Datenbank und Sicherung liegen auf demselben Laufwerk. Bei Verlust des Laufwerks gehen beide verloren.'
    }
    $backupEnabled = -not (Read-YesNo 'Automatische Sicherung deaktivieren?')
    $backupSchedule = Read-Integer 'Sicherungszyklus in Minuten' 1440 1 525600
    $backupRetention = Read-Integer 'Aufbewahrungsfrist in Tagen' 30 1 36500
    $backupFreeSpace = Read-Integer 'Freiraumschwelle in Bytes' 104857600 0 ([long]::MaxValue)
    $backupEmail = Read-Value 'Benachrichtigungsadresse fuer Sicherungen'
    $backupNotifySuccess = Read-YesNo 'Auch erfolgreiche Sicherungen melden?'
    $backupWorker = Read-Integer 'Prueftakt des Sicherungsdienstes in Sekunden' 60 5 86400

    Write-Host 'Erst-Einrichtung'
    if (Test-Path -LiteralPath (Join-Path $dataDirectory $databaseFileName)) {
        Write-Host 'Hinweis: Im Datenverzeichnis liegt bereits eine Datenbank. Vorhandene Konten bleiben gueltig; die folgenden Angaben gelten nur fuer eine leere Datenbank.'
    }
    $organizationName = Read-Value 'Vereinsname'
    if (-not $organizationName) { throw 'Der Vereinsname darf nicht leer sein.' }
    $adminEmail = Read-Value 'Administrator-E-Mail'
    if ($adminEmail -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') { throw 'Bitte eine gueltige Administrator-E-Mail-Adresse eingeben.' }
    while ($true) {
        $adminPassword = Read-Secret 'Administratorkennwort (mind. 12 Zeichen mit Gross-/Kleinbuchstaben, Ziffer, Sonderzeichen)'
        if ($adminPassword -cne (Read-Secret 'Kennwort wiederholen')) { Write-Host 'Die Kennwoerter stimmen nicht ueberein.'; continue }
        if ($adminPassword.Length -ge 12 -and $adminPassword -cmatch '[A-Z]' -and $adminPassword -cmatch '[a-z]' -and
            $adminPassword -match '[0-9]' -and $adminPassword -match '[^A-Za-z0-9]') { break }
        Write-Host 'Das Kennwort erfuellt die Richtlinie nicht.'
    }

    Write-Host 'Web Push'
    $webPushGenerateKeyPair = Read-YesNo 'VAPID-Schluesselpaar fuer Web Push erzeugen und hinterlegen?' -DefaultYes
    $webPushSubject = ''
    if ($webPushGenerateKeyPair) {
        $defaultWebPushSubject = "mailto:$adminEmail"
        do {
            $webPushSubject = Read-Value 'Kontaktadresse fuer Web Push (mailto: oder https:)' $defaultWebPushSubject
            if (-not (Test-WebPushSubject $webPushSubject)) {
                Write-Host 'Bitte eine gueltige mailto:- oder https:-Adresse angeben.'
            }
        } while (-not (Test-WebPushSubject $webPushSubject))
        $webPushSubject = $webPushSubject.Trim()
    }

    New-Item -ItemType Directory -Force -Path $InstallDirectory | Out-Null
    $envLines = @(
        "WEVEREIN_PROJECT_NAME=$ProjectName",
        "WEVEREIN_IMAGE_PREFIX=$ImagePrefix",
        "WEVEREIN_VERSION=$targetVersion",
        "HTTP_BIND=$(if ($httpsEnabled) { '0.0.0.0' } else { '127.0.0.1' })",
        "HTTP_PORT=$httpPort",
        'HTTPS_BIND=0.0.0.0',
        "HTTPS_PORT=$httpsPort",
        "DATA_DIRECTORY=$(ConvertTo-EnvPath $dataDirectory)",
        "DATABASE_FILE_NAME=$databaseFileName",
        "BACKUP_DIRECTORY=$(ConvertTo-EnvPath $backupDirectory)",
        'BACKUP_DATABASE_REFERENCE=weverein',
        "BACKUP_ENABLED=$("$backupEnabled".ToLowerInvariant())",
        "BACKUP_SCHEDULE=$backupSchedule",
        "BACKUP_RETENTION_PERIOD=$backupRetention",
        "BACKUP_FREE_SPACE_WARNING_BYTES=$backupFreeSpace",
        "BACKUP_NOTIFICATION_EMAIL=$backupEmail",
        "BACKUP_NOTIFY_ON_SUCCESS=$("$backupNotifySuccess".ToLowerInvariant())",
        "BACKUP_WORKER_INTERVAL_SECONDS=$backupWorker"
    )
    try {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docker-compose.deploy.yml') -Destination $ComposeBase -Force
        if ($httpsEnabled) {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docker-compose.deploy.https.yml') -Destination $ComposeHttps -Force
            $envLines += "TLS_CERT_FILE=$(ConvertTo-EnvPath $tlsCertFile)"
            $env:TLS_CERT_PASSWORD = $tlsCertPassword
        }
        Write-Lines $EnvFile $envLines
        Get-Images
        $env:BOOTSTRAP_ORGANIZATION_NAME = $organizationName
        $env:BOOTSTRAP_ADMINISTRATOR_EMAIL = $adminEmail
        $env:BOOTSTRAP_ADMINISTRATOR_PASSWORD = $adminPassword
        if ($webPushGenerateKeyPair) {
            $env:Bootstrap__WebPushGenerateKeyPair = 'true'
            $env:Bootstrap__WebPushSubject = $webPushSubject
        }
        Start-Stack
        # Der zweite Start erzeugt die Container ohne Erstzugangsdaten neu, damit das Kennwort nicht in Docker verbleibt.
        Clear-Secrets
        if ($httpsEnabled) { $env:TLS_CERT_PASSWORD = $tlsCertPassword }
        Start-Stack -Recreate
    }
    catch {
        Write-Host "Installation fehlgeschlagen: $($_.Exception.Message)"
        if (Test-Path -LiteralPath $EnvFile) {
            try { Invoke-Compose @('logs', '--tail', '40') } catch { }
            try { Invoke-Compose @('down', '--remove-orphans') } catch { Write-Host 'Die Container konnten nicht vollstaendig entfernt werden.' }
        }
        Remove-Item $EnvFile, $ComposeBase, $ComposeHttps -Force -ErrorAction SilentlyContinue
        throw
    }

    if ($backupEnabled) {
        $deadline = (Get-Date).AddSeconds(30)
        while (-not (Get-ChildItem -LiteralPath $backupDirectory -Filter 'weverein-*.zip' -File) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
        if (-not (Get-ChildItem -LiteralPath $backupDirectory -Filter 'weverein-*.zip' -File)) {
            Write-Host 'Hinweis: Noch keine Sicherungsdatei gefunden. Bitte pruefen Sie den Sicherungsordner spaeter erneut.'
        }
    }
    Write-Host ''
    Write-Host "WeVerein $targetVersion ist eingerichtet."
    if ($httpsEnabled) { Write-Host "Adresse: https://<Name aus dem Zertifikat>:$httpsPort" }
    else {
        Write-Host "Adresse: http://localhost:$httpPort"
        Write-Host 'Ohne HTTPS ist WeVerein nur auf diesem Rechner erreichbar.'
    }
    Write-Host "Datenverzeichnis: $dataDirectory"
    Write-Host "Datenbankdatei: $databaseFileName"
    Write-Host "Sicherungsordner: $backupDirectory"
    Write-Host "Konfiguration: $EnvFile"
    Write-Host "Administrator: $adminEmail"
    if ($webPushGenerateKeyPair) { Write-Host 'Web Push: mit erzeugtem VAPID-Schluesselpaar eingerichtet' }
    else { Write-Host 'Web Push: nicht eingerichtet' }
}

# Entfernt Kennwoerter und Erstzugangsdaten aus der Prozessumgebung.
function Clear-Secrets {
    Remove-Item Env:BOOTSTRAP_ORGANIZATION_NAME, Env:BOOTSTRAP_ADMINISTRATOR_EMAIL, Env:BOOTSTRAP_ADMINISTRATOR_PASSWORD, Env:Bootstrap__WebPushGenerateKeyPair, Env:Bootstrap__WebPushSubject, Env:TLS_CERT_PASSWORD -ErrorAction SilentlyContinue
}

$isInstalled = (Test-Path -LiteralPath $EnvFile) -and (Test-Path -LiteralPath $ComposeBase)
if (($Update -or $Uninstall) -and -not $isInstalled) {
    throw "Unter $InstallDirectory wurde keine WeVerein-Installation gefunden."
}
if (-not ($Update -or $Uninstall) -and $isInstalled) {
    Write-Host "Unter $InstallDirectory ist WeVerein bereits installiert. Es wurde nichts veraendert. Zum Aktualisieren verwenden Sie -Update."
    return
}
if ($isInstalled) { $ProjectName = Get-EnvValue 'WEVEREIN_PROJECT_NAME' $ProjectName }

Assert-Docker
try {
    if ($Uninstall) { Uninstall-WeVerein }
    elseif ($Update) { Update-WeVerein }
    else { Install-WeVerein }
}
finally { Clear-Secrets }
