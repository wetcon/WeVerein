# Gemeinsame Hilfsfunktionen des Windows-Dienst-Setups. Wird von WeVerein.Service.ps1
# geladen und von Tests direkt eingebunden. Meldungen verzichten wegen Windows PowerShell 5.1
# auf Umlaute.

$script:WeVereinServiceName = 'WeVerein'
$script:WeVereinRegistryPath = 'HKLM:\Software\WeVerein\WindowsService'
$script:WeVereinServiceRegistryPath = 'HKLM:\SYSTEM\CurrentControlSet\Services\WeVerein'
$script:WeVereinFirewallGroup = 'WeVerein'
$script:WeVereinFirewallRuleName = 'WeVerein-HTTPS'
$script:WeVereinHttpFirewallRuleName = 'WeVerein-HTTP'
$script:WeVereinDatabaseFileName = 'weverein.db'
$script:WeVereinDefaultMaxFileSizeBytes = 26214400

# Schreibt eine Fortschritts- oder Fehlermeldung auf die Konsole.
function Write-Log([string]$Message) {
    Write-Host "[WeVerein] $Message"
}

# Wirft eine Ausnahme, wenn das Skript nicht mit administrativen Rechten laeuft.
function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Das Setup benoetigt administrative Rechte.'
    }
}

# Prueft, ob ein Pfad absolut ist, und liefert ihn unveraendert zurueck.
function Assert-AbsolutePath([string]$Value, [string]$Label) {
    if ([string]::IsNullOrWhiteSpace($Value) -or -not [System.IO.Path]::IsPathRooted($Value)) {
        throw "$Label muss als absoluter Pfad angegeben werden."
    }
    return [System.IO.Path]::GetFullPath($Value)
}

# Legt einen Ordner an und prueft, ob darin geschrieben werden kann.
function Initialize-WritableDirectory([string]$Path, [string]$Label) {
    $resolved = Assert-AbsolutePath $Path $Label
    New-Item -ItemType Directory -Force -Path $resolved | Out-Null
    $probe = Join-Path $resolved ('.weverein-write-test-' + [Guid]::NewGuid().ToString('N'))
    try {
        [System.IO.File]::WriteAllText($probe, 'test')
        Remove-Item -LiteralPath $probe -Force
    }
    catch {
        throw "$Label ist nicht beschreibbar: $resolved"
    }
    return $resolved
}

# Prueft, ob ein TCP-Port lokal noch frei ist.
function Test-PortFree([int]$Port) {
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $Port)
    try { $listener.Start(); return $true }
    catch { return $false }
    finally { try { $listener.Stop() } catch { } }
}

# Liest eine JSON-Datei als Objekt.
function Read-JsonFile([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Die Datei wurde nicht gefunden: $Path"
    }
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.UTF8Encoding]::new($false))
    return ($text | ConvertFrom-Json)
}

# Schreibt ein Objekt als JSON in UTF-8 ohne BOM.
function Write-JsonFile([string]$Path, $Object) {
    $text = ($Object | ConvertTo-Json -Depth 20) + "`n"
    [System.IO.File]::WriteAllText($Path, $text, [System.Text.UTF8Encoding]::new($false))
}

# Schreibt Text in UTF-8 ohne BOM und legt den Ordner bei Bedarf an.
function Write-TextFile([string]$Path, [string]$Text) {
    $directory = Split-Path -Parent $Path
    if ($directory) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
    [System.IO.File]::WriteAllText($Path, $Text, [System.Text.UTF8Encoding]::new($false))
}

# Liest einen Wert aus der Parameterdatei des Setups; fehlende Werte liefern den Vorgabewert.
function Get-ParameterValue($Parameters, [string]$Name, $Default = $null) {
    if ($null -eq $Parameters) { return $Default }
    $property = $Parameters.PSObject.Properties[$Name]
    if ($null -eq $property -or $null -eq $property.Value) { return $Default }
    if ($property.Value -is [string] -and [string]::IsNullOrWhiteSpace($property.Value)) { return $Default }
    return $property.Value
}

# Prueft die Kennwortrichtlinie der Anwendung (mindestens 12 Zeichen mit allen Zeichenklassen).
function Test-PasswordPolicy([string]$Password) {
    if ([string]::IsNullOrEmpty($Password) -or $Password.Length -lt 12) { return $false }
    if ($Password -cnotmatch '[A-Z]') { return $false }
    if ($Password -cnotmatch '[a-z]') { return $false }
    if ($Password -notmatch '[0-9]') { return $false }
    if ($Password -notmatch '[^A-Za-z0-9]') { return $false }
    return $true
}

# Prueft eine VAPID-Kontaktadresse auf absolute https:- oder mailto:-Angabe bis 500 Zeichen.
function Test-WebPushSubject([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value) -or $Value.Trim().Length -gt 500) { return $false }
    $uri = $null
    if (-not [System.Uri]::TryCreate($Value.Trim(), [System.UriKind]::Absolute, [ref]$uri)) { return $false }
    return $uri.Scheme -eq 'https' -or $uri.Scheme -eq 'mailto'
}

# Laedt eine PFX-Datei zur Pruefung und verlangt einen privaten Schluessel.
function Assert-CertificateFile([string]$Path, [string]$Password) {
    if ([string]::IsNullOrWhiteSpace($Path)) { throw 'Der Pfad zur PFX-Zertifikatsdatei darf nicht leer sein.' }
    if ([string]::IsNullOrEmpty($Password)) { throw 'Das Zertifikatskennwort darf nicht leer sein.' }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Die Zertifikatsdatei wurde nicht gefunden: $Path"
    }
    try {
        $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($Path, $Password)
        $hasPrivateKey = $certificate.HasPrivateKey
        $certificate.Dispose()
    }
    catch {
        throw "Das Zertifikat konnte nicht geladen werden: $($_.Exception.Message)"
    }
    if (-not $hasPrivateKey) { throw 'Das Zertifikat enthaelt keinen privaten Schluessel.' }
}

