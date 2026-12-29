# Prueft das Installationspaket mit lokal vorhandenen Images: Installation, Anmeldung, Sicherung,
# Aktualisierung, Ruecknahme und Deinstallation, jeweils ohne und mit HTTPS.
[CmdletBinding()]
param(
    [string]$InstallerDirectory = '',
    [string]$ImagePrefix = 'ghcr.io/wetcon',
    [string]$Version = 'latest',
    [int]$HttpPort = 18080,
    [int]$HttpsPort = 18443
)

$ErrorActionPreference = 'Stop'
if (-not $InstallerDirectory) { $InstallerDirectory = Join-Path $PSScriptRoot '../../installer' }
$installer = Join-Path (Resolve-Path $InstallerDirectory).Path 'Install-WeVerein.ps1'
$root = Join-Path ([System.IO.Path]::GetTempPath()) ('weverein-installer-' + [Guid]::NewGuid().ToString('N'))
$password = 'Installer-Test-2026!$x'
$certificatePassword = 'Zertifikat-$1 Test'
$curl = if ($env:OS -eq 'Windows_NT') { 'curl.exe' } else { 'curl' }
$runId = [Guid]::NewGuid().ToString('N').Substring(0, 10)
$noUpdateTag = "installer-test-defekt-$runId"
$hasImageArchive = Test-Path (Join-Path (Split-Path -Parent $installer) 'images/*.tar')

# Ersetzt die interaktive Eingabe des Installers durch vorbereitete Antworten.
function global:Read-Host {
    param([Parameter(Position = 0)][string]$Prompt, [switch]$AsSecureString)
    $answer = ''
    foreach ($key in $global:InstallerAnswers.Keys) {
        if ($Prompt.StartsWith($key)) { $answer = $global:InstallerAnswers[$key]; break }
    }
    if ($AsSecureString) { return ConvertTo-SecureString $answer -AsPlainText -Force }
    return $answer
}

# Bricht den Test mit einer Meldung ab, wenn die Bedingung nicht erfuellt ist.
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "Pruefung fehlgeschlagen: $Message" }
    Write-Host "OK: $Message"
}

# Liefert den HTTP-Status einer Anfrage; selbst signierte Zertifikate sind im Test zulaessig.
function Get-Status([string[]]$Arguments) {
    return (& $curl -k -s -o $(if ($env:OS -eq 'Windows_NT') { 'NUL' } else { '/dev/null' }) -w '%{http_code}' @Arguments)
}

# Meldet sich mit dem im Installer angelegten Konto an.
function Assert-Login([string]$BaseUrl, [string]$Message) {
    $body = Join-Path $root 'login.json'
    [System.IO.File]::WriteAllText($body, (@{ email = 'admin@example.org'; password = $password; rememberMe = $false } | ConvertTo-Json))
    $status = Get-Status @('-H', 'Content-Type: application/json', '--data-binary', "@$body", "$BaseUrl/api/auth/login")
    Assert-True ($status -match '^20[04]$') "$Message (HTTP $status)"
}

