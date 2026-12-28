# Erstellt oder erneuert ein oeffentliches TLS-Zertifikat ueber acme.sh mit IONOS DNS-01
# und exportiert die PFX-Datei fuer WeVerein. Voraussetzung ist Git fuer Windows (Git Bash).
# Meldungen verzichten auf Umlaute: Windows PowerShell 5.1 liest UTF-8 ohne BOM als Windows-1252.
[CmdletBinding()]
param(
    [string]$Domain = '',
    [string]$Email = '',
    [string]$PfxPath = 'C:\WeVerein\certs\site.pfx',
    [SecureString]$PfxPassword,
    [string]$PfxPasswordFile = '',
    [switch]$Renew,
    [switch]$Force,
    [string]$BashPath = ''
)

$ErrorActionPreference = 'Stop'
$script:SavedEnvironment = @{}

# Fragt einen Text ab und liefert bei leerer Eingabe den Vorgabewert.
function Read-Value([string]$Prompt, [string]$Default = '') {
    $suffix = if ($Default) { " [$Default]" } else { '' }
    $value = "$(Read-Host "$Prompt$suffix")".Trim()
    if ([string]::IsNullOrWhiteSpace($value)) { return $Default }
    return $value
}

# Fragt eine Zeichenkette verdeckt ab und liefert sie nur fuer den laufenden Prozess als Klartext.
function Read-Secret([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    if (-not $secure) { return '' }
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

# Entfernt Randabstaende und weist ungueltige Headerzeichen ohne Ausgabe des Werts ab.
function Get-IonosHeaderPart([string]$Name, [string]$Value) {
    $part = $Value.Trim()
    if ($part -match '[^\x21-\x7E]') {
        throw "$Name enthaelt ungueltige Zeichen. Eingabe und Umgebungsvariablen auf Leerzeichen und Steuerzeichen pruefen."
    }
    return $part
}

# Stellt eine Ja/Nein-Frage; ohne Eingabe gilt Nein.
function Read-YesNo([string]$Prompt) {
    return "$(Read-Host "$Prompt (j/N)")" -match '^(j|y)$'
}

# Prueft den vollstaendigen Domainnamen ohne Platzhalter.
function Assert-Domain([string]$Value) {
    $pattern = '^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)+$'
    if ([string]::IsNullOrWhiteSpace($Value) -or $Value -notmatch $pattern) {
        throw "Ungueltiger Domainname: $Value. Erwarten Sie einen Namen wie weverein.example.com ohne Wildcard."
    }
}

# Prueft die Kontaktadresse fuer das Let's-Encrypt-Konto.
function Assert-Email([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value) -or $Value -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') {
        throw "Ungueltige Konto-E-Mail-Adresse: $Value"
    }
}

# Wandelt einen lokalen Windows-Pfad in die von Git Bash verwendete Schreibweise um.
function ConvertTo-BashPath([string]$Path) {
    $normalized = $Path -replace '\\', '/'
    if ($normalized -notmatch '^([A-Za-z]):/(.*)$') {
        throw "Nur lokale Laufwerkspfade werden unterstuetzt: $Path"
    }
    return '/' + $Matches[1].ToLowerInvariant() + '/' + $Matches[2]
}

# Ermittelt die Git-Bash aus dem Parameter, den ueblichen Installationsorten oder dem Git-Befehl.
function Resolve-GitBash([string]$RequestedPath) {
    $candidates = @()
    if ($RequestedPath) { $candidates += $RequestedPath }
    if ($env:ProgramFiles) { $candidates += (Join-Path $env:ProgramFiles 'Git\bin\bash.exe') }
    if (${env:ProgramFiles(x86)}) { $candidates += (Join-Path ${env:ProgramFiles(x86)} 'Git\bin\bash.exe') }
    if ($env:LOCALAPPDATA) { $candidates += (Join-Path $env:LOCALAPPDATA 'Programs\Git\bin\bash.exe') }
    $git = Get-Command git.exe -ErrorAction SilentlyContinue
    if ($git) {
        $gitDirectory = Split-Path -Parent $git.Source
        $gitRoot = Split-Path -Parent $gitDirectory
        $candidates += (Join-Path $gitRoot 'bin\bash.exe')
    }
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }
    if (Read-YesNo 'Git fuer Windows fehlt. Soll Git ueber winget installiert werden?') {
        & winget install -e --id Git.Git
        if ($LASTEXITCODE -ne 0) { throw 'Git konnte nicht ueber winget installiert werden.' }
        throw 'Git wurde installiert. Bitte starten Sie die PowerShell neu und fuehren Sie das Skript erneut aus.'
    }
    throw 'Git fuer Windows mit Git Bash ist erforderlich.'
}