# Prueft und normalisiert den Dateinamen der SQLite-Datenbank.
function Resolve-DatabaseFileName([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { return $script:WeVereinDatabaseFileName }
    $name = $Value.Trim()
    $hasInvalidChars = $name.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -ge 0
    if ($hasInvalidChars -or [System.IO.Path]::GetFileName($name) -ne $name -or $name -in @('.', '..') -or $name -notmatch '\.db$') {
        throw "Ungueltiger Datenbankdateiname: $Value. Erwarten Sie einen Dateinamen mit der Endung .db ohne Pfadangabe."
    }
    return $name
}

# Liest den Dateinamen der SQLite-Datenbank aus einer Verbindungszeichenfolge.
function Get-DatabaseFileNameFromConnectionString([string]$ConnectionString) {
    if ([string]::IsNullOrWhiteSpace($ConnectionString)) { return $script:WeVereinDatabaseFileName }
    $match = [regex]::Match($ConnectionString, '(?i)(?:^|;)\s*Data\s+Source\s*=\s*(?:"([^"]+)"|([^;]+))')
    if (-not $match.Success) { return $script:WeVereinDatabaseFileName }
    $path = if ($match.Groups[1].Success) { $match.Groups[1].Value } else { $match.Groups[2].Value.Trim() }
    try { return Resolve-DatabaseFileName ([System.IO.Path]::GetFileName($path)) }
    catch { return $script:WeVereinDatabaseFileName }
}

# Prueft die bereitgestellten Installationsparameter und liefert normalisierte Werte zurueck.
function Assert-InstallParameters($Parameters, [bool]$SkipPortCheck = $false) {
    $installDirectory = Assert-AbsolutePath ([string](Get-ParameterValue $Parameters 'InstallDirectory')) 'Installationsordner'
    $dataDirectory = Assert-AbsolutePath ([string](Get-ParameterValue $Parameters 'DataDirectory')) 'Datenordner'
    $backupDirectory = Assert-AbsolutePath ([string](Get-ParameterValue $Parameters 'BackupDirectory' (Join-Path $dataDirectory 'backups'))) 'Sicherungsordner'
    $databaseFileName = Resolve-DatabaseFileName ([string](Get-ParameterValue $Parameters 'DatabaseFileName' ''))
    $installRoot = $installDirectory.TrimEnd('\') + '\'
    if (($dataDirectory.TrimEnd('\') + '\').StartsWith($installRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw 'Der Datenordner darf nicht innerhalb des Installationsordners liegen.'
    }
    $httpPort = [int](Get-ParameterValue $Parameters 'HttpPort' 0)
    if ($httpPort -lt 1 -or $httpPort -gt 65535) { throw 'Der HTTP-Port muss zwischen 1 und 65535 liegen.' }
    $httpsEnabled = [bool](Get-ParameterValue $Parameters 'HttpsEnabled' $false)
    $httpsPort = [int](Get-ParameterValue $Parameters 'HttpsPort' 8443)
    if ($httpsEnabled) {
        if ($httpsPort -lt 1 -or $httpsPort -gt 65535) { throw 'Der HTTPS-Port muss zwischen 1 und 65535 liegen.' }
        if ($httpsPort -eq $httpPort) { throw 'HTTP-Port und HTTPS-Port muessen verschieden sein.' }
        Assert-CertificateFile ([string](Get-ParameterValue $Parameters 'CertificatePath')) ([string](Get-ParameterValue $Parameters 'CertificatePassword'))
    }
    if (-not $SkipPortCheck) {
        if (-not (Test-PortFree $httpPort)) { throw "Der Port $httpPort ist bereits belegt." }
        if ($httpsEnabled -and -not (Test-PortFree $httpsPort)) { throw "Der Port $httpsPort ist bereits belegt." }
    }
    $backupSchedule = [int](Get-ParameterValue $Parameters 'BackupSchedule' 1440)
    if ($backupSchedule -lt 1 -or $backupSchedule -gt 525600) { throw 'Der Sicherungszyklus muss zwischen 1 und 525600 Minuten liegen.' }
    $backupRetention = [int](Get-ParameterValue $Parameters 'BackupRetentionPeriod' 30)
    if ($backupRetention -lt 1 -or $backupRetention -gt 36500) { throw 'Die Aufbewahrungsfrist muss zwischen 1 und 36500 Tagen liegen.' }
    $freeSpace = [long](Get-ParameterValue $Parameters 'BackupFreeSpaceWarningBytes' 104857600)
    if ($freeSpace -lt 0) { throw 'Die Freiraumschwelle darf nicht negativ sein.' }
    $worker = [int](Get-ParameterValue $Parameters 'BackupWorkerIntervalSeconds' 60)
    if ($worker -lt 5 -or $worker -gt 86400) { throw 'Der Prueftakt des Sicherungsdienstes muss zwischen 5 und 86400 Sekunden liegen.' }
    $notify = [string](Get-ParameterValue $Parameters 'BackupNotificationEmail' '')
    if ($notify -and $notify -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') {
        throw 'Die Benachrichtigungsadresse fuer Sicherungen ist keine gueltige E-Mail-Adresse.'
    }
    $organizationName = [string](Get-ParameterValue $Parameters 'OrganizationName' '')
    if ([string]::IsNullOrWhiteSpace($organizationName)) { throw 'Der Vereinsname darf nicht leer sein.' }
    $adminEmail = [string](Get-ParameterValue $Parameters 'AdministratorEmail' '')
    if ($adminEmail -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') {
        throw 'Die Administrator-E-Mail-Adresse ist ungueltig.'
    }
    $adminPassword = [string](Get-ParameterValue $Parameters 'AdministratorPassword' '')
    if (-not (Test-PasswordPolicy $adminPassword)) {
        throw 'Das Administratorkennwort erfuellt die Kennwortrichtlinie nicht.'
    }
    $webPushGenerateKeyPair = [bool](Get-ParameterValue $Parameters 'WebPushGenerateKeyPair' $false)
    $webPushSubject = if ($webPushGenerateKeyPair) { ([string](Get-ParameterValue $Parameters 'WebPushSubject' '')).Trim() } else { '' }
    if ($webPushGenerateKeyPair -and -not (Test-WebPushSubject $webPushSubject)) {
        throw 'Die Kontaktadresse fuer Web Push muss eine gueltige https:- oder mailto:-Adresse mit hoechstens 500 Zeichen sein.'
    }
    return @{
        InstallDirectory = $installDirectory
        DataDirectory = $dataDirectory
        BackupDirectory = $backupDirectory
        DatabaseFileName = $databaseFileName
        HttpPort = $httpPort
        HttpsEnabled = $httpsEnabled
        HttpsPort = $httpsPort
        BackupSchedule = $backupSchedule
        BackupRetentionPeriod = $backupRetention
        BackupFreeSpaceWarningBytes = $freeSpace
        BackupWorkerIntervalSeconds = $worker
        BackupNotificationEmail = $notify
        OrganizationName = $organizationName
        AdministratorEmail = $adminEmail
        AdministratorPassword = $adminPassword
        WebPushGenerateKeyPair = $webPushGenerateKeyPair
        WebPushSubject = $webPushSubject
    }
}

# Liefert den Pfad der Bereitstellungskonfiguration im Datenordner.
function Get-ConfigPath([string]$DataDirectory) {
    return (Join-Path $DataDirectory 'config\weverein.json')
}

# Liefert den Pfad der SQLite-Datenbank im Datenordner.
function Get-DatabasePath([string]$DataDirectory, [string]$DatabaseFileName = '') {
    $fileName = if ([string]::IsNullOrWhiteSpace($DatabaseFileName)) { $script:WeVereinDatabaseFileName } else { $DatabaseFileName }
    return (Join-Path $DataDirectory ('data\' + (Resolve-DatabaseFileName $fileName)))
}

# Liefert den Pfad der WeVerein-Anwendung im Installationsordner.
function Get-ExecutablePath([string]$InstallDirectory) {
    return (Join-Path $InstallDirectory 'WeVerein.Api.exe')
}

# Prueft, ob im Datenordner bereits eine ausgepraegte SQLite-Datenbank liegt.
function Test-ExistingDatabase([string]$DataDirectory, [string]$DatabaseFileName = '') {
    $path = Get-DatabasePath $DataDirectory $DatabaseFileName
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $false }
    $header = New-Object byte[] 16
    $stream = [System.IO.File]::Open($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        if ($stream.Length -lt 16) { return $false }
        $read = $stream.Read($header, 0, 16)
    }
    finally {
        $stream.Dispose()
    }
    if ($read -ne 16) { return $false }
    $expected = [System.Text.Encoding]::ASCII.GetBytes("SQLite format 3`0")
    for ($i = 0; $i -lt 16; $i++) {
        if ($header[$i] -ne $expected[$i]) { return $false }
    }
    return $true
}

# Extrahiert einen Port aus einer Kestrel-URL.
function Get-PortFromUrl([string]$Url) {
    if ([string]::IsNullOrWhiteSpace($Url)) { return $null }
    $normalized = $Url.Trim().Replace('://*:', '://localhost:').Replace('://+:', '://localhost:')
    $uri = $null
    if (-not [Uri]::TryCreate($normalized, [UriKind]::Absolute, [ref]$uri)) { return $null }
    return $uri.Port
}

# Erzeugt das Konfigurationsobjekt fuer weverein.json aus den Installationsparametern.
function New-DeploymentConfiguration($Values, [string]$Thumbprint = '') {
    $dataDirectory = $Values.DataDirectory
    $databasePath = Get-DatabasePath $dataDirectory ([string]$Values.DatabaseFileName)
    $httpsEnabled = $Values.HttpsEnabled -and -not [string]::IsNullOrWhiteSpace($Thumbprint)
    $httpEndpoint = [ordered]@{ Url = "http://0.0.0.0:$($Values.HttpPort)" }
    $endpoints = [ordered]@{ Http = $httpEndpoint }
    $deployment = [ordered]@{
        RedirectHttpToHttps = $httpsEnabled
        TrustForwardedHeaders = $false
        DataProtectionKeysPath = (Join-Path $dataDirectory 'keys')
    }
    if ($httpsEnabled) {
        $endpoints.Https = [ordered]@{ Url = "https://0.0.0.0:$($Values.HttpsPort)" }
        $deployment.TlsCertificate = [ordered]@{
            Store = 'My'
            Location = 'LocalMachine'
            Thumbprint = $Thumbprint
        }
    }
    $backup = [ordered]@{
        Enabled = [bool]$Values.BackupEnabled
        DatabaseReference = 'weverein'
        TargetPath = $Values.BackupDirectory
        Schedule = [int]$Values.BackupSchedule
        RetentionPeriod = [int]$Values.BackupRetentionPeriod
        FreeSpaceWarningBytes = [long]$Values.BackupFreeSpaceWarningBytes
        NotificationEmail = [string]$Values.BackupNotificationEmail
        NotifyOnSuccess = [bool]$Values.BackupNotifyOnSuccess
        WorkerIntervalSeconds = [int]$Values.BackupWorkerIntervalSeconds
    }
    return [ordered]@{
        ConnectionStrings = [ordered]@{ Database = "Data Source=$databasePath;Foreign Keys=True" }
        Database = [ordered]@{ ApplyMigrationsOnStartup = $true }
        Kestrel = [ordered]@{ Endpoints = $endpoints }
        Deployment = $deployment
        FileStorage = [ordered]@{ MaxFileSizeBytes = $script:WeVereinDefaultMaxFileSizeBytes }
        Backup = $backup
    }
}

# Setzt eine verschachtelte Eigenschaft in einem PSCustomObject und legt Zwischenobjekte an.
function Set-JsonProperty($Object, [string[]]$Path, $Value) {
    $current = $Object
    for ($index = 0; $index -lt $Path.Length - 1; $index++) {
        $name = $Path[$index]
        $property = $current.PSObject.Properties[$name]
        if ($null -eq $property -or $null -eq $property.Value) {
            $child = New-Object PSObject
            Add-Member -InputObject $current -MemberType NoteProperty -Name $name -Value $child -Force
            $current = $child
        }
        else {
            $current = $property.Value
        }
    }
    Add-Member -InputObject $current -MemberType NoteProperty -Name $Path[$Path.Length - 1] -Value $Value -Force
}

# Liest eine verschachtelte Eigenschaft aus einem PSCustomObject oder liefert den Vorgabewert.
function Get-JsonProperty($Object, [string[]]$Path, $Default = $null) {
    $current = $Object
    foreach ($name in $Path) {
        if ($null -eq $current) { return $Default }
        $property = $current.PSObject.Properties[$name]
        if ($null -eq $property) { return $Default }
        $current = $property.Value
    }
    if ($null -eq $current) { return $Default }
    return $current
}

# Aktualisiert die Zertifikats- und HTTPS-Angaben einer vorhandenen Konfiguration ohne fremde Abschnitte zu entfernen.
function Update-DeploymentCertificate([string]$ConfigPath, [string]$Thumbprint, [int]$HttpsPort) {
    $configuration = Read-JsonFile $ConfigPath
    $existingHttpPort = Get-PortFromUrl ([string](Get-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Http', 'Url') ''))
    if (-not $existingHttpPort) { $existingHttpPort = 8080 }
    if ($HttpsPort -lt 1 -or $HttpsPort -gt 65535) { $HttpsPort = 8443 }
    if ($HttpsPort -eq $existingHttpPort) { throw 'HTTP-Port und HTTPS-Port muessen verschieden sein.' }
    Set-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Http', 'Url') "http://0.0.0.0:$existingHttpPort"
    Set-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Https', 'Url') "https://0.0.0.0:$HttpsPort"
    Set-JsonProperty $configuration @('Deployment', 'RedirectHttpToHttps') $true
    Set-JsonProperty $configuration @('Deployment', 'TlsCertificate', 'Store') 'My'
    Set-JsonProperty $configuration @('Deployment', 'TlsCertificate', 'Location') 'LocalMachine'
    Set-JsonProperty $configuration @('Deployment', 'TlsCertificate', 'Thumbprint') $Thumbprint
    Write-JsonFile $ConfigPath $configuration
}

# Importiert ein PFX-Zertifikat in den Zertifikatsspeicher Lokaler Computer\Eigene Zertifikate und liefert den Fingerabdruck.
function Import-ServiceCertificate([string]$PfxPath, [string]$Password) {
    Assert-CertificateFile $PfxPath $Password
    $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
        $PfxPath, $Password,
        [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::MachineKeySet -bor
        [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::PersistKeySet -bor
        [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable)
    $thumbprint = $certificate.Thumbprint
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        [System.Security.Cryptography.X509Certificates.StoreName]::My,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine)
    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $existing = $store.Certificates.Find(
            [System.Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint, $thumbprint, $false)
        if ($existing.Count -eq 0) { $store.Add($certificate) }
    }
    finally {
        $store.Close()
        $certificate.Dispose()
    }
    return $thumbprint
}

# Liefert ein Zertifikat aus dem lokalen Computerspeicher oder null.
function Get-ServiceCertificate([string]$Thumbprint) {
    if ([string]::IsNullOrWhiteSpace($Thumbprint)) { return $null }
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        [System.Security.Cryptography.X509Certificates.StoreName]::My,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine)
    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
        $matches = $store.Certificates.Find(
            [System.Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint, $Thumbprint, $false)
        if ($matches.Count -eq 0) { return $null }
        return $matches[0]
    }
    finally {
        $store.Close()
    }
}

# Entfernt ein Zertifikat mit dem angegebenen Fingerabdruck aus dem lokalen Computerspeicher.
function Remove-ServiceCertificate([string]$Thumbprint) {
    if ([string]::IsNullOrWhiteSpace($Thumbprint)) { return }
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        [System.Security.Cryptography.X509Certificates.StoreName]::My,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine)
    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $matches = $store.Certificates.Find(
            [System.Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint, $Thumbprint, $false)
        foreach ($certificate in $matches) { $store.Remove($certificate) }
    }
    finally {
        $store.Close()
    }
}

# Loest den SID eines Dienstkontos auf, damit icacls unabhaengig von der Systemsprache arbeitet.
function Get-AccountSid([string]$Account) {
    try {
        $sid = ([System.Security.Principal.NTAccount]::new($Account)).Translate(
            [System.Security.Principal.SecurityIdentifier])
        return $sid.Value
    }
    catch {
        throw "Das Dienstkonto $Account konnte nicht aufgeloest werden."
    }
}

# Setzt NTFS-Rechte auf einen Ordner mit Vererbung fuer Administratoren, SYSTEM und das Dienstkonto.
# Fuer den Programmordner erhalten normale Benutzer zusaetzlich Lesen und Ausfuehren, damit
# der Inno-Setup-Deinstaller aus Apps & Features gestartet werden kann.
function Set-DirectoryAcl([string]$Path, [string]$ServiceAccount, [string]$ServiceRights, [switch]$AllowUsersRead) {
    $sid = Get-AccountSid $ServiceAccount
    $arguments = @(
        $Path, '/inheritance:r', '/grant:r',
        '*S-1-5-32-544:(OI)(CI)F',
        '*S-1-5-18:(OI)(CI)F',
        "*${sid}:(OI)(CI)$ServiceRights"
    )
    if ($AllowUsersRead) {
        $arguments += '*S-1-5-32-545:(OI)(CI)RX'
    }
    & icacls.exe @arguments | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Die NTFS-Rechte fuer $Path konnten nicht gesetzt werden." }
}

# Gewaehrt dem Dienstkonto Lesezugriff auf die Schluesseldatei eines Zertifikats.
function Grant-CertificateKeyAccess([string]$Thumbprint, [string]$ServiceAccount) {
    $certificate = Get-ServiceCertificate $Thumbprint
    if ($null -eq $certificate) { throw 'Das Zertifikat wurde im Speicher nicht gefunden.' }
    try {
        $keyPath = $null
        $privateKey = $certificate.PrivateKey
        if ($privateKey -is [System.Security.Cryptography.RSACryptoServiceProvider]) {
            $name = $privateKey.CspKeyContainerInfo.UniqueKeyContainerName
            $candidate = Join-Path "$env:ProgramData\Microsoft\Crypto\RSA\MachineKeys" $name
            if (Test-Path -LiteralPath $candidate) { $keyPath = $candidate }
        }
        if (-not $keyPath) {
            try {
                $rsa = [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($certificate)
                if ($null -ne $rsa) {
                    $name = $null
                    if ($rsa -is [System.Security.Cryptography.RSACng]) { $name = $rsa.Key.UniqueName }
                    elseif ($rsa.PSObject.Properties['Key'] -and $null -ne $rsa.Key) { $name = $rsa.Key.UniqueName }
                    if ($name) {
                        foreach ($directory in @("$env:ProgramData\Microsoft\Crypto\Keys", "$env:ProgramData\Microsoft\Crypto\RSA\MachineKeys")) {
                            $candidate = Join-Path $directory $name
                            if (Test-Path -LiteralPath $candidate) { $keyPath = $candidate; break }
                        }
                    }
                }
            }
            catch { }
        }
        if (-not $keyPath -or -not (Test-Path -LiteralPath $keyPath)) {
            throw 'Die Schluesseldatei des Zertifikats konnte nicht gefunden werden.'
        }
        $sid = Get-AccountSid $ServiceAccount
        & icacls.exe $keyPath /grant "*${sid}:(R)" | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw 'Die Rechte fuer den privaten Zertifikatsschluessel konnten nicht gesetzt werden.'
        }
    }
    finally {
        $certificate.Dispose()
    }
}

# Liefert die vorhandenen WeVerein-Firewallregeln der Regelgruppe.
function Get-WeVereinFirewallRules {
    return @(Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object { $_.Group -eq $script:WeVereinFirewallGroup })
}

# Entfernt alle von WeVerein angelegten Firewallregeln.
function Remove-WeVereinFirewallRules {
    foreach ($rule in (Get-WeVereinFirewallRules)) {
        $rule | Remove-NetFirewallRule -ErrorAction SilentlyContinue
    }
}

# Liefert die zu setzenden Firewallregeln fuer HTTP und optional HTTPS.
function Get-FirewallRuleDefinitions([string]$ExecutablePath, [int]$HttpPort, [int]$HttpsPort = 0) {
    $definitions = @()
    if ($HttpPort -ge 1) {
        $definitions += [pscustomobject]@{
            Name = $script:WeVereinHttpFirewallRuleName
            DisplayName = "WeVerein HTTP (TCP $HttpPort)"
            Port = $HttpPort
        }
    }
    if ($HttpsPort -ge 1) {
        $definitions += [pscustomobject]@{
            Name = $script:WeVereinFirewallRuleName
            DisplayName = "WeVerein HTTPS (TCP $HttpsPort)"
            Port = $HttpsPort
        }
    }
    return $definitions
}

# Legt die eingehenden Firewallregeln fuer HTTP und optional HTTPS im privaten Profil an und entfernt vorher alte WeVerein-Regeln.
function Set-WeVereinFirewallRules([string]$ExecutablePath, [int]$HttpPort, [int]$HttpsPort = 0) {
    Remove-WeVereinFirewallRules
    $definitions = @(Get-FirewallRuleDefinitions $ExecutablePath $HttpPort $HttpsPort)
    if ($definitions.Count -eq 0) { return }
    foreach ($definition in $definitions) {
        New-NetFirewallRule -Name $definition.Name `
            -DisplayName $definition.DisplayName `
            -Group $script:WeVereinFirewallGroup `
            -Direction Inbound -Action Allow -Protocol TCP -LocalPort $definition.Port `
            -Profile Private -Program $ExecutablePath -Enabled True | Out-Null
    }
    $publicProfiles = @(Get-NetConnectionProfile -ErrorAction SilentlyContinue | Where-Object {
        $_.NetworkCategory -eq 'Public' -and $_.IPv4Connectivity -ne 'Disconnected'
    })
    if ($publicProfiles.Count -gt 0) {
        Write-Log 'Hinweis: Das aktive Netzwerkprofil ist oeffentlich. Die Firewallregeln gelten nur im privaten Profil.'
    }
}

# Gleicht die Firewallregeln mit den HTTP- und HTTPS-Endpunkten der Konfigurationsdatei ab.
function Update-FirewallFromConfiguration([string]$ConfigPath, [string]$ExecutablePath) {
    $configuration = Read-JsonFile $ConfigPath
    $httpUrl = [string](Get-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Http', 'Url') '')
    $httpsUrl = [string](Get-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Https', 'Url') '')
    $httpPort = Get-PortFromUrl $httpUrl
    $httpsPort = Get-PortFromUrl $httpsUrl
    if ($httpPort -or $httpsPort) { Set-WeVereinFirewallRules $ExecutablePath ([int]$httpPort) ([int]$httpsPort) }
    else { Remove-WeVereinFirewallRules }
    return [pscustomobject]@{ HttpPort = $httpPort; HttpsPort = $httpsPort }
}

# Prueft, ob der Windows-Dienst WeVerein eingerichtet ist.
function Test-ServiceExists {
    return $null -ne (Get-Service -Name $script:WeVereinServiceName -ErrorAction SilentlyContinue)
}

# Stoppt den Dienst und wartet auf den Status Stopped.
function Stop-WeVereinService {
    if (-not (Test-ServiceExists)) { return }
    $service = Get-Service -Name $script:WeVereinServiceName
    if ($service.Status -eq 'Stopped') { return }
    Write-Log 'Dienst wird gestoppt.'
    & sc.exe stop $script:WeVereinServiceName | Out-Null
    # 1061/1062: Dienst befindet sich bereits im Stoppvorgang oder ist nicht aktiv.
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1061 -and $LASTEXITCODE -ne 1062) {
        throw "Der Dienst konnte nicht gestoppt werden (Exit-Code $LASTEXITCODE)."
    }
    $deadline = (Get-Date).AddSeconds(60)
    while ($true) {
        $current = Get-Service -Name $script:WeVereinServiceName -ErrorAction SilentlyContinue
        if ($null -eq $current -or $current.Status -eq 'Stopped') { return }
        if ((Get-Date) -ge $deadline) { throw 'Der Dienst konnte nicht innerhalb von 60 Sekunden gestoppt werden.' }
        Start-Sleep -Milliseconds 500
    }
}

# Startet den Dienst und wartet auf den Status Running.
function Start-WeVereinService {
    Write-Log 'Dienst wird gestartet.'
    Start-Service -Name $script:WeVereinServiceName -ErrorAction Stop
    $deadline = (Get-Date).AddSeconds(60)
    while ($true) {
        $service = Get-Service -Name $script:WeVereinServiceName -ErrorAction SilentlyContinue
        if ($null -eq $service) { throw 'Der Dienst ist nach dem Start nicht mehr vorhanden.' }
        if ($service.Status -eq 'Running') { return }
        if ((Get-Date) -ge $deadline) { throw "Der Dienst konnte nicht gestartet werden (Status: $($service.Status))." }
        Start-Sleep -Milliseconds 500
    }
}

# Liefert die Kommandozeile des Dienstes mit quotierten Pfaden.
function Get-ServiceBinaryPath([string]$InstallDirectory, [string]$ConfigPath) {
    $exePath = Get-ExecutablePath $InstallDirectory
    return '"' + $exePath + '" --Deployment:ConfigFile "' + $ConfigPath + '"'
}

# Erstellt den Windows-Dienst mit virtuellem Dienstkonto, automatischem Start und Wiederholungsregel.
function New-WeVereinService([string]$InstallDirectory, [string]$ConfigPath) {
    $exePath = Get-ExecutablePath $InstallDirectory
    if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
        throw "Die Anwendung wurde nicht gefunden: $exePath"
    }
    $serviceAccount = "NT SERVICE\$($script:WeVereinServiceName)"
    $binPath = Get-ServiceBinaryPath $InstallDirectory $ConfigPath
    # New-Service uebergibt den BinaryPath unveraendert an CreateService. Bei sc.exe
    # zerlegt PowerShell 5.1 die eingebetteten Anfuehrungszeichen, wodurch Pfade mit
    # Leerzeichen (z. B. Program Files) nicht mehr als ein Argument ankommen.
    try {
        New-Service -Name $script:WeVereinServiceName -BinaryPathName $binPath `
            -StartupType Automatic -DisplayName $script:WeVereinServiceName -Description 'WeVerein Vereinsverwaltung' `
            -ErrorAction Stop | Out-Null
    }
    catch {
        throw "Der Windows-Dienst konnte nicht erstellt werden: $($_.Exception.Message)"
    }
    & sc.exe config $script:WeVereinServiceName obj= $serviceAccount | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Das Dienstkonto konnte nicht gesetzt werden.' }
    & sc.exe failure $script:WeVereinServiceName reset= 86400 actions= restart/60000/restart/120000/restart/240000 | Out-Null
}

# Entfernt den Windows-Dienst und wartet, bis er nicht mehr existiert.
function Remove-WeVereinService {
    if (-not (Test-ServiceExists)) { return }
    try { Stop-WeVereinService } catch { Write-Log "Warnung: $($_.Exception.Message)" }
    if (Test-ServiceExists) {
        # Bleibt der Dienst trotz Stop-Versuch aktiv, den Dienstprozess beenden, damit
        # die Loeschung nicht dauerhaft als "zur Loeschung markiert" haengen bleibt.
        $serviceInfo = Get-CimInstance -ClassName Win32_Service -Filter "Name='$($script:WeVereinServiceName)'" -ErrorAction SilentlyContinue
        if ($null -ne $serviceInfo -and $serviceInfo.ProcessId -gt 0) {
            try { Stop-Process -Id $serviceInfo.ProcessId -Force -ErrorAction Stop }
            catch { Write-Log "Warnung: $($_.Exception.Message)" }
        }
    }
    & sc.exe delete $script:WeVereinServiceName | Out-Null
    $deleteExitCode = $LASTEXITCODE
    # 1072: Dienst ist bereits zur Loeschung markiert; der Eintrag verschwindet, sobald der Prozess endet.
    if ($deleteExitCode -ne 0 -and $deleteExitCode -ne 1072) {
        throw "Der Windows-Dienst konnte nicht entfernt werden (Exit-Code $deleteExitCode)."
    }
    $deadline = (Get-Date).AddSeconds(30)
    while (Test-ServiceExists) {
        if ((Get-Date) -ge $deadline) { throw 'Der Windows-Dienst wurde nicht rechtzeitig entfernt.' }
        Start-Sleep -Milliseconds 500
    }
}

# Liefert die voruebergehenden Bootstrap-Angaben fuer den ersten Dienststart.
function Get-WeVereinBootstrapEnvironment($Values) {
    $environment = @(
        "Bootstrap__OrganizationName=$($Values.OrganizationName)",
        "Bootstrap__AdministratorEmail=$($Values.AdministratorEmail)",
        "Bootstrap__AdministratorPassword=$($Values.AdministratorPassword)"
    )
    if ($Values.WebPushGenerateKeyPair) {
        $environment += 'Bootstrap__WebPushGenerateKeyPair=true'
        $environment += "Bootstrap__WebPushSubject=$($Values.WebPushSubject)"
    }
    return $environment
}

# Hinterlegt die Bootstrap-Zugangsdaten voruebergehend in der Dienstumgebung.
function Set-WeVereinBootstrapEnvironment($Values) {
    New-ItemProperty -Path $script:WeVereinServiceRegistryPath -Name 'Environment' -PropertyType MultiString -Value (Get-WeVereinBootstrapEnvironment $Values) -Force | Out-Null
}

# Entfernt die Bootstrap-Zugangsdaten aus der Dienstumgebung.
function Remove-WeVereinBootstrapEnvironment {
    Remove-ItemProperty -Path $script:WeVereinServiceRegistryPath -Name 'Environment' -ErrorAction SilentlyContinue
}

# Registriert die Ereignisprotokollquelle WeVerein fuer Dienstereignisse und Startfehler.
function Register-WeVereinEventLogSource {
    $sourceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\$($script:WeVereinServiceName)"
    if (Test-Path -LiteralPath $sourceKey) { return }
    New-Item -Path $sourceKey -Force | Out-Null
    New-ItemProperty -Path $sourceKey -Name 'EventMessageFile' `
        -Value (Join-Path $env:SystemRoot 'System32\EventCreate.exe') -PropertyType ExpandString -Force | Out-Null
    New-ItemProperty -Path $sourceKey -Name 'TypesSupported' -Value 7 -PropertyType DWord -Force | Out-Null
}

# Entfernt die vom Installer angelegte Ereignisprotokollquelle, falls vorhanden.
function Unregister-WeVereinEventLogSource {
    $sourceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\$($script:WeVereinServiceName)"
    if (Test-Path -LiteralPath $sourceKey) {
        Remove-Item -Path $sourceKey -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# Der TLS-Thread besitzt keinen PowerShell-Runspace. Der .NET-Callback prueft nur das konfigurierte Zertifikat.
function New-LocalCertificateValidator([string]$Thumbprint) {
    if ([string]::IsNullOrWhiteSpace($Thumbprint)) { throw 'Der TLS-Fingerabdruck fehlt in der Konfiguration.' }
    if (-not ('WeVereinSetupTls' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Net.Security;
/// <summary>Bindet die lokale Setup-Pruefung an das Zertifikat des Dienstes.</summary>
public static class WeVereinSetupTls {
    /// <summary>Prueft den Fingerabdruck auch bei abweichendem DNS-Namen auf der Loopback-Adresse.</summary>
    public static RemoteCertificateValidationCallback ForCertificate(string expected) {
        return (sender, certificate, chain, errors) => certificate != null &&
            string.Equals(certificate.GetCertHashString(), expected, StringComparison.OrdinalIgnoreCase);
    }
}
'@
    }
    return [WeVereinSetupTls]::ForCertificate($Thumbprint)
}

# Sendet eine direkte lokale Anfrage ohne Proxy oder Umleitung. Die TLS-Pruefung gilt nur fuer diese Anfrage.
function Invoke-LocalSetupRequest([uri]$Uri, [string]$Thumbprint, [string]$Body, [Net.CookieContainer]$Cookies, [int]$TimeoutSec = 30) {
    if ($Uri.Host -ne '127.0.0.1') { throw 'Setup-Pruefungen sind nur auf 127.0.0.1 erlaubt.' }
    $request = [Net.HttpWebRequest]::CreateHttp($Uri)
    $request.Proxy = $null
    $request.AllowAutoRedirect = $false
    $request.KeepAlive = $false
    $request.Timeout = $request.ReadWriteTimeout = $TimeoutSec * 1000
    if ($Cookies) { $request.CookieContainer = $Cookies }
    if ($Uri.Scheme -eq 'https') {
        $request.ServerCertificateValidationCallback = New-LocalCertificateValidator $Thumbprint
    }
    if ($Body) {
        $request.Method = 'POST'
        $request.ContentType = 'application/json; charset=utf-8'
        $bytes = [Text.Encoding]::UTF8.GetBytes($Body)
        $request.ContentLength = $bytes.Length
        $stream = $request.GetRequestStream()
        try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
    }
    $response = $request.GetResponse()
    try {
        $status = [int]$response.StatusCode
        if ($status -ne 200 -and !($Body -and $status -eq 204)) { throw "Unerwarteter HTTP-Status $status." }
        $reader = [IO.StreamReader]::new($response.GetResponseStream())
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $response.Dispose() }
}

# Ermittelt die lokale Basisadresse aus der Konfiguration.
function Get-LocalBaseUrlFromConfiguration([string]$ConfigPath) {
    $configuration = Read-JsonFile $ConfigPath
    $httpsUrl = [string](Get-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Https', 'Url') '')
    $httpsPort = Get-PortFromUrl $httpsUrl
    if ($httpsPort) { return "https://127.0.0.1:$httpsPort" }
    $httpUrl = [string](Get-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Http', 'Url') '')
    $httpPort = Get-PortFromUrl $httpUrl
    if (-not $httpPort) { throw 'In der Konfiguration ist kein HTTP- oder HTTPS-Endpunkt angegeben.' }
    return "http://127.0.0.1:$httpPort"
}

# Wartet, bis der Bereitschafts-Endpunkt der Anwendung erfolgreich antwortet.
function Wait-HealthReady([string]$ConfigPath, [int]$TimeoutSeconds = 120) {
    $baseUrl = Get-LocalBaseUrlFromConfiguration $ConfigPath
    $thumbprint = [string](Get-JsonProperty (Read-JsonFile $ConfigPath) @('Deployment', 'TlsCertificate', 'Thumbprint') '')
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $lastError = ''
    while ((Get-Date) -lt $deadline) {
        try {
            Invoke-LocalSetupRequest -Uri "$baseUrl/api/health/ready" -Thumbprint $thumbprint -TimeoutSec 10 | Out-Null
            return $baseUrl
        }
        catch { $lastError = $_.Exception.GetBaseException().Message }
        Start-Sleep -Seconds 2
    }
    throw "Die Anwendung ist nicht rechtzeitig bereit geworden. Letzter Fehler: $lastError"
}

# Meldet sich mit den Administratorzugangsdaten an und prueft den Erfolg.
function Test-LocalLogin([string]$BaseUrl, [string]$Email, [string]$Password, [string]$Thumbprint, [Net.CookieContainer]$Cookies) {
    $body = @{ email = $Email; password = $Password; rememberMe = $false } | ConvertTo-Json
    try {
        Invoke-LocalSetupRequest -Body $body -Uri "$BaseUrl/api/auth/login" -Thumbprint $Thumbprint -Cookies $Cookies | Out-Null
    }
    catch {
        throw "Die Anmeldung mit dem Administratorkonto ist fehlgeschlagen: $($_.Exception.Message)"
    }
}

# Prueft nach der Ersteinrichtung, dass die erzeugten Web-Push-Schluessel gespeichert und verwendbar sind.
function Test-LocalWebPushSettings([string]$BaseUrl, [string]$Email, [string]$Password, [string]$Subject, [string]$Thumbprint) {
    try {
        $cookies = [Net.CookieContainer]::new()
        Test-LocalLogin $BaseUrl $Email $Password $Thumbprint $cookies
        $settings = Invoke-LocalSetupRequest -Cookies $cookies -Thumbprint $Thumbprint `
            -Uri "$BaseUrl/api/organization/web-push-settings" | ConvertFrom-Json
        if (-not $settings.isConfigured -or -not $settings.hasPrivateKey -or $settings.usesFallback -or $settings.subject -ne $Subject) {
            throw 'Die Web-Push-Einstellungen sind nach der Einrichtung nicht vollstaendig konfiguriert.'
        }
    }
    catch {
        throw "Die Pruefung der Web-Push-Einrichtung ist fehlgeschlagen: $($_.Exception.Message)"
    }
}

# Wartet, bis der Hintergrunddienst die erste Sicherung erstellt hat.
function Wait-BackupArtifact([string]$BackupDirectory, [int]$TimeoutSeconds = 60) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $BackupDirectory) {
            $backups = @(Get-ChildItem -LiteralPath $BackupDirectory -Filter 'weverein-*.zip' -File -ErrorAction SilentlyContinue)
            if ($backups.Count -gt 0) { return $backups[0].FullName }
        }
        Start-Sleep -Seconds 2
    }
    throw "Im Sicherungsordner wurde innerhalb von $TimeoutSeconds Sekunden keine Sicherung erstellt."
}

# Kopiert die SQLite-Datenbank samt WAL- und SHM-Dateien in einen Zielordner.
function Copy-DatabaseFiles([string]$SourceDirectory, [string]$DestinationDirectory, [string]$DatabaseFileName = '', [string]$DestinationFileName = '') {
    $sourceName = Resolve-DatabaseFileName $DatabaseFileName
    if (-not $DestinationFileName) { $DestinationFileName = $sourceName }
    foreach ($suffix in @('', '-wal', '-shm')) {
        $source = Join-Path $SourceDirectory ($sourceName + $suffix)
        if (Test-Path -LiteralPath $source) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $DestinationDirectory ($DestinationFileName + $suffix)) -Force
        }
    }
}

