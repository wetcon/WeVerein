# TLS-Zertifikat über IONOS und acme.sh einrichten

## Meta
- **Stand:** 2026-12-28
- **Bezug:** `installer/Install-WeVerein.ps1`, `installer/New-WeVereinAcmeCertificate.ps1`, `tests/installer/Test-AcmeCertificate.ps1`, `installer/docker-compose.deploy.https.yml`, `installer/.env.example`, `code/frontend/docker-entrypoint.sh`, `docs/installationsanleitung-docker.md`

> **Geltungsbereich:** Beschreibt, wie eine WeVerein-Instanz auf einem eigenen Rechner ein öffentliches TLS-Zertifikat von Let's Encrypt erhält, wenn die aufgerufene Subdomain in einer bei IONOS verwalteten DNS-Zone liegt und Port 80 nicht öffentlich erreichbar ist. Das Hilfsskript `installer/New-WeVereinAcmeCertificate.ps1` stellt das Zertifikat per `acme.sh` und DNS-01 aus und legt die PFX-Datei ab; der Installer kann es auf ausdrücklichen Wunsch aufrufen. Die Installation selbst steht in der [Installationsanleitung Docker](installationsanleitung-docker.md), der laufende Betrieb im [Betriebshandbuch](betriebshandbuch.md), die Sicherheitsprüfung in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Voraussetzungen und Platzhalter
Die Anleitung verwendet folgende Platzhalter:

| Platzhalter | Bedeutung | Beispiel |
|---|---|---|
| `<domain>` | bei IONOS verwaltete Domain, deren Nameserver auf IONOS zeigen | `example.com` |
| `<host>` | vollständiger Name der WeVerein-Instanz | `weverein.example.com` |
| `<api-prefix>`, `<api-secret>` | IONOS-API-Key aus Public Prefix und Secret | `cfc9...` und `nFE1...` |
| `<pfx-kennwort>` | frei gewähltes, starkes Kennwort für die PFX-Datei | — |

Erforderlich sind:

- Die DNS-Zone der Domain liegt bei IONOS; die Domain nutzt die IONOS-Nameserver.
- Auf dem WeVerein-Rechner laufen Docker Desktop und PowerShell; WeVerein wird im Standardordner `C:\WeVerein` installiert.
- Git für Windows (Git Bash) ist installiert, um `acme.sh` auszuführen. Fehlt Git, bietet das Hilfsskript die Installation über `winget` an; danach ist die PowerShell neu zu starten. Das Skript installiert `acme.sh` bei Bedarf im Benutzerprofil unter `%USERPROFILE%\.acme.sh`.
- Für die erstmalige Ausstellung besteht Internetzugang zu GitHub und Let's Encrypt; der Download von `acme.sh` ist für die Installation selbst nicht nötig, wenn es bereits im Benutzerprofil liegt.
- Eine öffentliche IPv4-Adresse mit Portfreigabe im Router. Bei DS-Lite/CGNAT ohne öffentliche IPv4 ist der Dienst nicht direkt aus dem Internet erreichbar; dann ist zusätzlich ein Tunnel nötig, der in dieser Anleitung nicht beschrieben wird.
- Der Port 443 ist im Router auf den WeVerein-Rechner weitergeleitet. Port 80 ist für das gewählte DNS-01-Verfahren nicht erforderlich; optional leitet er auf HTTPS um.

IONOS stellt DNS-Bereitstellung und API-Zugang bereit. GitHub ist an der Zertifikatsausstellung nur für den einmaligen Download von `acme.sh` beteiligt und benötigt keine Secrets; API-Key, Zertifikat und Kennwort bleiben ausschließlich auf dem Rechner und bei IONOS.

## Ablauf im Überblick
Das folgende Sequenzdiagramm zeigt, dass das Hilfsskript `New-WeVereinAcmeCertificate.ps1` `acme.sh` in Git Bash startet, die DNS-01-Challenge über die IONOS-DNS-API gelöst wird und die ausgestellte PFX-Datei anschließend an WeVerein übergeben wird. Eine Erreichbarkeit von Port 80 auf dem Rechner ist daran nicht beteiligt.