# Bestimmt das PFX-Kennwort aus Datei, SecureString-Parameter oder verdeckter Eingabe.
function Resolve-PfxPassword {
    if ($PfxPasswordFile) {
        if (-not (Test-Path -LiteralPath $PfxPasswordFile -PathType Leaf)) {
            throw "Die Kennwortdatei wurde nicht gefunden: $PfxPasswordFile"
        }
        $value = ([System.IO.File]::ReadAllText($PfxPasswordFile)).TrimEnd("`r", "`n")
        if ([string]::IsNullOrEmpty($value)) { throw 'Die Kennwortdatei ist leer.' }
        return $value
    }
    if ($PfxPassword) {
        $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($PfxPassword)
        try { $value = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
        finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
        if ([string]::IsNullOrEmpty($value)) { throw 'Das Zertifikatskennwort darf nicht leer sein.' }
        return $value
    }
    $value = Read-Secret 'Zertifikatskennwort fuer die PFX-Datei'
    if ([string]::IsNullOrEmpty($value)) { throw 'Das Zertifikatskennwort darf nicht leer sein.' }
    return $value
}

# Setzt eine Prozessumgebungsvariable und merkt den vorherigen Wert fuer das Aufraeumen.
function Set-ChildEnvironment([string]$Name, [string]$Value) {
    if (-not $script:SavedEnvironment.ContainsKey($Name)) {
        $script:SavedEnvironment[$Name] = [Environment]::GetEnvironmentVariable($Name, 'Process')
    }
    [Environment]::SetEnvironmentVariable($Name, $Value, 'Process')
}

# Stellt alle fuer den Kindprozess gesetzten Umgebungsvariablen wieder her.
function Restore-ChildEnvironment {
    foreach ($name in @($script:SavedEnvironment.Keys)) {
        $previous = $script:SavedEnvironment[$name]
        if ($null -eq $previous) {
            # PowerShell 7 wandelt $null bei .NET-Aufrufen in einen leeren String um;
            # daher wird die Variable ohne vorherigen Wert ausdruecklich entfernt.
            Remove-Item -LiteralPath "Env:$name" -ErrorAction SilentlyContinue
        }
        else {
            [Environment]::SetEnvironmentVariable($name, $previous, 'Process')
        }
    }
    $script:SavedEnvironment.Clear()
}

# Prueft die erzeugte PFX-Datei auf Ladbarkeit und privaten Schluessel und meldet Gueltigkeitsdaten.
function Assert-CreatedPfx([string]$Path, [string]$Password) {
    try {
        $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($Path, $Password)
        $hasPrivateKey = $certificate.HasPrivateKey
        $subject = $certificate.Subject
        $notAfter = $certificate.NotAfter
        $certificate.Dispose()
    }
    catch { throw "Die erzeugte PFX-Datei konnte nicht geladen werden: $($_.Exception.Message)" }
    if (-not $hasPrivateKey) { throw 'Die erzeugte PFX-Datei enthaelt keinen privaten Schluessel.' }
    Write-Host "Zertifikat: $subject"
    Write-Host "Gueltig bis: $($notAfter.ToString('yyyy-MM-dd HH:mm:ss'))"
}

if (-not $Domain) { $Domain = Read-Value 'Domain (zum Beispiel weverein.example.com)' }
Assert-Domain $Domain
if (-not $Email) { $Email = Read-Value 'Konto-E-Mail fuer Let''s Encrypt' }
Assert-Email $Email

$windowsPfxPath = [System.IO.Path]::GetFullPath($PfxPath)
if ($windowsPfxPath -notmatch '^[A-Za-z]:[\\/]') {
    throw "Nur lokale Laufwerkspfade werden unterstuetzt: $PfxPath"
}
$PfxPath = ConvertTo-BashPath $windowsPfxPath
if ((Test-Path -LiteralPath $windowsPfxPath) -and -not ($Renew -or $Force)) {
    throw "Die PFX-Datei existiert bereits: $windowsPfxPath. Verwenden Sie -Renew oder -Force."
}
$pfxDirectory = Split-Path -Parent $windowsPfxPath
if ($pfxDirectory) { New-Item -ItemType Directory -Force -Path $pfxDirectory | Out-Null }

$resolvedBash = Resolve-GitBash $BashPath
$plainPassword = Resolve-PfxPassword

$ionosPrefix = $env:IONOS_PREFIX
$ionosSecret = $env:IONOS_SECRET
if (-not $Renew) {
    if ([string]::IsNullOrWhiteSpace($ionosPrefix) -or [string]::IsNullOrWhiteSpace($ionosSecret)) {
        $ionosCredential = Get-Credential -Message 'WeVerein - IONOS API: Public Prefix als Benutzername und Secret als Kennwort eingeben.'
        if ($null -eq $ionosCredential) { throw 'Eingabe der IONOS-Zugangsdaten abgebrochen.' }
        $ionosPrefix = $ionosCredential.UserName
        $ionosSecret = $ionosCredential.GetNetworkCredential().Password
    }
    if ([string]::IsNullOrWhiteSpace($ionosPrefix) -or [string]::IsNullOrWhiteSpace($ionosSecret)) {
        throw 'IONOS Public Prefix und Secret werden fuer DNS-01 benoetigt.'
    }
}

$ionosPrefix = Get-IonosHeaderPart 'IONOS Public Prefix' $ionosPrefix
$ionosSecret = Get-IonosHeaderPart 'IONOS Secret' $ionosSecret
$action = if ($Renew) { 'renew' } else { 'issue' }
$bashScript = @(
    'set -euo pipefail'
    'ACME_HOME="$HOME/.acme.sh"'
    'ACME_SH="$ACME_HOME/acme.sh"'
    'DOMAIN="${WEVEREIN_ACME_DOMAIN:?}"'
    'EMAIL="${WEVEREIN_ACME_EMAIL:?}"'
    'ACTION="${WEVEREIN_ACME_ACTION:?}"'
    'PFX_PATH="${WEVEREIN_ACME_PFX_PATH:?}"'
    'PFX_PASSWORD="${WEVEREIN_ACME_PFX_PASSWORD:?}"'
    'if [ ! -x "$ACME_SH" ]; then'
    '  if [ "$ACTION" = "renew" ]; then'
    '    echo "acme.sh ist nicht installiert; eine Erneuerung braucht eine vorhandene Installation." >&2'
    '    exit 1'
    '  fi'
    '  TMP_DIR="$(mktemp -d)"'
    '  trap ''rm -rf "$TMP_DIR"'' EXIT'
    '  git clone --depth 1 https://github.com/acmesh-official/acme.sh.git "$TMP_DIR/acme.sh"'
    '  (cd "$TMP_DIR/acme.sh" && ./acme.sh --install -m "$EMAIL" --no-cron --no-profile)'
    '  rm -rf "$TMP_DIR"'
    '  trap - EXIT'
    'fi'
    '"$ACME_SH" --home "$ACME_HOME" --set-default-ca --server letsencrypt'
    'if [ "$ACTION" = "issue" ]; then'
    '  "$ACME_SH" --home "$ACME_HOME" --register-account -m "$EMAIL"'
    '  set +e'
    '  "$ACME_SH" --home "$ACME_HOME" --issue --server letsencrypt --dns dns_ionos -d "$DOMAIN" --keylength 2048'
    '  rc=$?'
    '  set -e'
    '  if [ "$rc" -ne 0 ] && [ "$rc" -ne 2 ]; then exit "$rc"; fi'
    'else'
    '  if [ ! -f "$ACME_HOME/$DOMAIN/fullchain.cer" ] && [ ! -f "$ACME_HOME/$DOMAIN/$DOMAIN.cer" ]; then'
    '    echo "Kein vorhandenes Zertifikat fuer $DOMAIN in $ACME_HOME." >&2'
    '    exit 1'
    '  fi'
    '  set +e'
    '  "$ACME_SH" --home "$ACME_HOME" --renew -d "$DOMAIN" --server letsencrypt'
    '  rc=$?'
    '  set -e'
    '  if [ "$rc" -ne 0 ] && [ "$rc" -ne 2 ]; then exit "$rc"; fi'
    'fi'
    '"$ACME_SH" --home "$ACME_HOME" --to-pkcs12 --domain "$DOMAIN" --password "$PFX_PASSWORD"'
    'SRC="$ACME_HOME/$DOMAIN/$DOMAIN.pfx"'
    'if [ ! -f "$SRC" ]; then'
    '  echo "acme.sh hat keine PFX-Datei erzeugt: $SRC" >&2'
    '  exit 1'
    'fi'
    'cp "$SRC" "$PFX_PATH.tmp"'
    'mv -f "$PFX_PATH.tmp" "$PFX_PATH"'
    'chmod 600 "$PFX_PATH" 2>/dev/null || true'
) -join "`n"

$tmpDirectory = [System.IO.Path]::GetTempPath()
$bashScriptFile = Join-Path $tmpDirectory ('weverein-acme-' + [Guid]::NewGuid().ToString('N') + '.sh')
$bashScriptPath = ConvertTo-BashPath $bashScriptFile
[System.IO.File]::WriteAllText($bashScriptFile, $bashScript + "`n", [System.Text.UTF8Encoding]::new($false))

try {
    try {
        Set-ChildEnvironment 'WEVEREIN_ACME_DOMAIN' $Domain
        Set-ChildEnvironment 'WEVEREIN_ACME_EMAIL' $Email
        Set-ChildEnvironment 'WEVEREIN_ACME_ACTION' $action
        Set-ChildEnvironment 'WEVEREIN_ACME_PFX_PATH' $PfxPath
        Set-ChildEnvironment 'WEVEREIN_ACME_PFX_PASSWORD' $plainPassword
        if (-not [string]::IsNullOrWhiteSpace($ionosPrefix)) { Set-ChildEnvironment 'IONOS_PREFIX' $ionosPrefix }
        if (-not [string]::IsNullOrWhiteSpace($ionosSecret)) { Set-ChildEnvironment 'IONOS_SECRET' $ionosSecret }
        & $resolvedBash --noprofile --norc $bashScriptPath
        if ($LASTEXITCODE -ne 0) {
            throw "acme.sh ist mit Exit-Code $LASTEXITCODE fehlgeschlagen. Pruefen Sie Internetverbindung, Git Bash und die IONOS-Angaben."
        }
    }
    finally {
        Restore-ChildEnvironment
        Remove-Item -LiteralPath $bashScriptFile -Force -ErrorAction SilentlyContinue
    }
    Assert-CreatedPfx $windowsPfxPath $plainPassword
}
finally {
    $plainPassword = $null
    $ionosPrefix = $null
    $ionosSecret = $null
}

Write-Host "PFX-Datei: $windowsPfxPath"
if ($Renew) {
    Write-Host 'Die Erneuerung ist abgeschlossen. Erstellen Sie den Webserver-Container neu, damit er die neue PFX-Datei laedt.'
} else {
    Write-Host 'Im Installer die PFX-Datei und das Kennwort angeben.'
}