# Liest die in der Registry hinterlegten Installationsangaben.
function Get-InstallRegistryValues {
    if (-not (Test-Path -LiteralPath $script:WeVereinRegistryPath)) { return $null }
    return Get-ItemProperty -Path $script:WeVereinRegistryPath
}

# Schreibt die Installationsangaben in die Registry.
function Set-InstallRegistryValues($Values, [string]$Thumbprint, [string[]]$ImportedCertificates, [string]$Version) {
    New-Item -Path $script:WeVereinRegistryPath -Force | Out-Null
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'InstallDirectory' -Value ([string]$Values.InstallDirectory)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'DataDirectory' -Value ([string]$Values.DataDirectory)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'BackupDirectory' -Value ([string]$Values.BackupDirectory)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'DatabaseFileName' -Value ([string]$Values.DatabaseFileName)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'HttpPort' -Value ([string]$Values.HttpPort)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'HttpsEnabled' -Value $(if ($Values.HttpsEnabled) { 'true' } else { 'false' })
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'HttpsPort' -Value ([string]$Values.HttpsPort)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'CertificateThumbprint' -Value ([string]$Thumbprint)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'ImportedCertificates' -Type MultiString -Value @($ImportedCertificates)
    Set-ItemProperty -Path $script:WeVereinRegistryPath -Name 'Version' -Value ([string]$Version)
}

