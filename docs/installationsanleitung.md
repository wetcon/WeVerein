# WeVerein bereitstellen und veröffentlichen

## Meta
- **Stand:** 2026-12-24
- **Bezug:** `installer/`, `scripts/New-InstallerPackage.ps1`, `.github/workflows/release.yml`, `tests/installer/Test-Installer.ps1`, `code/backend/WeVerein.Api/Program.cs`, `code/backend/WeVerein.Api/Dockerfile`, `code/frontend/Dockerfile`, `code/frontend/docker-entrypoint.sh`

> **Geltungsbereich:** Aufbau der Bereitstellung, Erzeugung des Installationspakets und Bereitstellung ohne Installer. Die Schritte für Betreiber:innen stehen in [installer/LIESMICH.md](../installer/LIESMICH.md), der laufende Betrieb im [Betriebshandbuch](betriebshandbuch.md), die Sicherheitsprüfung in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Architektur der Bereitstellung
Die Bereitstellung besteht aus zwei Containern. Das Diagramm zeigt, dass nur der Webserver Ports auf dem Host veröffentlicht und die API ausschließlich im internen Docker-Netz erreichbar ist.

```mermaid
graph TB
    Browser["Browser"] -->|"HTTP/HTTPS"| Web["web (nginx)<br/>Port 8080 intern, optional 8443 TLS"]
    Web -->|"/api Proxy"| Api["api (ASP.NET Core)<br/>Port 8080 intern"]
    Api -->|"EF Core"| Data[("SQLite<br/>/data/deinverein.db")]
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
Das Diagramm zeigt den Ablauf von `.github/workflows/release.yml`. Veröffentlicht wird erst, wenn alle Prüfungen bestanden sind. Das Release enthält ausschließlich das Offline-Paket mit den mitgelieferten Docker-Images.

```mermaid
flowchart TD
    Start(["Tag v‹Version› setzen"]) --> Version{"Commit auf main, Version gültig<br/>und noch nicht veröffentlicht?"}
    Version -- nein --> Abbruch(["Abbruch ohne Veröffentlichung"])
    Version -- ja --> Tests{"Tests aus ci.yml<br/>bestanden?"}
    Tests -- nein --> Abbruch
    Tests -- ja --> Build["Images bauen und<br/>Offline-Paket erstellen"]
    Build --> Pruefung{"Test-Installer.ps1<br/>bestanden?"}
    Pruefung -- nein --> Abbruch
    Pruefung -- ja --> Release(["GitHub-Release mit Offline-Paket"])
```

1. Den Pull Request für Version und Änderungsprotokoll nach bestandenen Prüfungen zusammenführen. Die gewünschte Version in `code/backend/WeVerein.Api/Properties/AssemblyInfo.cs` am freizugebenden Commit kontrollieren.
2. Als Repository-Administrator den vollständigen Tag `v<Hauptversion>.<Nebenversion>.<Patchversion>` (zum Beispiel `v1.0.22`) auf den geprüften Commit der Hauptlinie von `main` setzen und einzeln pushen. Ein unvollständiger Tag wie `v1.0` startet den Release-Workflow nicht. Vorher die Commit-ID prüfen: Die Regeln verhindern nachträgliche Änderungen und Löschungen von Versionstags. Der Workflow prüft die Hauptlinie und gleicht die Version exakt mit dem Tag ab.
3. Das Release enthält das Offline-Paket `WeVerein-Installer-<Version>-Offline.zip` samt Prüfsumme. Docker-Images werden derzeit nicht nach ghcr.io hochgeladen.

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

Bei HTTPS zusätzlich `-f docker-compose.deploy.https.yml` angeben und `TLS_CERT_PASSWORD` als Umgebungsvariable setzen.

## Konfiguration
Die Datei `.env` im Installationsordner ist die einzige Konfigurationsquelle und enthält keine Kennwörter.

| Schlüssel | Bedeutung |
|---|---|
| `WEVEREIN_PROJECT_NAME` | Name des Compose-Projekts, den der Installer verwendet. |
| `WEVEREIN_IMAGE_PREFIX`, `WEVEREIN_VERSION` | Herkunft und Version der Images. |
| `HTTP_BIND`, `HTTPS_BIND` | Netzwerkadresse der Ports. Ohne HTTPS ist HTTP an `127.0.0.1` gebunden, weil die Anmeldung von anderen Geräten HTTPS verlangt. Für einen Reverse Proxy auf einem anderen Rechner wird `HTTP_BIND` angepasst. |
| `HTTP_PORT`, `HTTPS_PORT` | Externe Ports des Webservers. |
| `DATA_DIRECTORY`, `BACKUP_DIRECTORY` | Host-Ordner für Datenbank und Sicherungen. |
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