```mermaid
sequenceDiagram
    participant A as Administrator
    participant S as New-WeVereinAcmeCertificate.ps1
    participant C as acme.sh (Git Bash)
    participant I as IONOS DNS API
    participant L as Let's Encrypt
    participant W as WeVerein (nginx)
    A->>S: -Domain weverein.example.com -PfxPath C:\WeVerein\certs\site.pfx
    S->>C: Ausstellung per DNS-01 starten
    C->>L: Zertifikat anfordern
    L-->>C: DNS-01-Challenge
    C->>I: TXT-Record _acme-challenge.weverein.example.com anlegen
    L->>I: TXT-Record prüfen
    I-->>L: Challenge erfüllt
    L-->>C: Zertifikat ausliefern
    C->>I: TXT-Record _acme-challenge.weverein.example.com löschen
    S->>C: --to-pkcs12
    C-->>S: weverein.example.com.pfx
    S-->>A: site.pfx geprüft ablegen
    A->>W: Web-Container neu erzeugen
```

## IONOS vorbereiten
1. Im IONOS-Kundenbereich unter **Domains & SSL** die Domain auswählen und die **DNS-Einstellungen** öffnen.
2. Einen **A-Record** für die Subdomain anlegen: Name `weverein` (für `weverein.example.com`), Wert gleich der öffentlichen IPv4-Adresse des Anschlusses, TTL zum Beispiel 300. Optional einen **AAAA-Record** mit der öffentlichen IPv6-Adresse anlegen.
3. Die Auflösung auf dem eigenen Rechner prüfen:

   ```powershell
   Resolve-DnsName weverein.example.com -Type A
   ```

4. Kein IONOS-SSL-Produkt für die Subdomain buchen und keine Weiterleitung der Subdomain auf die IONOS-Webseite einrichten. Die Hauptdomain und die Webseite bei IONOS bleiben unverändert.
5. Im IONOS-Developer-Portal (`developer.hosting.ionos.de`) einen API-Key anlegen. Der Key besteht aus **Public Prefix** und **Secret** und wird von `acme.sh` als `IONOS_PREFIX` und `IONOS_SECRET` verwendet. Der Key berechtigt zum Schreiben von DNS-Records aller Zonen des IONOS-Kontos und wird geheim gehalten.

Bei dynamischer öffentlicher IP muss der A-Record nach einer IP-Änderung aktualisiert werden; die IONOS-DNS-API bietet dafür einen Schreibzugriff auf den Record. Ohne Aktualisierung zeigt die Subdomain auf eine falsche Adresse.

## Netzwerk und HTTPS-Port
WeVerein beendet TLS selbst im Webserver-Container `web`. Die Anwendung erwartet eine PFX-Datei mit Kennwort; ein zusätzlicher Reverse Proxy ist nicht nötig.

1. Im Router eine Portweiterleitung von TCP 443 auf den WeVerein-Rechner einrichten. Soll der Dienst ohne Portangabe unter `https://weverein.example.com` erreichbar sein, muss der WeVerein-HTTPS-Port ebenfalls 443 sein.
2. Optional TCP 80 auf den WeVerein-Rechner weiterleiten, damit HTTP-Aufrufe auf HTTPS umgeleitet werden. Dazu im Installer den HTTP-Port 80 angeben und den WeVerein-HTTP-Port auf 80 belassen; bei aktivem HTTPS bindet der Installer HTTP an `0.0.0.0`.
3. Eine lokale Firewall-Regel für den HTTPS-Port freigeben, falls die Windows-Firewall eingehende Verbindungen blockiert.