# Entfernt die Registryangaben der WeVerein-Installation.
function Remove-InstallRegistryValues {
    if (Test-Path -LiteralPath $script:WeVereinRegistryPath) {
        Remove-Item -Path $script:WeVereinRegistryPath -Recurse -Force
    }
}

# Fuellt ein Config-Objekt mit den Installationswerten inklusive der optionalen Sicherungswerte.
function Complete-InstallValues($Parameters) {
    $values = Assert-InstallParameters $Parameters
    $values.BackupEnabled = [bool](Get-ParameterValue $Parameters 'BackupEnabled' $true)
    $values.BackupNotifyOnSuccess = [bool](Get-ParameterValue $Parameters 'BackupNotifyOnSuccess' $false)
    $values.Version = [string](Get-ParameterValue $Parameters 'Version' '')
    return $values
}

# Richtet die Verzeichnisse, NTFS-Rechte und Konfiguration des Dienstes ein.
function Set-ServiceDirectoriesAndAcls($Values, [string]$ConfigPath) {
    $serviceAccount = "NT SERVICE\$($script:WeVereinServiceName)"
    foreach ($sub in @('data', 'config', 'keys')) {
        $path = Join-Path $Values.DataDirectory $sub
        New-Item -ItemType Directory -Force -Path $path | Out-Null
    }
    New-Item -ItemType Directory -Force -Path $Values.BackupDirectory | Out-Null
    Set-DirectoryAcl $Values.InstallDirectory $serviceAccount 'RX' -AllowUsersRead
    Set-DirectoryAcl $Values.DataDirectory $serviceAccount 'M'
    Set-DirectoryAcl (Join-Path $Values.DataDirectory 'data') $serviceAccount 'M'
    Set-DirectoryAcl (Join-Path $Values.DataDirectory 'config') $serviceAccount 'R'
    Set-DirectoryAcl (Join-Path $Values.DataDirectory 'keys') $serviceAccount 'M'
    Set-DirectoryAcl $Values.BackupDirectory $serviceAccount 'M'
    $configDirectory = Split-Path -Parent $ConfigPath
    Set-DirectoryAcl $configDirectory $serviceAccount 'R'
    $sid = Get-AccountSid $serviceAccount
    & icacls.exe $ConfigPath /inheritance:r /grant:r '*S-1-5-32-544:F' '*S-1-5-18:F' "*${sid}:R" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Die NTFS-Rechte fuer die Konfigurationsdatei konnten nicht gesetzt werden.' }
}

