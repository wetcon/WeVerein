# Installationsanleitung Docker

## Meta
- **Stand:** 2026-12-27
- **Bezug:** `installer/`, `scripts/New-InstallerPackage.ps1`, `.github/workflows/release.yml`, `tests/installer/Test-Installer.ps1`, `tests/installer/Test-AcmeCertificate.ps1`, `code/backend/WeVerein.Api/Program.cs`, `code/backend/WeVerein.Api/Dockerfile`, `code/frontend/Dockerfile`, `code/frontend/docker-entrypoint.sh`

> **Geltungsbereich:** Aufbau, Installationspaket, Betrieb ohne Installer und Fehlerbehebung der Docker-Bereitstellung. Die Variante Windows-Dienst steht in der [Installationsanleitung Windows-Dienst](installationsanleitung-windows-dienst.md), die Übersicht beider Varianten in [Installationsanleitungen](installationsanleitung.md). Betreiberhinweise stehen in [installer/LIESMICH.md](../installer/LIESMICH.md), der laufende Betrieb im [Betriebshandbuch](betriebshandbuch.md), die Sicherheitsprüfung in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Architektur der Bereitstellung
Die Docker-Bereitstellung besteht aus zwei Containern. Das Diagramm zeigt, dass nur der Webserver Ports auf dem Host veröffentlicht und die API ausschließlich im internen Docker-Netz erreichbar ist.

```mermaid
graph TB
    Browser["Browser"] -->|"HTTP/HTTPS"| Web["web (nginx)<br/>Port 8080 intern, optional 8443 TLS"]
    Web -->|"/api Proxy"| Api["api (ASP.NET Core)<br/>Port 8080 intern"]
    Api -->|"EF Core"| Data[("SQLite<br/>/data/{Datenbankdatei}")]
    Api -->|"Online-Backup"| Backups[("Sicherungen<br/>/backup")]
    Api -->|"Data Protection"| Keys[("Volume<br/>weverein-dataprotection")]
```

## Installationspaket
Der Ordner `installer/` enthält alle Dateien, die für die Docker-Variante verteilt werden. `scripts/New-InstallerPackage.ps1` ergänzt `VERSION` und `LICENSE.txt` und erzeugt lokal ein Offline-Paket mit SHA-256-Prüfsumme:

| Paket | Herkunft der Images |
|---|---|
| `WeVerein-Installer-<Version>-Offline.zip` | Ordner `images/` im Paket, geladen mit `docker load` |

Docker-Images werden nicht in eine Registry hochgeladen. Der Installer verwendet Archive unter `images/` (`*.tar`, `*.tar.gz`) vorrangig und greift dann nicht auf die Registry zu. Er prüft, ob die Archive beide Images der Version enthalten. Paket lokal bauen, Ausgabe unter `release/`:

```powershell
.\scripts\New-InstallerPackage.ps1 -Build
```

Namen der Images:

- `ghcr.io/wetcon/weverein-api:<Version>`
- `ghcr.io/wetcon/weverein-web:<Version>`

Beide Images werden für `linux/amd64` gebaut.

## Release veröffentlichen
Die Veröffentlichung beider Installationsvarianten erfolgt gemeinsam über `.github/workflows/release.yml`. Dieses Diagramm zeigt den Ablauf für die Docker-Variante; die Windows-Dienst-Variante wird im selben Workflow auf einem Windows-Buildrunner erstellt und im selben GitHub-Release veröffentlicht (siehe [Installationsanleitung Windows-Dienst](installationsanleitung-windows-dienst.md)). Der Workflow wird manuell auf der Hauptlinie von `main` gestartet und legt den Versionstag erst beim Anlegen des Releases an.

```mermaid
flowchart TD
    Start(["Workflow auf main manuell starten"]) --> Version{"Auf main, Version gültig,<br/>Tag und Release noch nicht vorhanden?"}
    Version -- nein --> Abbruch(["Abbruch ohne Veröffentlichung"])
    Version -- ja --> Tests{"Tests aus ci.yml<br/>bestanden?"}
    Tests -- nein --> Abbruch
    Tests -- ja --> Images["Docker-Images bauen und<br/>Offline-Paket erstellen"]
    Images --> Pruefung{"Test-Installer.ps1<br/>bestanden?"}
    Pruefung -- nein --> Abbruch
    Pruefung -- ja --> Release(["GitHub-Release mit Offline-Paket,<br/>Windows-Dienst-Setup und Versionstag"])
```

