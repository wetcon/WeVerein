# WeVerein bereitstellen und veröffentlichen

## Meta
- **Stand:** 2026-12-27
- **Bezug:** `installer/`, `scripts/New-InstallerPackage.ps1`, `.github/workflows/release.yml`, `tests/installer/Test-Installer.ps1`, `code/backend/WeVerein.Api/Program.cs`, `code/backend/WeVerein.Api/Dockerfile`, `code/frontend/Dockerfile`, `code/frontend/docker-entrypoint.sh`

> **Geltungsbereich:** Aufbau der Bereitstellung, Erzeugung des Installationspakets und Bereitstellung ohne Installer. Die Schritte für Betreiber:innen stehen in [installer/LIESMICH.md](../installer/LIESMICH.md), der laufende Betrieb im [Betriebshandbuch](betriebshandbuch.md), die Sicherheitsprüfung in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Architektur der Bereitstellung
Die Bereitstellung besteht aus zwei Containern. Das Diagramm zeigt, dass nur der Webserver Ports auf dem Host veröffentlicht und die API ausschließlich im internen Docker-Netz erreichbar ist.

```mermaid
graph TB
    Browser["Browser"] -->|"HTTP/HTTPS"| Web["web (nginx)<br/>Port 8080 intern, optional 8443 TLS"]
    Web -->|"/api Proxy"| Api["api (ASP.NET Core)<br/>Port 8080 intern"]
    Api -->|"EF Core"| Data[("SQLite<br/>/data/{Datenbankdatei}")]
    Api -->|"Online-Backup"| Backups[("Sicherungen<br/>/backup")]
    Api -->|"Data Protection"| Keys[("Volume<br/>weverein-dataprotection")]
```

## Installationspaket
Der Ordner `installer/` enthält alle Dateien, die verteilt werden. `scripts/New-InstallerPackage.ps1` ergänzt `VERSION` und `LICENSE.txt` und erzeugt lokal ein Offline-Paket mit SHA-256-Prüfsumme:

| Paket | Herkunft der Images |
|---|---|
| `WeVerein-Installer-<Version>-Offline.zip` | Ordner `images/` im Paket, geladen mit `docker load` |

Das Release veröffentlicht derzeit ausschließlich das Offline-Paket mit den mitgelieferten Images; Docker-Images werden nicht in eine Registry hochgeladen. Der Installer verwendet Archive unter `images/` (`*.tar`, `*.tar.gz`) vorrangig und greift dann nicht auf die Registry zu. Er prüft, ob die Archive beide Images der Version enthalten. Paket lokal bauen, Ausgabe unter `release/`:

```powershell
.\scripts\New-InstallerPackage.ps1 -Build
```

Namen der Images:

- `ghcr.io/wetcon/weverein-api:<Version>`
- `ghcr.io/wetcon/weverein-web:<Version>`

Beide Images werden für `linux/amd64` gebaut.

## Release veröffentlichen
Das Diagramm zeigt den Ablauf von `.github/workflows/release.yml`. Der Workflow wird manuell auf der Hauptlinie von `main` gestartet und legt den Versionstag erst beim Anlegen des Releases an. Veröffentlicht wird erst, wenn alle Prüfungen bestanden sind. Das Release enthält ausschließlich das Offline-Paket mit den mitgelieferten Docker-Images.

```mermaid
flowchart TD
    Start(["Workflow auf main manuell starten"]) --> Version{"Auf main, Version gültig,<br/>Tag und Release noch nicht vorhanden?"}
    Version -- nein --> Abbruch(["Abbruch ohne Veröffentlichung"])
    Version -- ja --> Tests{"Tests aus ci.yml<br/>bestanden?"}
    Tests -- nein --> Abbruch
    Tests -- ja --> Build["Images bauen und<br/>Offline-Paket erstellen"]
    Build --> Pruefung{"Test-Installer.ps1<br/>bestanden?"}
    Pruefung -- nein --> Abbruch
    Pruefung -- ja --> Release(["GitHub-Release mit Offline-Paket<br/>und Versionstag v‹Version›"])
```

1. Den Pull Request für Version und Änderungsprotokoll nach bestandenen Prüfungen zusammenführen. Die gewünschte Version in `code/backend/WeVerein.Api/Properties/AssemblyInfo.cs` am freizugebenden Commit der Hauptlinie von `main` kontrollieren.
2. Den Workflow auf `main` manuell starten, in GitHub unter **Actions → Release → Run workflow** oder per CLI:

   ```powershell
   gh workflow run release.yml --repo wetcon/WeVerein --ref main
   ```

   Der Workflow prüft, dass er auf `main` läuft und der Commit zur Hauptlinie gehört, liest die Version aus `AssemblyInfo.cs` und bricht ab, wenn der Versionstag `v<Version>` oder das Release bereits existiert. Ein manuell gepushter Tag startet den Workflow nicht.