# Prueft eine bestehende Installation und liefert ihre gespeicherten Angaben.
function Assert-ExistingInstall {
    $registry = Get-InstallRegistryValues
    if ($null -eq $registry) { throw 'Es wurde keine Windows-Dienst-Installation gefunden.' }
    $dataDirectory = [string]$registry.DataDirectory
    $configPath = Get-ConfigPath $dataDirectory
    if (-not (Test-Path -LiteralPath $configPath)) {
        throw "Die Bereitstellungskonfiguration wurde nicht gefunden: $configPath"
    }
    return @{ Registry = $registry; DataDirectory = $dataDirectory; ConfigPath = $configPath }
}

# Richtet eine frische Installation ein und rollt bei einem Fehler die Systemaenderungen zurueck.
function Install-WeVereinService($Parameters) {
    Assert-Administrator
    if (Test-ServiceExists -or (Test-Path -LiteralPath $script:WeVereinRegistryPath)) {
        throw 'WeVerein ist bereits als Windows-Dienst installiert. Bitte das Setup fuer ein Upgrade verwenden.'
    }
    $values = Complete-InstallValues $Parameters
    $values.HttpsEnabled = [bool](Get-ParameterValue $Parameters 'HttpsEnabled' $false)
    $configPath = Get-ConfigPath $values.DataDirectory
    $backupParent = Split-Path -Parent $values.BackupDirectory
    if ($backupParent -and [System.IO.Path]::GetPathRoot($values.DataDirectory) -ieq [System.IO.Path]::GetPathRoot($values.BackupDirectory)) {
        Write-Log 'Hinweis: Datenbank und Sicherung liegen auf demselben Laufwerk.'
    }
    $values.DataDirectory = Initialize-WritableDirectory $values.DataDirectory 'Datenordner'
    $values.BackupDirectory = Initialize-WritableDirectory $values.BackupDirectory 'Sicherungsordner'
    foreach ($sub in @('data', 'config', 'keys')) {
        New-Item -ItemType Directory -Force -Path (Join-Path $values.DataDirectory $sub) | Out-Null
    }
    $existingDatabase = Test-ExistingDatabase $values.DataDirectory $values.DatabaseFileName
    if (-not $values.HttpsEnabled) {
        Write-Log 'Hinweis: HTTP ist im lokalen Netz ohne Verschluesselung erreichbar; Zugangsdaten werden unverschluesselt uebertragen.'
    }
    $importedThumbprint = ''
    $configCreated = $false
    try {
        if ($values.HttpsEnabled) {
            $importedThumbprint = Import-ServiceCertificate ([string]$Parameters.CertificatePath) ([string]$Parameters.CertificatePassword)
            Write-Log 'TLS-Zertifikat wurde in den Zertifikatsspeicher importiert.'
        }
        $configuration = New-DeploymentConfiguration $values $importedThumbprint
        Write-JsonFile $configPath $configuration
        $configCreated = $true
        $serviceAccount = "NT SERVICE\$($script:WeVereinServiceName)"
        New-WeVereinService $values.InstallDirectory $configPath
        Register-WeVereinEventLogSource
        Set-ServiceDirectoriesAndAcls $values $configPath
        if ($importedThumbprint) { Grant-CertificateKeyAccess $importedThumbprint $serviceAccount }
        Update-FirewallFromConfiguration $configPath (Get-ExecutablePath $values.InstallDirectory) | Out-Null
        if (-not $existingDatabase) {
            Set-WeVereinBootstrapEnvironment $values
        }
        Start-WeVereinService
        $baseUrl = Wait-HealthReady $configPath 120
        if ($existingDatabase) {
            Write-Log 'Vorhandene Datenbank wird verwendet; Ersteinrichtung und Anmeldepruefung werden uebersprungen.'
        }
        else {
            Test-LocalLogin $baseUrl $values.AdministratorEmail $values.AdministratorPassword $importedThumbprint
            Remove-WeVereinBootstrapEnvironment
            Stop-WeVereinService
            Start-WeVereinService
            $baseUrl = Wait-HealthReady $configPath 120
            if ($values.WebPushGenerateKeyPair) {
                Test-LocalWebPushSettings $baseUrl $values.AdministratorEmail $values.AdministratorPassword $values.WebPushSubject $importedThumbprint
            }
        }
        if ($values.BackupEnabled) {
            $artifact = Wait-BackupArtifact $values.BackupDirectory 60
            Write-Log "Erste Sicherung erstellt: $artifact"
        }
        Set-InstallRegistryValues $values $importedThumbprint @($importedThumbprint) $values.Version
        Write-Log "WeVerein ist eingerichtet. Adresse: $baseUrl"
        Write-Log "Installationsordner: $($values.InstallDirectory)"
        Write-Log "Datenordner: $($values.DataDirectory)"
        Write-Log "Sicherungsordner: $($values.BackupDirectory)"
        Write-Log "Konfiguration: $configPath"
        if ($values.WebPushGenerateKeyPair) { Write-Log 'Web Push ist mit einem erzeugten VAPID-Schluesselpaar eingerichtet.' }
        else { Write-Log 'Web Push ist nicht eingerichtet.' }
    }
    catch {
        $failure = $_.Exception.Message
        Write-Log "Installation fehlgeschlagen: $failure"
        try { Remove-WeVereinBootstrapEnvironment } catch { }
        try { Remove-WeVereinService } catch { Write-Log "Warnung: $($_.Exception.Message)" }
        try { Unregister-WeVereinEventLogSource } catch { }
        try { Remove-WeVereinFirewallRules } catch { }
        if ($importedThumbprint) { try { Remove-ServiceCertificate $importedThumbprint } catch { } }
        if ($configCreated) { try { Remove-Item -LiteralPath $configPath -Force -ErrorAction SilentlyContinue } catch { } }
        try { Remove-InstallRegistryValues } catch { }
        throw
    }
}