1. Den Pull Request für Version und Änderungsprotokoll nach bestandenen Prüfungen zusammenführen. Die gewünschte Version in `code/backend/WeVerein.Api/Properties/AssemblyInfo.cs` am freizugebenden Commit der Hauptlinie von `main` kontrollieren.
2. Den Workflow auf `main` manuell starten, in GitHub unter **Actions → Release → Run workflow** oder per CLI:

   ```powershell
   gh workflow run release.yml --repo wetcon/WeVerein --ref main
   ```

   Der Workflow prüft, dass er auf `main` läuft und der Commit zur Hauptlinie gehört, liest die Version aus `AssemblyInfo.cs` und bricht ab, wenn der Versionstag `v<Version>` oder das Release bereits existiert. Ein manuell gepushter Tag startet den Workflow nicht.
3. Das Release enthält das Offline-Paket `WeVerein-Installer-<Version>-Offline.zip` samt Prüfsumme und zusätzlich `WeVerein-Setup-<Version>.exe` samt Prüfsumme für die Windows-Dienst-Variante. Es legt den Versionstag `v<Hauptversion>.<Nebenversion>.<Patchversion>` (zum Beispiel `v1.0.24`) am geprüften Commit an. Docker-Images werden nicht nach ghcr.io hochgeladen.

`tests/installer/Test-Installer.ps1` prüft mit lokal vorhandenen Images Installation, Anmeldung, Sicherung, Aktualisierung, Rücknahme und Deinstallation, jeweils ohne und mit HTTPS:

```powershell
docker build -f code/backend/WeVerein.Api/Dockerfile -t weverein-test/weverein-api:1.0.0 .
docker build -f code/frontend/Dockerfile -t weverein-test/weverein-web:1.0.0 .
.\tests\installer\Test-Installer.ps1 -ImagePrefix weverein-test -Version 1.0.0
```

