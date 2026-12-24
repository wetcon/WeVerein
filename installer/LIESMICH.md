# WeVerein installieren

Dieses Paket richtet WeVerein auf einem Windows-Rechner ein.

- **Offline-Paket** (`WeVerein-Installer-<Version>-Offline.zip`): Die Docker-Images liegen im Ordner `images`. Internetzugang und GitHub-Anmeldung sind für WeVerein nicht nötig.

## Voraussetzungen

- Windows mit PowerShell und laufendem Docker Desktop. Bitte prüfen Sie dessen Lizenzbedingungen.
- Internetzugang für die Installation von Docker Desktop
- Ein freier Port, ein Datenordner und ein Sicherungsordner, möglichst auf einem anderen Laufwerk
- Für den Zugriff von anderen Geräten: ein TLS-Zertifikat als PFX-Datei mit Kennwort, ausgestellt auf den Namen, unter dem WeVerein aufgerufen wird

Ohne HTTPS ist WeVerein nur auf dem Installationsrechner erreichbar.

## Installieren

1. ZIP-Datei vollständig entpacken.
2. PowerShell im entpackten Ordner öffnen.
3. Installer starten und die Fragen beantworten:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\Install-WeVerein.ps1
   ```

4. Die angezeigte Adresse öffnen und mit dem angelegten Administrationskonto anmelden.

Der Standardordner ist `C:\WeVerein`. Ein anderer Ordner wird mit `-InstallDirectory D:\WeVerein` angegeben, dann auch bei jedem späteren Aufruf.


## Aktualisieren

Das Paket der neuen Version entpacken und daraus starten:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-WeVerein.ps1 -Update
```

Datenbank und Konfiguration werden vorher in den Sicherungsordner unter `vor-update-<Zeitpunkt>` kopiert. Startet die neue Version nicht, stellt der Installer die vorherige Version mit diesen Daten wieder her. Bei HTTPS wird das Zertifikatskennwort erneut abgefragt.

## Sicherung wiederherstellen

```powershell
docker compose -p weverein --env-file C:\WeVerein\.env -f C:\WeVerein\docker-compose.deploy.yml stop
powershell -ExecutionPolicy Bypass -File .\Restore-WeVereinBackup.ps1 -BackupFile C:\WeVerein\backups\<Datei>.db -DatabasePath C:\WeVerein\data\deinverein.db
docker compose -p weverein --env-file C:\WeVerein\.env -f C:\WeVerein\docker-compose.deploy.yml start
```

Die bisherige Datenbank bleibt mit Zeitstempel im Datenordner erhalten.

## Deinstallieren

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-WeVerein.ps1 -Uninstall
```

Datenordner und Sicherungen bleiben erhalten.

## Inhalt des Pakets

| Datei | Zweck |
|---|---|
| `Install-WeVerein.ps1` | Installation, Aktualisierung und Deinstallation |
| `Restore-WeVereinBackup.ps1` | Wiederherstellung einer Sicherung |
| `docker-compose.deploy.yml` | Container für Anwendung und Webserver |
| `docker-compose.deploy.https.yml` | Ergänzung für HTTPS |
| `.env.example` | Vorlage für die Bereitstellung ohne Installer |
| `images` | Docker-Images, nur im Offline-Paket |
| `VERSION` | Version der zugehörigen Docker-Images |
| `LICENSE.txt` | GNU Affero General Public License 3.0 |