# Sichert vor einem Upgrade Dienstzustand, Programmdateien, Datenbank und Konfiguration.
function Prepare-WeVereinUpgrade($Parameters) {
    Assert-Administrator
    $existing = Assert-ExistingInstall
    $registry = $existing.Registry
    $dataDirectory = $existing.DataDirectory
    $configPath = $existing.ConfigPath
    $configuration = Read-JsonFile $configPath
    $backupDirectory = [string]$registry.BackupDirectory
    if ([string]::IsNullOrWhiteSpace($backupDirectory)) {
        $backupDirectory = [string](Get-JsonProperty $configuration @('Backup', 'TargetPath') (Join-Path $dataDirectory 'backups'))
    }
    New-Item -ItemType Directory -Force -Path $backupDirectory | Out-Null
    $databaseFileName = Get-DatabaseFileNameFromConnectionString ([string](Get-JsonProperty $configuration @('ConnectionStrings', 'Database') ''))
    $timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $backupPath = Join-Path $backupDirectory "vor-update-$timestamp"
    $counter = 1
    while (Test-Path -LiteralPath $backupPath) {
        $backupPath = Join-Path $backupDirectory "vor-update-$timestamp-$counter"
        $counter++
    }
    $rollbackProgram = Join-Path ([System.IO.Path]::GetTempPath()) ('WeVerein-Rollback-' + [Guid]::NewGuid().ToString('N'))
    $statePath = Join-Path (Split-Path -Parent $configPath) 'upgrade-state.json'
    $wasRunning = $false
    try {
        $service = Get-Service -Name $script:WeVereinServiceName -ErrorAction SilentlyContinue
        if ($null -ne $service) { $wasRunning = $service.Status -ne 'Stopped' }
        Stop-WeVereinService
        New-Item -ItemType Directory -Force -Path $backupPath | Out-Null
        Copy-Item -LiteralPath $configPath -Destination (Join-Path $backupPath 'weverein.json') -Force
        Copy-DatabaseFiles (Join-Path $dataDirectory 'data') $backupPath $databaseFileName
        $installDirectory = [string]$registry.InstallDirectory
        New-Item -ItemType Directory -Force -Path $rollbackProgram | Out-Null
        Copy-Item -Path (Join-Path $installDirectory '*') -Destination $rollbackProgram -Recurse -Force
        $state = [ordered]@{
            BackupPath = $backupPath
            BackupDirectory = $backupDirectory
            RollbackProgramDirectory = $rollbackProgram
            InstallDirectory = $installDirectory
            DataDirectory = $dataDirectory
            DatabaseFileName = $databaseFileName
            ConfigPath = $configPath
            WasRunning = $wasRunning
            CreatedAt = (Get-Date).ToString('o')
        }
        Write-JsonFile $statePath $state
        Write-Log "Sicherung vor dem Upgrade: $backupPath"
    }
    catch {
        if (Test-Path -LiteralPath $rollbackProgram) { Remove-Item -LiteralPath $rollbackProgram -Recurse -Force -ErrorAction SilentlyContinue }
        if ($wasRunning -and (Test-ServiceExists)) { try { Start-WeVereinService } catch { } }
        throw
    }
}