## Installation mit dem Installer
Voraussetzungen sind Windows mit PowerShell, laufendes Docker Desktop mit Compose-Erweiterung und ein freier Port. Das ZIP-Archiv vollständig entpacken und im entpackten Ordner ausführen:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-WeVerein.ps1
```

Der Installer fragt HTTP-Port, HTTPS-Port oder abgeschaltetes HTTPS, Zertifikatsdatei und Kennwort, Daten- und Sicherungsordner, Vereinsname, Administratorkonto, Sicherungseinstellungen sowie auf Wunsch die Erzeugung eines VAPID-Schlüsselpaars für Web Push samt Kontaktadresse ab. Die Schlüsselerzeugung benötigt weder Node.js noch npm, npx oder Internetzugang; die Anwendung erzeugt das Schlüsselpaar beim Erststart und speichert den privaten Schlüssel verschlüsselt in der Datenbank. Er prüft die Eingaben, erstellt `.env` und die Compose-Dateien, startet die Container, prüft `/api/health/ready`, legt das erste Administratorkonto an und prüft eine erste Sicherung.

- Standardordner ist `C:\WeVerein`; ein anderer Ordner wird mit `-InstallDirectory D:\WeVerein` angegeben.
- Mit HTTPS leitet der HTTP-Port auf den HTTPS-Port um; ohne HTTPS ist WeVerein nur auf dem Installationsrechner erreichbar.
- Schlägt die Einrichtung fehl, entfernt der Installer die Container und die erzeugten Bereitstellungsdateien; Daten- und Sicherungsordner bleiben erhalten.
- Eine Aktualisierung erfolgt mit dem Paket der neuen Version und `-Update`; der Installer sichert Datenbank und Konfiguration nach `vor-update-<Zeitpunkt>` und nimmt bei einem Fehler die vorherige Version samt Daten zurück.
- Eine Deinstallation erfolgt mit `-Uninstall`; Daten- und Sicherungsordner bleiben erhalten.

## Bereitstellung ohne Installer
Die Vorlage `.env.example` als `.env` kopieren und anpassen. Für den ersten Start mit leerer Datenbank müssen die drei `BOOTSTRAP_*`-Umgebungsvariablen in der PowerShell-Sitzung gesetzt sein; sonst verweigert die Anwendung im Produktionsmodus den Start. Optional aktivieren `Bootstrap__WebPushGenerateKeyPair=true` und `Bootstrap__WebPushSubject=mailto:...` die einmalige VAPID-Schlüsselerzeugung beim Erststart.

```powershell
docker compose -p weverein --env-file .env -f docker-compose.deploy.yml up -d --wait
```

Bei HTTPS zusätzlich `-f docker-compose.deploy.https.yml` angeben und `TLS_CERT_PASSWORD` als Umgebungsvariable setzen. Ein selbstsigniertes Zertifikat samt PFX- und CER-Datei erzeugt `installer/New-WeVereinCertificate.ps1`; die Datei eignet sich für Tests und interne Netze. Für ein öffentliches Let's-Encrypt-Zertifikat einer IONOS-Subdomain erzeugt `installer/New-WeVereinAcmeCertificate.ps1` die PFX-Datei über `acme.sh` und DNS-01; die Schritte stehen in [TLS-Zertifikat über IONOS und acme.sh](tls-zertifikat-ionos-acme-sh.md).

## Konfiguration
Die Datei `.env` im Installationsordner ist die einzige Konfigurationsquelle der Docker-Bereitstellung und enthält keine Kennwörter.

| Schlüssel | Bedeutung |
|---|---|
| `WEVEREIN_PROJECT_NAME` | Name des Compose-Projekts, den der Installer verwendet. |
| `WEVEREIN_IMAGE_PREFIX`, `WEVEREIN_VERSION` | Herkunft und Version der Images. |
| `HTTP_BIND`, `HTTPS_BIND` | Netzwerkadresse der Ports. Ohne HTTPS ist HTTP standardmäßig an `127.0.0.1` gebunden; für Zugriff von anderen Geräten HTTPS aktivieren oder `HTTP_BIND` bewusst auf eine LAN-Adresse setzen und die unverschlüsselte Übertragung berücksichtigen. Für einen Reverse Proxy auf einem anderen Rechner wird `HTTP_BIND` angepasst. |
| `HTTP_PORT`, `HTTPS_PORT` | Externe Ports des Webservers. |
| `DATA_DIRECTORY`, `DATABASE_FILE_NAME`, `BACKUP_DIRECTORY` | Host-Ordner für die Datenbank, Dateiname der SQLite-Datenbank und Host-Ordner für Sicherungen. Der Installer fragt Datenverzeichnis und Dateinamen (Endung `.db`, ohne Pfadangabe) ab. |
| `BACKUP_*` | Werte des Abschnitts `Backup` der API-Konfiguration. |
| `TLS_CERT_FILE` | Host-Pfad der PFX-Datei bei HTTPS. |

Das Zertifikatskennwort steht in der Umgebung des Webserver-Containers, damit dieser nach einem Neustart des Rechners selbstständig startet. Personen mit Docker-Zugriff auf dem Rechner können es lesen. Die Erstzugangsdaten entfernt der Installer nach der Einrichtung aus dem API-Container.

Nach Änderungen an `.env` die Container mit dem Befehl aus „Bereitstellung ohne Installer“ neu erzeugen.

## Wiederherstellung
Die Wiederherstellung ist nicht Bestandteil der Anwendung. Für die Docker-Variante Container stoppen, `installer/Restore-WeVereinBackup.ps1` mit Sicherungsdatei und Datenbankpfad ausführen und die Container wieder starten. Die Einzelheiten stehen im [Betriebshandbuch](betriebshandbuch.md#sicherung-und-wiederherstellung).

## Wenn etwas nicht klappt
| Meldung | Vorgehen |
|---|---|
| `Docker laeuft nicht.` | Docker Desktop starten und den Installer erneut ausführen. |
| `Die Docker-Images konnten nicht geladen werden.` | Internetverbindung prüfen; bei privaten Images mit `docker login ghcr.io` anmelden. |
| `Der Port ... ist bereits belegt.` | Einen anderen freien Port angeben. |
| `Das Zertifikat konnte nicht geladen werden` | Pfad und Kennwort der PFX-Datei prüfen. |
| `Installation fehlgeschlagen` | Die davor ausgegebenen Containerprotokolle prüfen. Container und Konfiguration wurden entfernt, das Datenverzeichnis bleibt erhalten. |
