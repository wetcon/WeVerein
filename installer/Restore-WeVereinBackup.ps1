[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$BackupFile,
    [Parameter(Mandatory = $true)][string]$DatabasePath,
    [string]$ExpectedChecksum = '',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

function Get-Sha256([string]$Path) {
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '') }
        finally { $sha.Dispose() }
    }
    finally { $stream.Dispose() }
}

if (-not [System.IO.Path]::IsPathRooted($BackupFile) -or -not [System.IO.Path]::IsPathRooted($DatabasePath)) {
    throw 'Sicherungsdatei und Datenbankpfad muessen absolute Pfade sein.'
}
if (-not (Test-Path -LiteralPath $BackupFile -PathType Leaf)) {
    throw "Die Sicherungsdatei wurde nicht gefunden: $BackupFile"
}
$backupFull = (Resolve-Path -LiteralPath $BackupFile).Path
$header = [byte[]]::new(16)
$stream = [System.IO.File]::OpenRead($backupFull)
try { [void]$stream.Read($header, 0, 16) } finally { $stream.Dispose() }
$headerText = [System.Text.Encoding]::ASCII.GetString($header)
if ($headerText -ne "SQLite format 3`0") {
    throw 'Die angegebene Datei ist keine SQLite-Datenbank.'
}
$checksum = Get-Sha256 $backupFull
if (-not [string]::IsNullOrWhiteSpace($ExpectedChecksum)) {
    if ($checksum -ine $ExpectedChecksum.Trim()) {
        throw "Die Pruefsumme stimmt nicht mit der erwarteten Pruefsumme ueberein. Berechnet: $checksum"
    }
}
elseif (-not $Force) {
    Write-Host "SHA-256 der Sicherungsdatei: $checksum"
    $answer = Read-Host 'Pruefsumme gegen die Sicherungsmeldung geprueft und Wiederherstellung fortsetzen? (j/N)'
    if ($answer -notmatch '^(j|J|y|Y)$') { Write-Host 'Wiederherstellung abgebrochen.'; exit 0 }
}

$databaseFull = [System.IO.Path]::GetFullPath($DatabasePath)
$databaseDirectory = Split-Path -Parent $databaseFull
if (-not (Test-Path $databaseDirectory)) { throw "Das Datenverzeichnis existiert nicht: $databaseDirectory" }

if (Test-Path -LiteralPath $databaseFull) {
    try {
        $lock = [System.IO.File]::Open($databaseFull, 'Open', 'ReadWrite', 'None')
        $lock.Dispose()
    }
    catch {
        throw 'Die Datenbank wird noch verwendet. Stoppen Sie zuerst den WeVerein-Dienst beziehungsweise die Container.'
    }
}

$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$safetyCopy = "$databaseFull.vor-wiederherstellung-$timestamp.db"
if (Test-Path -LiteralPath $databaseFull) {
    Copy-Item -LiteralPath $databaseFull -Destination $safetyCopy -Force
}
foreach ($suffix in @('-wal', '-shm')) {
    if (Test-Path -LiteralPath ($databaseFull + $suffix)) {
        Move-Item -LiteralPath ($databaseFull + $suffix) -Destination ("$databaseFull.vor-wiederherstellung-$timestamp$suffix") -Force
    }
}

$tempPath = "$databaseFull.wiederherstellung-$timestamp.tmp"
try {
    Copy-Item -LiteralPath $backupFull -Destination $tempPath -Force
    Move-Item -LiteralPath $tempPath -Destination $databaseFull -Force
}
catch {
    if (Test-Path -LiteralPath $tempPath) { Remove-Item -LiteralPath $tempPath -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $safetyCopy) {
        Copy-Item -LiteralPath $safetyCopy -Destination $databaseFull -Force -ErrorAction SilentlyContinue
    }
    throw
}

Write-Host "Wiederherstellung abgeschlossen: $databaseFull"
Write-Host "Verwendete Sicherung: $backupFull"
Write-Host "Pruefsumme (SHA-256): $checksum"
if (Test-Path -LiteralPath $safetyCopy) {
    Write-Host "Bisherige Datenbank gesichert unter: $safetyCopy"
}
Write-Host 'Starten Sie den Dienst beziehungsweise die Container wieder und pruefen Sie Anmeldung und Datenbestand.'