# Stellt Programmdateien, Konfiguration und Datenbank aus einem Upgrade-Zustand wieder her.
function Restore-WeVereinUpgradeState($State, $Parameters) {
    $installDirectory = [string]$State.InstallDirectory
    $dataDirectory = [string]$State.DataDirectory
    $configPath = [string]$State.ConfigPath
    $backupPath = [string]$State.BackupPath
    Stop-WeVereinService
    if (Test-Path -LiteralPath (Join-Path $backupPath 'weverein.json')) {
        Copy-Item -LiteralPath (Join-Path $backupPath 'weverein.json') -Destination $configPath -Force
    }
    $databaseFileName = [string](Get-ParameterValue $State 'DatabaseFileName' '')
    if (-not $databaseFileName) {
        $databaseFileName = Get-DatabaseFileNameFromConnectionString ([string](Get-JsonProperty (Read-JsonFile $configPath) @('ConnectionStrings', 'Database') ''))
    }
    else {
        $databaseFileName = Resolve-DatabaseFileName $databaseFileName
    }
    $dataSubDirectory = Join-Path $dataDirectory 'data'
    foreach ($suffix in @('', '-wal', '-shm')) {
        $databaseFile = Join-Path $dataSubDirectory ($databaseFileName + $suffix)
        Remove-Item -LiteralPath $databaseFile -Force -ErrorAction SilentlyContinue
    }
    Copy-DatabaseFiles $backupPath $dataSubDirectory $databaseFileName
    if (Test-Path -LiteralPath $State.RollbackProgramDirectory) {
        Copy-Item -Path (Join-Path $State.RollbackProgramDirectory '*') -Destination $installDirectory -Recurse -Force
    }
    if (Test-Path -LiteralPath $configPath) {
        $port = Update-FirewallFromConfiguration $configPath (Get-ExecutablePath $installDirectory)
    }
    Start-WeVereinService
    Wait-HealthReady $configPath 120 | Out-Null
}

# Schliesst ein Upgrade ab, prueft die Erreichbarkeit und nimmt bei Fehler die vorherige Version zurueck.
function Complete-WeVereinUpgrade($Parameters) {
    Assert-Administrator
    $existing = Assert-ExistingInstall
    $dataDirectory = $existing.DataDirectory
    $configPath = $existing.ConfigPath
    $statePath = Join-Path (Split-Path -Parent $configPath) 'upgrade-state.json'
    if (-not (Test-Path -LiteralPath $statePath)) { throw 'Der Upgrade-Zustand wurde nicht gefunden.' }
    $state = Read-JsonFile $statePath
    try {
        $serviceAccount = "NT SERVICE\$($script:WeVereinServiceName)"
        $configuration = Read-JsonFile $configPath
        $thumbprint = [string](Get-JsonProperty $configuration @('Deployment', 'TlsCertificate', 'Thumbprint') '')
        $installValues = @{ InstallDirectory = [string]$state.InstallDirectory; DataDirectory = $dataDirectory }
        Set-DirectoryAcl ([string]$state.InstallDirectory) $serviceAccount 'RX' -AllowUsersRead
        Set-DirectoryAcl $dataDirectory $serviceAccount 'M'
        Set-DirectoryAcl (Join-Path $dataDirectory 'data') $serviceAccount 'M'
        Set-DirectoryAcl (Join-Path $dataDirectory 'config') $serviceAccount 'R'
        Set-DirectoryAcl (Join-Path $dataDirectory 'keys') $serviceAccount 'M'
        if ($thumbprint) { Grant-CertificateKeyAccess $thumbprint $serviceAccount }
        Update-FirewallFromConfiguration $configPath (Get-ExecutablePath ([string]$state.InstallDirectory)) | Out-Null
        Start-WeVereinService
        Wait-HealthReady $configPath 180 | Out-Null
        $registry = $existing.Registry
        $values = @{
            InstallDirectory = [string]$registry.InstallDirectory
            DataDirectory = [string]$registry.DataDirectory
            BackupDirectory = [string]$registry.BackupDirectory
            DatabaseFileName = Get-DatabaseFileNameFromConnectionString ([string](Get-JsonProperty $configuration @('ConnectionStrings', 'Database') ''))
            HttpPort = [int]$registry.HttpPort
            HttpsEnabled = ([string]$registry.HttpsEnabled -eq 'true')
            HttpsPort = [int]$registry.HttpsPort
        }
        $version = [string](Get-ParameterValue $Parameters 'Version' '')
        $imported = @($registry.ImportedCertificates)
        Set-InstallRegistryValues $values $thumbprint $imported $version
        Remove-Item -LiteralPath $statePath -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $state.RollbackProgramDirectory) {
            Remove-Item -LiteralPath $state.RollbackProgramDirectory -Recurse -Force -ErrorAction SilentlyContinue
        }
        Write-Log 'Upgrade wurde erfolgreich abgeschlossen.'
    }
    catch {
        $failure = $_.Exception.Message
        Write-Log "Upgrade fehlgeschlagen: $failure. Die vorherige Version wird wiederhergestellt."
        try {
            Restore-WeVereinUpgradeState $state $Parameters
            Remove-Item -LiteralPath $statePath -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $state.RollbackProgramDirectory) {
                Remove-Item -LiteralPath $state.RollbackProgramDirectory -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
        catch {
            Write-Log "Warnung: Ruecknahme nicht vollstaendig: $($_.Exception.Message)"
        }
        throw
    }
}