## Zertifikat mit acme.sh ausstellen
Das mitgelieferte Hilfsskript `New-WeVereinAcmeCertificate.ps1` installiert `acme.sh` bei Bedarf im Benutzerprofil, setzt Let's Encrypt als Standard-CA, stellt das Zertifikat per IONOS DNS-01 aus, exportiert die PFX-Datei und prüft sie auf Ladbarkeit und privaten Schlüssel. Die API-Zugangsdaten und das PFX-Kennwort werden nicht in Dateien des Repositorys oder in den Dienstcode geschrieben.

1. PowerShell im entpackten Installationspaket öffnen und das Skript starten. Es fragt zunächst das PFX-Kennwort verdeckt in der Konsole ab:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\New-WeVereinAcmeCertificate.ps1 `
       -Domain weverein.example.com -Email admin@example.com `
       -PfxPath C:\WeVerein\certs\site.pfx
   ```

   Fehlt bei der Ausstellung `IONOS_PREFIX` oder `IONOS_SECRET`, fragt `Get-Credential` beide Werte gemeinsam ab. Windows PowerShell 5.1 zeigt standardmäßig ein Anmeldefenster, PowerShell 7 eine Konsolenabfrage. Als **Benutzername** den sichtbaren IONOS Public Prefix und als **Kennwort** das verdeckte IONOS Secret eingeben. Bei Abbruch startet `acme.sh` nicht. `-Renew` überspringt die IONOS-Abfrage.

   Die Zugangsdaten können alternativ vor dem Aufruf in der aktuellen PowerShell-Sitzung gesetzt werden:

   ```powershell
   $env:IONOS_PREFIX = '<api-prefix>'
   $env:IONOS_SECRET = '<api-secret>'
   ```

   Das Skript verwendet Git Bash und installiert `acme.sh` nur, wenn `%USERPROFILE%\.acme.sh\acme.sh` fehlt. Es verwendet einen RSA-Schlüssel mit 2048 Bit. Eine vorhandene PFX-Datei wird ohne `-Renew` oder `-Force` nicht überschrieben. Der Zielordner wird bei Bedarf angelegt.

   `acme.sh` legt den TXT-Record `_acme-challenge.weverein.example.com` über die IONOS-API an, lässt Let's Encrypt ihn prüfen und entfernt ihn danach wieder. Die Zugangsdaten speichert `acme.sh` nach dem ersten Lauf in `%USERPROFILE%\.acme.sh\account.conf`; diese Datei ist damit schützenswert.

2. PFX-Datei optional in PowerShell prüfen. Die Ausgabe muss den Namen `weverein.example.com` enthalten, ein gültiges Gültigkeitsende zeigen und `HasPrivateKey` mit `True` melden.

   ```powershell
   $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new('C:\WeVerein\certs\site.pfx', '<pfx-kennwort>')
   $cert | Select-Object Subject, NotBefore, NotAfter, HasPrivateKey
   $cert.Dispose()
   ```

## WeVerein mit HTTPS installieren
1. Das Installationspaket entpacken und `Install-WeVerein.ps1` starten. Bei den Abfragen:
   - **HTTP-Port:** `80`, falls HTTP auf HTTPS umleiten soll, sonst Vorgabe `8080`.
   - **HTTPS aktivieren?:** `j`.
   - **HTTPS-Port:** `443`, wenn der Router 443 auf 443 weiterleitet; sonst der weitergeleitete Port. Bei abweichendem Port enthält die spätere Adresse diesen Port.
   - **Zertifikat per Let's Encrypt über acme.sh (IONOS) ausstellen?:** `j`, wenn der Installer das Zertifikat selbst ausstellen und unter `C:\WeVerein\certs\site.pfx` ablegen soll. Der Installer fragt dann das PFX-Kennwort ab; das Hilfsskript fragt Domain, Konto-E-Mail-Adresse und gegebenenfalls die IONOS-Zugangsdaten ab. Alternativ `n` wählen und eine bereits erzeugte PFX-Datei sowie das Kennwort angeben.
   - **Pfad zur PFX-Zertifikatsdatei:** nur bei `n` bei der Zertifikatshilfe, zum Beispiel `C:\WeVerein\certs\site.pfx`.
   - **Zertifikatskennwort:** `<pfx-kennwort>` beziehungsweise das in der Zertifikatshilfe gewählte Kennwort.
2. Der Installer prüft die PFX-Datei samt privatem Schlüssel, schreibt `TLS_CERT_FILE` in die `.env` und übergibt `TLS_CERT_PASSWORD` an den Webserver-Container. Das Kennwort steht nicht in der `.env`; es ist Teil der Container-Umgebung. Der Container entpackt die PFX-Datei beim Start nach `/etc/nginx/tls`.
3. Bei einer bestehenden HTTPS-Installation den in `TLS_CERT_FILE` eingetragenen Pfad weiterverwenden oder die neue PFX-Datei dorthin kopieren und anschließend den Web-Container neu erzeugen (siehe Abschnitt **Zertifikat erneuern**).
4. Erreichbarkeit und Zertifikat prüfen:

   ```powershell
   curl.exe -I https://weverein.example.com
   curl.exe -fsS https://weverein.example.com/api/health/ready
   ```

   Im Browser muss die Verbindung ohne Zertifikatswarnung angezeigt werden; der angezeigte Aussteller ist Let's Encrypt.

## Zertifikat erneuern
Let's-Encrypt-Zertifikate sind 90 Tage gültig. `acme.sh` prüft bei `--renew` beziehungsweise `--cron` regelmäßig und verlängert das Zertifikat, wenn es fällig ist. WeVerein lädt die PFX-Datei nur beim Start des Webserver-Containers; deshalb müssen nach einer Verlängerung die PFX-Datei neu erzeugt und der Web-Container neu erstellt werden. Eine automatische Zertifikatsverlängerung ist nicht Bestandteil von WeVerein.

### Manuell
1. In PowerShell die Erneuerung anstoßen. Das Hilfsskript nutzt die in `%USERPROFILE%\.acme.sh\account.conf` gespeicherten IONOS-Zugangsdaten und ersetzt die PFX-Datei am angegebenen Pfad:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\New-WeVereinAcmeCertificate.ps1 `
       -Domain weverein.example.com -Email admin@example.com `
       -PfxPath C:\WeVerein\certs\site.pfx -Renew
   ```

   Das PFX-Kennwort wird verdeckt abgefragt, sofern nicht `-PfxPasswordFile` angegeben ist. Ist das Zertifikat noch nicht fällig, gibt `acme.sh` den Hinweis aus und das Skript exportiert die bestehende PFX-Datei erneut.