3. Das Release enthält das Offline-Paket `WeVerein-Installer-<Version>-Offline.zip` samt Prüfsumme und legt den Versionstag `v<Hauptversion>.<Nebenversion>.<Patchversion>` (zum Beispiel `v1.0.24`) am geprüften Commit an. Docker-Images werden derzeit nicht nach ghcr.io hochgeladen.

`tests/installer/Test-Installer.ps1` prüft mit lokal vorhandenen Images Installation, Anmeldung, Sicherung, Aktualisierung, Rücknahme und Deinstallation, jeweils ohne und mit HTTPS:

```powershell
docker build -f code/backend/WeVerein.Api/Dockerfile -t weverein-test/weverein-api:1.0.0 .
docker build -f code/frontend/Dockerfile -t weverein-test/weverein-web:1.0.0 .
.\tests\installer\Test-Installer.ps1 -ImagePrefix weverein-test -Version 1.0.0
```

## Bereitstellung ohne Installer
Die Vorlage `.env.example` als `.env` kopieren und anpassen. Für den ersten Start mit leerer Datenbank müssen die drei `BOOTSTRAP_*`-Umgebungsvariablen in der PowerShell-Sitzung gesetzt sein; sonst verweigert die Anwendung im Produktionsmodus den Start.

```powershell
docker compose -p weverein --env-file .env -f docker-compose.deploy.yml up -d --wait
```

Bei HTTPS zusätzlich `-f docker-compose.deploy.https.yml` angeben und `TLS_CERT_PASSWORD` als Umgebungsvariable setzen. Ein selbstsigniertes Zertifikat samt PFX- und CER-Datei erzeugt `installer/New-WeVereinCertificate.ps1`; die Datei eignet sich für Tests und interne Netze.

## Konfiguration
Die Datei `.env` im Installationsordner ist die einzige Konfigurationsquelle und enthält keine Kennwörter.

| Schlüssel | Bedeutung |
|---|---|
| `WEVEREIN_PROJECT_NAME` | Name des Compose-Projekts, den der Installer verwendet. |
| `WEVEREIN_IMAGE_PREFIX`, `WEVEREIN_VERSION` | Herkunft und Version der Images. |
| `HTTP_BIND`, `HTTPS_BIND` | Netzwerkadresse der Ports. Ohne HTTPS ist HTTP an `127.0.0.1` gebunden, weil die Anmeldung von anderen Geräten HTTPS verlangt. Für einen Reverse Proxy auf einem anderen Rechner wird `HTTP_BIND` angepasst. |
| `HTTP_PORT`, `HTTPS_PORT` | Externe Ports des Webservers. |
| `DATA_DIRECTORY`, `DATABASE_FILE_NAME`, `BACKUP_DIRECTORY` | Host-Ordner für die Datenbank, Dateiname der SQLite-Datenbank und Host-Ordner für Sicherungen. Der Installer fragt Datenverzeichnis und Dateinamen (Endung `.db`, ohne Pfadangabe) ab. |
| `BACKUP_*` | Werte des Abschnitts `Backup` der API-Konfiguration. |
| `TLS_CERT_FILE` | Host-Pfad der PFX-Datei bei HTTPS. |

Das Zertifikatskennwort steht in der Umgebung des Webserver-Containers, damit dieser nach einem Neustart des Rechners selbstständig startet. Personen mit Docker-Zugriff auf dem Rechner können es lesen. Die Erstzugangsdaten entfernt der Installer nach der Einrichtung aus dem API-Container.

Nach Änderungen an `.env` die Container mit dem Befehl aus „Bereitstellung ohne Installer“ neu erzeugen.

## Wenn etwas nicht klappt
| Meldung | Vorgehen |
|---|---|
| `Docker laeuft nicht.` | Docker Desktop starten und den Installer erneut ausführen. |
| `Die Docker-Images konnten nicht geladen werden.` | Internetverbindung prüfen; bei privaten Images mit `docker login ghcr.io` anmelden. |
| `Der Port ... ist bereits belegt.` | Einen anderen freien Port angeben. |
| `Das Zertifikat konnte nicht geladen werden` | Pfad und Kennwort der PFX-Datei prüfen. |
| `Installation fehlgeschlagen` | Die davor ausgegebenen Containerprotokolle prüfen. Container und Konfiguration wurden entfernt, das Datenverzeichnis bleibt erhalten. |