# Stellt einen vorbereiteten, aber nicht abgeschlossenen Upgrade-Zustand wieder her.
function Rollback-WeVereinUpgrade($Parameters) {
    Assert-Administrator
    $registry = Get-InstallRegistryValues
    if ($null -eq $registry) { return }
    $configPath = Get-ConfigPath ([string]$registry.DataDirectory)
    $statePath = Join-Path (Split-Path -Parent $configPath) 'upgrade-state.json'
    if (-not (Test-Path -LiteralPath $statePath)) { return }
    $state = Read-JsonFile $statePath
    Write-Log 'Vorbereitetes Upgrade wird zurueckgenommen.'
    try {
        Restore-WeVereinUpgradeState $state $Parameters
        Remove-Item -LiteralPath $statePath -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $state.RollbackProgramDirectory) {
            Remove-Item -LiteralPath $state.RollbackProgramDirectory -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    catch {
        Write-Log "Warnung: Ruecknahme nicht vollstaendig: $($_.Exception.Message)"
    }
}

# Wechselt das TLS-Zertifikat einer bestehenden Installation ohne Anwendungsupdate.
function Switch-WeVereinCertificate($Parameters) {
    Assert-Administrator
    $existing = Assert-ExistingInstall
    $registry = $existing.Registry
    $configPath = $existing.ConfigPath
    $dataDirectory = $existing.DataDirectory
    $pfxPath = [string](Get-ParameterValue $Parameters 'CertificatePath' '')
    $pfxPassword = [string](Get-ParameterValue $Parameters 'CertificatePassword' '')
    Assert-CertificateFile $pfxPath $pfxPassword
    $backupConfig = Join-Path ([System.IO.Path]::GetTempPath()) ('WeVerein-config-' + [Guid]::NewGuid().ToString('N') + '.json')
    Copy-Item -LiteralPath $configPath -Destination $backupConfig -Force
    $oldThumbprint = [string](Get-JsonProperty (Read-JsonFile $configPath) @('Deployment', 'TlsCertificate', 'Thumbprint') '')
    $newThumbprint = ''
    try {
        $newThumbprint = Import-ServiceCertificate $pfxPath $pfxPassword
        $httpsPort = [int](Get-ParameterValue $registry 'HttpsPort' 8443)
        $configuration = Read-JsonFile $configPath
        $configuredHttpsPort = Get-PortFromUrl ([string](Get-JsonProperty $configuration @('Kestrel', 'Endpoints', 'Https', 'Url') ''))
        if ($configuredHttpsPort) { $httpsPort = $configuredHttpsPort }
        Update-DeploymentCertificate $configPath $newThumbprint $httpsPort
        $serviceAccount = "NT SERVICE\$($script:WeVereinServiceName)"
        Grant-CertificateKeyAccess $newThumbprint $serviceAccount
        Update-FirewallFromConfiguration $configPath (Get-ExecutablePath ([string]$registry.InstallDirectory)) | Out-Null
        Stop-WeVereinService
        Start-WeVereinService
        Wait-HealthReady $configPath 120 | Out-Null
        $imported = @($registry.ImportedCertificates)
        if ($newThumbprint -and ($imported -notcontains $newThumbprint)) { $imported += $newThumbprint }
        if ($oldThumbprint -and $oldThumbprint -ne $newThumbprint) {
            if ($imported -contains $oldThumbprint) {
                Remove-ServiceCertificate $oldThumbprint
                $imported = @($imported | Where-Object { $_ -ne $oldThumbprint })
            }
        }
        $values = @{
            InstallDirectory = [string]$registry.InstallDirectory
            DataDirectory = [string]$registry.DataDirectory
            BackupDirectory = [string]$registry.BackupDirectory
            DatabaseFileName = if ($registry.DatabaseFileName) { [string]$registry.DatabaseFileName } else { Get-DatabaseFileNameFromConnectionString ([string](Get-JsonProperty $configuration @('ConnectionStrings', 'Database') '')) }
            HttpPort = [int]$registry.HttpPort
            HttpsEnabled = $true
            HttpsPort = $httpsPort
        }
        Set-InstallRegistryValues $values $newThumbprint $imported ([string]$registry.Version)
        Remove-Item -LiteralPath $backupConfig -Force -ErrorAction SilentlyContinue
        Write-Log 'Das TLS-Zertifikat wurde gewechselt.'
    }
    catch {
        $failure = $_.Exception.Message
        Write-Log "Zertifikatswechsel fehlgeschlagen: $failure"
        try { Copy-Item -LiteralPath $backupConfig -Destination $configPath -Force } catch { }
        if ($newThumbprint -and $newThumbprint -ne $oldThumbprint) {
            try { Remove-ServiceCertificate $newThumbprint } catch { }
        }
        try {
            if (Test-ServiceExists) {
                Stop-WeVereinService
                Start-WeVereinService
            }
        }
        catch { }
        Remove-Item -LiteralPath $backupConfig -Force -ErrorAction SilentlyContinue
        throw
    }
}

# Entfernt Dienst, Firewallregeln und vom Installer importierte Zertifikate; Datenordner bleiben erhalten.
function Uninstall-WeVereinService($Parameters) {
    Assert-Administrator
    $registry = Get-InstallRegistryValues
    $dataDirectory = ''
    $imported = @()
    if ($null -ne $registry) {
        $dataDirectory = [string]$registry.DataDirectory
        $imported = @($registry.ImportedCertificates)
    }
    try { Remove-WeVereinService }
    catch { throw "Der Windows-Dienst konnte nicht entfernt werden: $($_.Exception.Message)" }
    try { Unregister-WeVereinEventLogSource } catch { }
    try { Remove-WeVereinFirewallRules } catch { }
    foreach ($thumbprint in $imported) {
        if ($thumbprint) { try { Remove-ServiceCertificate $thumbprint } catch { } }
    }
    Remove-InstallRegistryValues
    if ($dataDirectory) { Write-Log "Datenordner bleibt erhalten: $dataDirectory" }
}

# Prueft die Parameter vor dem eigentlichen Installieren.
function Test-WeVereinSetupParameters($Parameters) {
    Assert-Administrator
    if (Test-ServiceExists -or (Test-Path -LiteralPath $script:WeVereinRegistryPath)) {
        throw 'WeVerein ist bereits als Windows-Dienst installiert. Bitte das Setup fuer ein Upgrade verwenden.'
    }
    $values = Complete-InstallValues $Parameters
    $values.DataDirectory = Assert-AbsolutePath $values.DataDirectory 'Datenordner'
    $values.BackupDirectory = Assert-AbsolutePath $values.BackupDirectory 'Sicherungsordner'
    foreach ($sub in @('data', 'config', 'keys')) {
        New-Item -ItemType Directory -Force -Path (Join-Path $values.DataDirectory $sub) | Out-Null
    }
    New-Item -ItemType Directory -Force -Path $values.BackupDirectory | Out-Null
    Write-Log 'Die Installationsparameter sind gueltig.'
}

# Fuehrt die angeforderte Setup-Aktion aus.
function Invoke-WeVereinSetupAction([string]$Action, $Parameters) {
    switch ($Action) {
        'Validate' { Test-WeVereinSetupParameters $Parameters }
        'Install' { Install-WeVereinService $Parameters }
        'PrepareUpgrade' { Prepare-WeVereinUpgrade $Parameters }
        'CompleteUpgrade' { Complete-WeVereinUpgrade $Parameters }
        'RollbackUpgrade' { Rollback-WeVereinUpgrade $Parameters }
        'ChangeCertificate' { Switch-WeVereinCertificate $Parameters }
        'Uninstall' { Uninstall-WeVereinService $Parameters }
        default { throw "Unbekannte Setup-Aktion: $Action" }
    }
}
