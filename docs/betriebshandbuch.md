# Betriebshandbuch

## Meta
- **Stand:** 2027-01-02
- **Bezug:** `code/backend/WeVerein.Api/Program.cs`, `Services/BackupService.cs`, `Services/DeploymentConfiguration.cs`, `Controllers/HealthController.cs`, `installer/Install-WeVerein.ps1`, `installer/Restore-WeVereinBackup.ps1`, `installer/docker-compose.deploy.yml`, `installer-windows-service/WeVereinSetup.iss`, `installer-windows-service/WeVerein.Service.ps1`, `installer-windows-service/WeVerein.Service.Helpers.ps1`, `docs/installationsanleitung.md`, `docs/installationsanleitung-docker.md`, `docs/installationsanleitung-windows-dienst.md`

## Zweck
Dieses Handbuch beschreibt den laufenden Betrieb einer WeVerein-Instanz: Überwachung, Updates, Sicherung, Wiederherstellung, Umgang mit Ausfällen externer Dienste und Betriebsübergabe. Die Installation steht in der [Übersicht der Installationsanleitungen](installationsanleitung.md), für die Docker-Variante in der [Installationsanleitung Docker](installationsanleitung-docker.md) und für die Windows-Dienst-Variante in der [Installationsanleitung Windows-Dienst](installationsanleitung-windows-dienst.md).

## Betriebsüberwachung
| Prüfung | Endpunkt oder Datei | Erwartung |
|---|---|---|
| Webserver erreichbar (Docker) | `http://<host>:<port>/healthz` | HTTP 200 mit `ok` |
| Anwendung läuft | `GET /api/health` | HTTP 200, Status `ok`, Version und Zeitpunkt |
| Datenbank bereit | `GET /api/health/ready` | HTTP 200, Status `ready`, `database: true`; bei Datenbankfehler HTTP 503 |
| Container-Zustand (Docker) | Docker Healthcheck für `api` und `web` | `healthy` |
| Dienstzustand (Windows-Dienst) | `Get-Service -Name WeVerein` | Status `Running` |
| Dienstereignisse (Windows-Dienst) | Windows-Ereignisprotokoll, Quelle `WeVerein` | Start, Stopp und Fehler ohne Zugangsdaten |
| Betriebsprotokoll Sicherung | Tabelle `OperationAuditEntries` in der SQLite-Datenbank | Einträge zu `BackupStarted`, `BackupCompleted`, `BackupFailed` |
| Sicherungsläufe | Tabelle `BackupRuns` und Sicherungsordner | Status, Prüfsumme, Größe, Ablaufdatum und Datei vorhanden |
| Anwendungsprotokolle (Docker) | Standardausgabe der Container (`docker compose logs api web`) | Fehler ohne Zugangsdaten, Zertifikatskennwörter oder Sicherungsinhalte |

Die Health-Endpunkte sind ohne Anmeldung erreichbar und liefern ausschließlich Status, Version, Zeitpunkt und Umgebung. Sie geben keine Mitglieds-, Bank- oder Sicherungsdaten preis.

Beispiel für eine externe Überwachung mit `curl`:
```powershell
curl.exe -fsS http://localhost:8080/api/health/ready
```

In der Windows-Dienst-Variante ist `/api/health/ready` bei aktivem HTTPS unter `https://127.0.0.1:<HTTPS-Port>/api/health/ready` oder im LAN unter `https://<host>:<HTTPS-Port>/api/health/ready` erreichbar; der HTTP-Endpunkt leitet auf HTTPS um. Ohne HTTPS gilt `http://127.0.0.1:<HTTP-Port>/api/health/ready` beziehungsweise `http://<host>:<HTTP-Port>/api/health/ready`.

