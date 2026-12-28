# Prueft das Hilfsskript New-WeVereinAcmeCertificate.ps1 mit einer nachgebildeten acme.sh-Installation,
# ohne Netzwerk, IONOS-API oder Let's Encrypt anzusprechen.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot '../../installer/New-WeVereinAcmeCertificate.ps1'

# Bricht mit einer Meldung ab, wenn die Bedingung nicht erfuellt ist.
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "Pruefung fehlgeschlagen: $Message" }
    Write-Host "OK: $Message"
}

# Erwartet, dass ein Skriptblock eine Ausnahme ausloest.
function Assert-Throws([scriptblock]$Action, [string]$Message) {
    $failed = $false
    try { & $Action } catch { $failed = $true }
    Assert-True $failed $Message
}

# Wandelt einen Windows-Pfad in die Schreibweise von Git Bash um.
function Convert-ToBashPath([string]$Path) {
    $normalized = $Path -replace '\\', '/'
    if ($normalized -notmatch '^([A-Za-z]):/(.*)$') { throw "Kein Laufwerkspfad: $Path" }
    return '/' + $Matches[1].ToLowerInvariant() + '/' + $Matches[2]
}

# Sucht die Git-Bash wie das zu pruefende Skript.
function Find-GitBash {
    $candidates = @()
    if ($env:ProgramFiles) { $candidates += (Join-Path $env:ProgramFiles 'Git\bin\bash.exe') }
    if (${env:ProgramFiles(x86)}) { $candidates += (Join-Path ${env:ProgramFiles(x86)} 'Git\bin\bash.exe') }
    if ($env:LOCALAPPDATA) { $candidates += (Join-Path $env:LOCALAPPDATA 'Programs\Git\bin\bash.exe') }
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return (Resolve-Path -LiteralPath $candidate).Path }
    }
    return ''
}