2. In PowerShell den Web-Container mit dem Zertifikatskennwort neu erstellen:

   ```powershell
   $env:TLS_CERT_PASSWORD = '<pfx-kennwort>'
   try {
       docker compose -p weverein --env-file C:\WeVerein\.env `
           -f C:\WeVerein\docker-compose.deploy.yml `
           -f C:\WeVerein\docker-compose.deploy.https.yml `
           up -d --force-recreate web
   }
   finally {
       Remove-Item Env:TLS_CERT_PASSWORD -ErrorAction SilentlyContinue
   }
   ```

3. Gültigkeit prüfen:

   ```powershell
   curl.exe -fsS https://weverein.example.com/api/health/ready
   ```

### Automatisch mit der Windows-Aufgabenplanung
1. Lokale Hilfsskripte außerhalb des Repositorys anlegen, zum Beispiel unter `C:\WeVerein\certs`. Die PFX-Kennwortdatei erhält NTFS-Berechtigungen ausschließlich für das ausführende Windows-Konto und Administratoren.
2. `New-WeVereinAcmeCertificate.ps1` in einen festen Ordner kopieren, weil der Pfad des entpackten Installationspakets sich später ändern kann:

   ```powershell
   Copy-Item .\New-WeVereinAcmeCertificate.ps1 C:\WeVerein\certs\New-WeVereinAcmeCertificate.ps1
   ```

3. `C:\WeVerein\certs\pfx-password.txt` mit dem PFX-Kennwort anlegen. Das Kennwort wird von `New-WeVereinAcmeCertificate.ps1 -PfxPasswordFile` und vom folgenden `C:\WeVerein\certs\recreate-web.ps1` gelesen:

   ```powershell
   $ErrorActionPreference = 'Stop'
   $env:TLS_CERT_PASSWORD = (Get-Content -Raw -LiteralPath 'C:\WeVerein\certs\pfx-password.txt').Trim()
   try {
       docker compose -p weverein --env-file C:\WeVerein\.env `
           -f C:\WeVerein\docker-compose.deploy.yml `
           -f C:\WeVerein\docker-compose.deploy.https.yml `
           up -d --force-recreate web
   }
   finally {
       Remove-Item Env:TLS_CERT_PASSWORD -ErrorAction SilentlyContinue
   }
   ```

4. `C:\WeVerein\certs\renew-weverein-cert.ps1` legt den Ablauf fest:

   ```powershell
   $ErrorActionPreference = 'Stop'
   & 'C:\WeVerein\certs\New-WeVereinAcmeCertificate.ps1' `
       -Domain 'weverein.example.com' -Email 'admin@example.com' `
       -PfxPath 'C:\WeVerein\certs\site.pfx' -Renew `
       -PfxPasswordFile 'C:\WeVerein\certs\pfx-password.txt'
   & 'C:\WeVerein\certs\recreate-web.ps1'
   ```

5. In der Windows-Aufgabenplanung eine tägliche Aufgabe anlegen, die unter demselben Windows-Konto läuft, unter dem `acme.sh` installiert wurde (`%USERPROFILE%\.acme.sh` liegt in dessen Benutzerprofil):
   - **Programm:** `powershell.exe`
   - **Argumente:** `-NoProfile -ExecutionPolicy Bypass -File C:\WeVerein\certs\renew-weverein-cert.ps1`
   - **Startordner:** `C:\WeVerein\certs`
6. Nach dem ersten manuellen Lauf der Aufgabe die Containerprotokolle und die Zertifikatsgültigkeit prüfen.

## Sicherheit und Ablage
- Der IONOS-API-Key, das PFX-Kennwort und die PFX-Datei gehören weder ins GitHub-Repository noch in Issues, Wiki-Seiten, Workflow-Dateien oder Release-Pakete. `*.pfx` ist in `.gitignore` und `.dockerignore` bereits ausgeschlossen.
- GitHub Actions oder andere CI-Dienste werden für die Zertifikatsausstellung nicht benötigt.
- Das Hilfsskript reicht PFX-Kennwort und IONOS-Zugangsdaten ausschließlich über die Prozessumgebung an Git Bash und stellt die vorherigen Werte danach wieder her. Es schreibt sie nicht in die WeVerein-Konfiguration oder in Protokolle.
- `acme.sh` installiert sich unter `%USERPROFILE%\.acme.sh` und speichert die IONOS-Zugangsdaten in `%USERPROFILE%\.acme.sh\account.conf`. Der Benutzerordner ist entsprechend zu schützen.
- Das PFX-Kennwort steht in der Umgebung des Webserver-Containers, damit der Container nach einem Neustart des Rechners selbstständig startet. Personen mit Docker-Zugriff auf dem Rechner können es auslesen; dies ist in der [Installationsanleitung Docker](installationsanleitung-docker.md) beschrieben.
- Die PFX-Datei wird im Webserver-Container schreibgeschützt nach `/certs/site.pfx` eingebunden und beim Start nach `/etc/nginx/tls` entpackt.

## Wenn etwas nicht klappt
| Meldung oder Beobachtung | Ursache | Vorgehen |
|---|---|---|
| `Git fuer Windows mit Git Bash ist erforderlich.` | Git ist nicht installiert oder wurde nicht gefunden | Git installieren beziehungsweise die angebotene Installation über `winget` ausführen und die PowerShell neu starten |
| `acme.sh ist mit Exit-Code ... fehlgeschlagen.` | Kein Internetzugang, DNS-01 fehlgeschlagen oder falsche IONOS-Angaben | Internetverbindung, Git Bash und API-Key prüfen; acme.sh-Ausgabe darüber beachten |
| `Die PFX-Datei existiert bereits` | Am Zielpfad liegt bereits eine PFX-Datei und weder `-Renew` noch `-Force` wurde angegeben | Anderen Pfad wählen oder für eine bewusste Erneuerung `-Renew` verwenden |
| `Resolve-DnsName` liefert nicht die erwartete öffentliche IP | A-Record fehlt, zeigt auf eine alte IP oder die Zone liegt nicht bei IONOS | A-Record und Nameserver der Domain prüfen, TTL abwarten, bei dynamischer IP den Record aktualisieren |
| `You didn't specify an IONOS api prefix and secret yet.` | `IONOS_PREFIX` oder `IONOS_SECRET` fehlt in der Shell | Beide Variablen beziehungsweise die verdeckte Abfrage des Skripts verwenden und den Befehl wiederholen |
| `IONOS Public Prefix` oder `IONOS Secret` enthält ungültige Zeichen | Beim Einfügen wurden beispielsweise Steuerzeichen übernommen. Das Skript entfernt Leerraum am Rand und prüft vor dem Start von Git Bash auf druckbare ASCII-Zeichen ohne Leerzeichen. | Beide Teile einzeln einfügen, in der klassischen Windows-Konsole gegebenenfalls per Rechtsklick. Auch `IONOS_PREFIX` und `IONOS_SECRET` prüfen, falls die Abfrage entfällt. |
| `Cannot find this domain in your IONOS account.` | Falscher API-Key oder die Zone wird nicht im IONOS-Konto verwaltet | API-Key und Nameserver der Domain prüfen |
| DNS-01-Validierung schlägt fehl | API-Key ohne Schreibrecht, IONOS-API nicht erreichbar oder DNS-Verzögerung | API-Key in IONOS prüfen, `_acme-challenge`-TXT-Record kurz beobachten und Befehl wiederholen |
| `Kein vorhandenes Zertifikat fuer ... in ...` | `-Renew` wurde verwendet, bevor das Zertifikat ausgestellt wurde | Zuerst ohne `-Renew` ausstellen |
| `Das Zertifikat konnte nicht geladen werden` oder `Das TLS-Zertifikat konnte nicht geladen werden. Pfad und Kennwort prüfen.` | PFX-Pfad oder Kennwort falsch oder PFX ohne privaten Schlüssel | PFX-Prüfung aus dem Abschnitt **Zertifikat mit acme.sh ausstellen** wiederholen; `TLS_CERT_FILE` und Kennwort prüfen |
| `https://weverein.example.com` ist von außen nicht erreichbar, lokal aber schon | Portweiterleitung, Firewall oder fehlende öffentliche IP (CGNAT/DS-Lite) | Router-Portfreigabe, Windows-Firewall, öffentliche IP und Anschlusstyp prüfen |
| Browser zeigt nach der Erneuerung noch das alte Zertifikat | PFX-Datei wurde nicht ersetzt oder der Web-Container nicht neu erstellt | PFX-Kopie erneuern und Web-Container mit dem Zertifikatskennwort neu erstellen; Gültigkeit mit `NotAfter` prüfen |

## Querverweise
- [Installationsanleitung Docker](installationsanleitung-docker.md): Installation, HTTPS-Konfiguration und selbstsigniertes Zertifikat für interne Netze
- [Betriebshandbuch](betriebshandbuch.md): Updates, Sicherung, Wiederherstellung und Betriebsübergabe
- [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md): Umgang mit Geheimnissen und TLS im Webserver-Container
- [installer/LIESMICH.md](../installer/LIESMICH.md): Schritte für Betreiber:innen bei Installation und Aktualisierung