## Updates mit Migration
1. Vor jedem Update eine aktuelle Sicherung prüfen. Der Sicherungsdienst legt Dateien im konfigurierten Sicherungsordner ab; zusätzlich kann der Betreiber die Datenbankdatei im Wartungsfenster sichern.
2. Datenbank und Data-Protection-Schlüssel nicht löschen. In der Docker-Variante liegen die Schlüssel im Volume `weverein-dataprotection`, in der Windows-Dienst-Variante unter `{Datenordner}\keys`. Sie werden für verschlüsselte SMTP-Passwörter und Sitzungen benötigt.
3. Docker-Variante: Installationspaket der neuen Version entpacken und daraus den Installer starten:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\Install-WeVerein.ps1 -InstallDirectory C:\WeVerein -Update
   ```
   Der Installer lädt die Images, kopiert Datenbank und Konfiguration nach `vor-update-<Zeitpunkt>` in den Sicherungsordner und startet die neue Version. Bei HTTPS fragt er das Zertifikatskennwort ab. Startet die neue Version nicht, stellt er die vorherige Version und deren Daten wieder her.
4. Windows-Dienst-Variante: `WeVerein-Setup-<Version>.exe` der neuen Version starten und die Aktion „Installation aktualisieren“ wählen. Das Setup stoppt den Dienst, sichert Datenbank (inklusive WAL- und SHM-Dateien) und Konfiguration nach `vor-update-<Zeitpunkt>`, ersetzt die Programmdateien, startet den Dienst und prüft `/api/health/ready`. Konfiguration, Data-Protection-Schlüssel, Zertifikat und Dienstkonto bleiben erhalten; die Firewallregeln werden an die Endpunkte der Konfiguration angepasst. Bei einem Fehler stellt das Setup die vorherige Version samt Konfiguration und Datenbank wieder her.
5. Beim Start führt die API die Schema-Migrationen aus (`Database:ApplyMigrationsOnStartup=true`) und meldet danach `/api/health/ready` als `ready`.
6. Nach dem Update Kernabläufe prüfen: Anmeldung, Mitgliederliste, Beiträge, Termine, Dateien, Kursprogramm und Mitgliederbereich. Fehlerursachen stehen im Docker-Fall in den Containerprotokollen (`docker compose logs api web`) und in der Windows-Dienst-Variante im Ereignisprotokoll mit der Quelle `WeVerein`.
7. Bei einem fehlgeschlagenen Update den Dienst beziehungsweise die Container stoppen und die Datenbank gemäß Wiederherstellung zurückspielen. Die Anwendung führt keine automatische Rückwärtsmigration aus.

## Sicherung und Wiederherstellung
Die lokale Datensicherung nutzt die SQLite-Online-Backup-Schnittstelle und legt unverschlüsselte Dateien mit SHA-256-Prüfsumme im konfigurierten Ordner ab. Jede Sicherung ist ein ZIP-Archiv `weverein-*.zip` mit der Datenbank unter ihrem ursprünglichen Dateinamen und den gesicherten Dateien unter `Dateiablage`. Ältere ZIP-Sicherungen enthalten die Datenbank als `datenbank.db`. Der temporäre Datenbank-Snapshot und seine Begleitdateien `-wal` und `-shm` werden nach dem Lauf nach Möglichkeit entfernt. Eine automatische Löschung von Sicherungen erfolgt nicht. Ein Zielordner auf demselben Datenträger wie die Datenbank ist zulässig, wird aber als Ausfallrisiko gemeldet.

### Wiederherstellung durch den Betreiber
Die Wiederherstellung ist bewusst nicht Teil der Anwendung. Das Skript `installer/Restore-WeVereinBackup.ps1` unterstützt den Betreiber außerhalb der Anwendung:

1. Container stoppen (Windows-Dienst-Variante: `Stop-Service -Name WeVerein -Force`):
   ```powershell
   docker compose -p weverein --env-file C:\WeVerein\.env -f C:\WeVerein\docker-compose.deploy.yml stop
   ```
2. Die SHA-256-Prüfsumme des ZIP-Archivs mit der Sicherungsmeldung vergleichen und das Archiv in einen geschützten temporären Ordner entpacken. Danach die entpackte Datenbank wiederherstellen; das Skript akzeptiert eine SQLite-Datei, kein ZIP-Archiv:
   ```powershell
   Get-FileHash C:\WeVerein\backups\weverein-weverein-20261223-120000-....zip -Algorithm SHA256
   # Nur bei übereinstimmender Prüfsumme fortfahren:
   Expand-Archive C:\WeVerein\backups\weverein-weverein-20261223-120000-....zip C:\WeVerein\restore
   .\Restore-WeVereinBackup.ps1 `
     -BackupFile C:\WeVerein\restore\weverein.db `
     -DatabasePath C:\WeVerein\data\weverein.db `
     -Force
   ```
   Den tatsächlichen Namen der entpackten Datenbank verwenden; bei älteren ZIP-Sicherungen ist dies `datenbank.db`. `-Force` überspringt die Rückfrage zur Prüfsumme der entpackten Datenbank, nachdem die Prüfsumme des Archivs geprüft wurde. Die bisherige Datenbank wird mit Zeitstempel als `*.vor-wiederherstellung-<zeitpunkt>.db` gesichert. `-wal`- und `-shm`-Dateien werden ebenfalls mit Zeitstempel beiseitegelegt. In der Windows-Dienst-Variante zeigt `-DatabasePath` auf die konfigurierte Datei im Datenordner; die Sicherungen liegen im konfigurierten Sicherungsordner.
3. Die gesicherte Dateiablage aus demselben Archiv in den konfigurierten Dateiablageordner zurückkopieren. Container beziehungsweise Dienst wieder starten (`Start-Service -Name WeVerein`) und `/api/health/ready` sowie Anmeldung und Datenbestand prüfen.
4. Die Sicherungskopie nach erfolgreicher Prüfung gemäß den betrieblichen Vorgaben aufbewahren oder löschen. Es gibt keine automatische Bereinigung. Wird eine Datenbank aus einer anderen Installation übernommen, muss das SMTP-Passwort in der Administration neu hinterlegt werden, weil die Data-Protection-Schlüssel nicht Teil der Datenbanksicherung sind.