# Legt eine echte PFX-Datei als Vorlage fuer die nachgebildete acme.sh-Ausgabe an.
function New-FixtureCertificate([string]$Path, [string]$Password) {
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    $request = [System.Security.Cryptography.X509Certificates.CertificateRequest]::new(
        'CN=weverein.test', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256,
        [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $certificate = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddDays(30))
    [System.IO.File]::WriteAllBytes($Path, $certificate.Export('Pfx', $Password))
}

# Prueft Ausstellung, Erneuerung und Ablehnung ungueltiger Eingaben mit nachgebildetem acme.sh.
function Test-AcmeCertificate {
    # Bildet den Windows-Dialog nach und erkennt unerwartete interaktive Abfragen.
    function Get-Credential([string]$Message) {
        if ($dialogMode -eq 'cancel') { return $null }
        if ($dialogMode -ne 'accept') { throw 'Unerwarteter IONOS-Dialog.' }
        $secret = ConvertTo-SecureString ' test-secret ' -AsPlainText -Force
        return [PSCredential]::new(' test-prefix ', $secret)
    }
    $dialogMode = 'forbidden'
    $bash = Find-GitBash
    if (-not $bash) {
        Write-Host 'Git Bash fehlt; der Test wird uebersprungen.'
        return
    }

    $password = 'Acme-Test-2026!$x'
    $root = Join-Path ([System.IO.Path]::GetTempPath()) ('weverein-acme-test-' + [Guid]::NewGuid().ToString('N'))
    $homeDirectory = Join-Path $root 'home'
    $acmeDirectory = Join-Path $homeDirectory '.acme.sh'
    $fixturePath = Join-Path $root 'fixture.pfx'
    $pfxPath = Join-Path $root 'certs/site.pfx'
    $invocationLog = Join-Path $homeDirectory 'acme-invocations.log'
    $savedHome = $env:HOME
    $savedPrefix = $env:IONOS_PREFIX
    $savedSecret = $env:IONOS_SECRET
    $savedFixture = $env:WEVEREIN_ACME_TEST_FIXTURE

    try {
        New-Item -ItemType Directory -Force -Path $acmeDirectory | Out-Null
        New-FixtureCertificate $fixturePath $password

        $fakeAcme = @(
            '#!/usr/bin/env bash'
            'set -euo pipefail'
            'printf ''%s\n'' "$*" >> "$HOME/acme-invocations.log"'
            'case " $* " in'
            '  *" --set-default-ca "*) exit 0 ;;'
            '  *" --register-account "*) exit 0 ;;'
            '  *" --issue "*)'
            '    [[ "$IONOS_PREFIX" == test-prefix && "$IONOS_SECRET" == test-secret ]] || exit 3'
            '    mkdir -p "$HOME/.acme.sh/$WEVEREIN_ACME_DOMAIN"; : > "$HOME/.acme.sh/$WEVEREIN_ACME_DOMAIN/fullchain.cer"; exit 0 ;;'
            '  *" --renew "*) exit 2 ;;'
            '  *" --to-pkcs12 "*) mkdir -p "$HOME/.acme.sh/$WEVEREIN_ACME_DOMAIN"; cp "$WEVEREIN_ACME_TEST_FIXTURE" "$HOME/.acme.sh/$WEVEREIN_ACME_DOMAIN/$WEVEREIN_ACME_DOMAIN.pfx"; exit 0 ;;'
            'esac'
            'echo "Unerwarteter Aufruf: $*" >&2'
            'exit 1'
        ) -join "`n"
        $fakePath = Join-Path $acmeDirectory 'acme.sh'
        [System.IO.File]::WriteAllText($fakePath, $fakeAcme + "`n", [System.Text.UTF8Encoding]::new($false))

        $env:HOME = Convert-ToBashPath $homeDirectory
        $env:WEVEREIN_ACME_TEST_FIXTURE = Convert-ToBashPath $fixturePath
        $chmodScript = Join-Path $root 'chmod.sh'
        [System.IO.File]::WriteAllText($chmodScript, "chmod +x `"`$HOME/.acme.sh/acme.sh`"`n", [System.Text.UTF8Encoding]::new($false))
        & $bash --noprofile --norc (Convert-ToBashPath $chmodScript)
        if ($LASTEXITCODE -ne 0) { throw 'Die nachgebildete acme.sh-Datei konnte nicht ausfuehrbar gemacht werden.' }

        $securePassword = ConvertTo-SecureString $password -AsPlainText -Force
        $env:IONOS_PREFIX = ' test-prefix '
        $env:IONOS_SECRET = "test$([char]22)secret"
        $message = ''
        try { & $script -Domain 'weverein.test' -Email 'admin@example.com' -PfxPath $pfxPath -PfxPassword $securePassword -BashPath $bash }
        catch { $message = $_.Exception.Message }
        Assert-True ($message -like 'IONOS Secret*' -and !$message.Contains($env:IONOS_SECRET)) 'Steuerzeichen werden ohne Ausgabe des Secrets gemeldet'
        Assert-True (!(Test-Path $invocationLog)) 'Ungueltige IONOS-Eingaben starten acme.sh nicht'
        $env:IONOS_SECRET = "test-secret`r`n"
        & $script -Domain 'weverein.test' -Email 'admin@example.com' -PfxPath $pfxPath -PfxPassword $securePassword -BashPath $bash
        Assert-True (Test-Path -LiteralPath $pfxPath) 'Ausstellung legt die PFX-Datei an'
        $log = [System.IO.File]::ReadAllText($invocationLog)
        Assert-True ($log -match '--issue --server letsencrypt --dns dns_ionos -d weverein\.test --keylength 2048') 'DNS-01-Ausstellung fuer die angegebene Domain'
        Assert-True ($log -match '--to-pkcs12 --domain weverein\.test --password') 'PFX-Export ueber acme.sh'
        Assert-True ($env:WEVEREIN_ACME_PFX_PASSWORD -eq $null) 'PFX-Kennwort bleibt nicht in der Prozessumgebung'

        $linesBefore = @(Get-Content -LiteralPath $invocationLog).Count
        Assert-Throws { & $script -Domain 'bad domain' -Email 'admin@example.com' -PfxPath $pfxPath -PfxPassword $securePassword -BashPath $bash } 'Ungueltige Domain wird abgelehnt'
        Assert-Throws { & $script -Domain 'weverein.test' -Email 'admin@example.com' -PfxPath $pfxPath -PfxPassword $securePassword -BashPath $bash } 'Vorhandene PFX-Datei wird ohne -Renew oder -Force nicht ueberschrieben'
        Assert-True (@(Get-Content -LiteralPath $invocationLog).Count -eq $linesBefore) 'Abgelehnte Aufrufe starten acme.sh nicht'

        Remove-Item Env:IONOS_PREFIX, Env:IONOS_SECRET -ErrorAction SilentlyContinue
        $dialogMode = 'cancel'
        $dialogPath = Join-Path $root 'certs/dialog.pfx'
        $message = ''
        try { & $script -Domain 'weverein.test' -Email 'admin@example.com' -PfxPath $dialogPath -PfxPassword $securePassword -BashPath $bash }
        catch { $message = $_.Exception.Message }
        Assert-True ($message -like '*IONOS*abgebrochen*' -and @(Get-Content -LiteralPath $invocationLog).Count -eq $linesBefore) 'Dialogabbruch beendet die Ausstellung vor acme.sh'

        $dialogMode = 'accept'
        $env:IONOS_PREFIX = 'old-prefix'
        & $script -Domain 'weverein.test' -Email 'admin@example.com' -PfxPath $dialogPath -PfxPassword $securePassword -BashPath $bash
        Assert-True (Test-Path -LiteralPath $dialogPath) 'Bei unvollstaendiger Umgebung stammen beide Werte aus dem Dialog'
        Assert-True ($env:IONOS_PREFIX -eq 'old-prefix' -and $null -eq $env:IONOS_SECRET) 'Nach dem Dialog ist die vorherige Umgebung wiederhergestellt'
        Remove-Item Env:IONOS_PREFIX
        $dialogMode = 'forbidden'
        $linesBefore = @(Get-Content -LiteralPath $invocationLog).Count
        & $script -Domain 'weverein.test' -Email 'admin@example.com' -PfxPath $pfxPath -PfxPassword $securePassword -BashPath $bash -Renew
        $log = [System.IO.File]::ReadAllText($invocationLog)
        Assert-True ($log -match '--renew -d weverein\.test') 'Erneuerung ruft --renew fuer die Domain auf'
        Assert-True (@(Get-Content -LiteralPath $invocationLog).Count -gt $linesBefore) 'Erneuerung fuehrt acme.sh aus'

        Write-Host 'Das acme.sh-Hilfsskript wurde erfolgreich geprueft.'
    }
    finally {
        $env:HOME = $savedHome
        $env:IONOS_PREFIX = $savedPrefix
        $env:IONOS_SECRET = $savedSecret
        $env:WEVEREIN_ACME_TEST_FIXTURE = $savedFixture
        if ($null -eq $savedHome) { Remove-Item Env:HOME -ErrorAction SilentlyContinue }
        if ($null -eq $savedPrefix) { Remove-Item Env:IONOS_PREFIX -ErrorAction SilentlyContinue }
        if ($null -eq $savedSecret) { Remove-Item Env:IONOS_SECRET -ErrorAction SilentlyContinue }
        if ($null -eq $savedFixture) { Remove-Item Env:WEVEREIN_ACME_TEST_FIXTURE -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Test-AcmeCertificate