# Erstellt ein selbst signiertes Zertifikat als PFX-Datei.
function New-TestCertificate([string]$Path) {
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    $request = [System.Security.Cryptography.X509Certificates.CertificateRequest]::new(
        'CN=weverein.test', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256,
        [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $certificate = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddDays(30))
    [System.IO.File]::WriteAllBytes($Path, $certificate.Export('Pfx', $certificatePassword))
}

# Durchlaeuft den vollstaendigen Lebenszyklus einer Installation.
function Test-Lifecycle([bool]$Https) {
    $name = if ($Https) { 'https' } else { 'http' }
    $project = "weverein-installer-test-$runId-$name"
    $directory = Join-Path $root "$name mit Leerzeichen"
    $data = Join-Path $directory 'data'
    $databaseFileName = "verein-$name.db"
    $backups = Join-Path $directory 'backups'
    $baseUrl = if ($Https) { "https://localhost:$HttpsPort" } else { "http://localhost:$HttpPort" }
    $global:InstallerAnswers = [ordered]@{
        'HTTPS aktivieren'            = $(if ($Https) { 'j' } else { 'n' })
        'HTTP-Port'                   = "$HttpPort"
        'HTTPS-Port'                  = "$HttpsPort"
        'Pfad zur PFX'                = (Join-Path $root 'site.pfx')
        'Zertifikatskennwort'         = $certificatePassword
        'Datenverzeichnis'            = $data
        'Datenbankdatei'              = $databaseFileName
        'Sicherungsordner'            = $backups
        'Prueftakt'                   = '5'
        'Vereinsname'                 = "Testverein S$([char]0xFC)d"
        'Administrator-E-Mail'        = 'admin@example.org'
        'Administratorkennwort'       = $password
        'Kennwort wiederholen'        = $password
        'VAPID-Schluesselpaar'        = 'j'
        'Kontaktadresse fuer Web Push' = 'mailto:admin@example.org'
    }
    $common = @{ InstallDirectory = $directory; SkipPull = -not $hasImageArchive }
    try {
        if ($hasImageArchive) {
            & docker rmi -f "$ImagePrefix/weverein-api:$Version" "$ImagePrefix/weverein-web:$Version" | Out-Null
            Assert-True (-not (& docker image ls -q "$ImagePrefix/weverein-api:$Version")) "$name`: Image vor der Installation nicht vorhanden"
        }
        & $installer @common -ImagePrefix $ImagePrefix -Version $Version -ProjectName $project
        Assert-Login $baseUrl "$name`: Anmeldung nach der Installation"
        $cookieFile = Join-Path $root "cookies-$name.txt"
        $loginBody = Join-Path $root 'login.json'
        $loginStatus = & $curl -k -s -o $(if ($env:OS -eq 'Windows_NT') { 'NUL' } else { '/dev/null' }) -w '%{http_code}' -c $cookieFile -H 'Content-Type: application/json' --data-binary "@$loginBody" "$baseUrl/api/auth/login"
        Assert-True ($loginStatus -match '^20[04]$') "$name`: Anmeldung fuer Web-Push-Pruefung"
        $webPushJson = & $curl -k -s -b $cookieFile "$baseUrl/api/organization/web-push-settings"
        Assert-True ("$webPushJson" -match '"isConfigured":true' -and "$webPushJson" -match '"hasPrivateKey":true' -and "$webPushJson" -match '"usesFallback":false' -and "$webPushJson" -match '"subject":"mailto:admin@example.org"') "$name`: Web Push ist mit erzeugtem VAPID-Schluesselpaar konfiguriert"
        Assert-True ((Get-Status @("$baseUrl/")) -eq '200') "$name`: Oberflaeche wird ausgeliefert"
        Assert-True (@(Get-ChildItem $backups -Filter 'weverein-*.zip' -File).Count -gt 0) "$name`: erste Sicherung vorhanden"
        $environment = & docker inspect "$project-api-1" --format '{{json .Config.Env}}'
        Assert-True (-not "$environment".Contains('Installer-Test-2026')) "$name`: kein Administratorkennwort im Container"
        # Docker kann in Config.Env auch Namen ohne Wert aufführen, die im Container nicht gesetzt sind.
        $containerEnvironment = & docker exec "$project-api-1" printenv
        Assert-True ($LASTEXITCODE -eq 0) "$name`: Container-Umgebung lesbar"
        Assert-True (-not ($containerEnvironment -cmatch '^Bootstrap__WebPush(GenerateKeyPair|Subject)=')) "$name`: keine Web-Push-Bootstrap-Angabe im Container"
        $configuration = [System.IO.File]::ReadAllText((Join-Path $directory '.env'))
        Assert-True (-not $configuration.Contains($password) -and -not $configuration.Contains($certificatePassword)) "$name`: keine Kennwoerter in .env"
        Assert-True (-not $configuration.Contains('Bootstrap__WebPush')) "$name`: keine Web-Push-Bootstrap-Angabe in .env"
        Assert-True ($configuration.Contains("DATABASE_FILE_NAME=$databaseFileName")) "$name`: Datenbankname in .env"
        if ($Https) {
            $location = & $curl -s -o $(if ($env:OS -eq 'Windows_NT') { 'NUL' } else { '/dev/null' }) -w '%{redirect_url}' "http://localhost:$HttpPort/start"
            Assert-True ($location -eq "https://localhost:$HttpsPort/start") "$name`: Umleitung auf den gewaehlten HTTPS-Port"
        }

        & $installer @common -Update -Version $Version
        Assert-Login $baseUrl "$name`: Anmeldung nach der Aktualisierung"
        Assert-True (@(Get-ChildItem $backups -Directory -Filter 'vor-update-*').Count -eq 1) "$name`: Datenbankkopie vor der Aktualisierung"

        $failed = $false
        try { & $installer @common -Update -Version $noUpdateTag } catch { $failed = $true; Write-Host $_.Exception.Message }
        Assert-True $failed "$name`: defekte Version wird abgewiesen"
        Assert-Login $baseUrl "$name`: vorherige Version laeuft nach der Ruecknahme"
        Assert-True ([System.IO.File]::ReadAllText((Join-Path $directory '.env')).Contains("WEVEREIN_VERSION=$Version`n")) "$name`: vorherige Version in .env"

        & $installer @common -Uninstall
        Assert-True (-not (& docker ps -aq --filter "label=com.docker.compose.project=$project")) "$name`: Container entfernt"
        Assert-True (Test-Path (Join-Path $data $databaseFileName)) "$name`: Datenbank bleibt erhalten"
    }
    finally {
        $containers = @(& docker ps -aq --filter "label=com.docker.compose.project=$project")
        if ($containers) { & docker rm -f @containers | Out-Null }
        $networks = @(& docker network ls -q --filter "label=com.docker.compose.project=$project")
        if ($networks) { & docker network rm @networks | Out-Null }
        $volumes = @(& docker volume ls -q --filter "label=com.docker.compose.project=$project")
        if ($volumes) { & docker volume rm @volumes | Out-Null }
    }
}

New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    New-TestCertificate (Join-Path $root 'site.pfx')
    # Ein API-Image, das sofort endet, erzwingt die Ruecknahme einer Aktualisierung.
    & docker tag "$ImagePrefix/weverein-web:$Version" "$ImagePrefix/weverein-api:$noUpdateTag"
    & docker tag "$ImagePrefix/weverein-web:$Version" "$ImagePrefix/weverein-web:$noUpdateTag"
    if ($LASTEXITCODE -ne 0) { throw 'Die zu pruefenden Images fehlen lokal.' }
    Test-Lifecycle $false
    Test-Lifecycle $true
    Write-Host 'Das Installationspaket wurde erfolgreich geprueft.'
}
finally {
    & docker rmi "$ImagePrefix/weverein-api:$noUpdateTag" "$ImagePrefix/weverein-web:$noUpdateTag" | Out-Null
    Remove-Item Function:\Read-Host -ErrorAction SilentlyContinue
    Remove-Variable InstallerAnswers -Scope Global -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