## Ausfall externer Dienste
| Ausfall | Verhalten | Vorgehen |
|---|---|---|
| SMTP-Server nicht erreichbar | Einladungen, Passwort-Reset, Serien-E-Mails, Termineinladungen, Kurs-E-Mails und Sicherungsbenachrichtigungen werden als `Failed` protokolliert; die auslösenden Vorgänge bleiben möglich, sofern sie nicht zwingend eine Zustellung benötigen. | SMTP-Konfiguration prüfen, Erreichbarkeit herstellen, fehlgeschlagene Sendungen erneut auslösen. Die betroffenen Protokolle sind in Email Logs, `NotificationLogs` und `BackupRuns` sichtbar. |
| GitHub Container Registry oder Internet beim Update nicht erreichbar | Der Installer bricht vor dem Stoppen der Container ab; die vorherige Version läuft weiter. | Laufenden Betrieb nicht stoppen; Erreichbarkeit herstellen und Update wiederholen. Vorhandene `.env`, Daten und Data-Protection-Volume bleiben unverändert. |
| GitHub nicht erreichbar | Der laufende Betrieb ist nicht betroffen; Installationen und Updates sind nicht möglich. | Betrieb fortsetzen; Installation oder Update später wiederholen. |
| Sicherungsziel nicht beschreibbar oder voll | Der Lauf wird als `Failed` erfasst und per E-Mail sowie im Betriebsprotokoll gemeldet; die Anwendung läuft weiter. | Schreibrechte, freien Speicher und Pfad in `.env` prüfen; Container neu erzeugen. |
| Datenbank nicht verfügbar | `/api/health/ready` liefert HTTP 503; fachliche Anfragen schlagen sichtbar fehl. | Datenbankdatei, Datenträger und Schreibrechte prüfen; gegebenenfalls aus Sicherung wiederherstellen. |

## Sicherheits- und Datenschutzbetrieb
- Im Produktionsmodus startet eine leere Datenbank nur mit expliziten Bootstrap-Angaben. Der frühere Standardzugang `admin@meinverein` mit Kennwort `admin` wird außerhalb von Entwicklung und Test nicht angelegt.
- Der erste Start legt genau eine Systemrolle `Administrator` mit allen Berechtigungen an; das erste Konto erhält seine Rechte über diese Rolle.
- TLS wird in der Docker-Variante im Webserver-Container beendet; die API ist nur im internen Docker-Netz erreichbar. In der Windows-Dienst-Variante beendet Kestrel TLS im selben Prozess wie WebUI und API; das Zertifikat liegt im Windows-Zertifikatsspeicher `Lokaler Computer\Eigene Zertifikate`, der HTTP-Endpunkt bindet an alle Netzwerkschnittstellen und ist im lokalen Netz erreichbar, und bei aktivem HTTPS leitet HTTP auf HTTPS um. Die Firewallregeln gelten nur im privaten Profil. Bei HTTPS werden HSTS und Sicherheitsheader gesetzt; in der Docker-Variante vertraut die Anwendung den Forwarded-Headern des lokalen Reverse-Proxys (`Deployment:TrustForwardedHeaders=true`).
- Administratorkennwörter, SMTP-Passwörter, TLS-Kennwörter, Bestätigungstoken und Bankdaten werden nicht in Anwendungsprotokolle geschrieben; einmalige Links werden in Email Logs maskiert. Die Windows-Dienst-Konfiguration `{Datenordner}\config\weverein.json` enthält keine Kennwörter; Data-Protection-Schlüssel liegen unter `{Datenordner}\keys` und sind nicht Bestandteil der Datenbanksicherung.
- Neue Rechte wie `courses.read` und `courses.write` werden nicht automatisch an bestehende Konten vergeben.
- Personenbezogene Daten werden nach Kursende gemäß Kursverwaltung gelöscht; Rechnungs- und Zahlungsdaten bleiben erhalten. Details stehen in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Betriebsübergabe
Bei Übergabe an einen neuen Betreiber sind zu übergeben:
- Installationsverzeichnis mit `.env` und Compose-Dateien (ohne Kennwörter in Dateien) bei Docker beziehungsweise dem Installationsordner der Windows-Dienst-Variante,
- Datenverzeichnis mit SQLite-Datenbank; in der Windows-Dienst-Variante der Datenordner mit `data`, `config` und `keys`,
- Data-Protection-Volume (Docker) oder Data-Protection-Schlüssel im Datenordner (Windows-Dienst),
- TLS-Zertifikat und Zugriff auf den Zertifikatsspeicher bei der Windows-Dienst-Variante,
- Sicherungsordner mit Prüfsummen und Aufbewahrungsübersicht,
- Zugangsdaten über einen getrennten sicheren Kanal,
- ausgefüllte Betriebs- und Wiederherstellungsprüfung.

Nach der Übergabe sind: `/api/health`, `/api/health/ready`, ein Sicherungslauf, eine Wiederherstellung in einer Testumgebung und ein vollständiger Kernablauf (Anmeldung, Mitglied, Beitrag, Termin, Datei, Kurs) durchzuführen.
