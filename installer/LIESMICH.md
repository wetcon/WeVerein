# WeVerein installieren

Dieses Paket richtet WeVerein auf einem Windows-Rechner ein.

- **Offline-Paket** (`WeVerein-Installer-<Version>-Offline.zip`): Die Docker-Images liegen im Ordner `images`. Internetzugang und GitHub-Anmeldung sind für WeVerein nicht nötig.

## Voraussetzungen

- Windows mit PowerShell und laufendem Docker Desktop. Bitte prüfen Sie dessen Lizenzbedingungen.
- Internetzugang für die Installation von Docker Desktop
- Ein freier Port, ein Datenordner und ein Sicherungsordner, möglichst auf einem anderen Laufwerk
- Für den Zugriff von anderen Geräten: ein TLS-Zertifikat als PFX-Datei mit Kennwort, ausgestellt auf den Namen, unter dem WeVerein aufgerufen wird. Das mitgelieferte Skript `New-WeVereinCertificate.ps1` erzeugt ein selbstsigniertes Zertifikat samt PFX- und CER-Datei.

Ohne HTTPS ist WeVerein nur auf dem Installationsrechner erreichbar.

## Eigenes Testzertifikat erzeugen

```powershell
powershell -ExecutionPolicy Bypass -File .\New-WeVereinCertificate.ps1 -DnsName weverein.local -IpAddress 192.168.1.50 -PfxPath C:\WeVerein\certs\site.pfx
```

Das Kennwort wird abgefragt. Die CER-Datei liegt neben der PFX-Datei und kann auf anderen Geräten als vertrauenswürdige Stammzertifizierungsstelle importiert werden. Mit `-TrustOnThisComputer` wird sie zusätzlich auf dem aktuellen Rechner eingetragen; dafür sind Administratorrechte erforderlich.

## Öffentliches Zertifikat mit acme.sh erzeugen

Für eine bei IONOS verwaltete Domain kann `New-WeVereinAcmeCertificate.ps1` ein Let's-Encrypt-Zertifikat per DNS-01 ausstellen und als PFX-Datei ablegen. Erforderlich sind Git für Windows (Git Bash) und ein IONOS-API-Key; `acme.sh` installiert das Skript bei Bedarf im Benutzerprofil. Die Installation von Git bietet es über `winget` an; danach ist die PowerShell neu zu starten.

```powershell
powershell -ExecutionPolicy Bypass -File .\New-WeVereinAcmeCertificate.ps1 -Domain weverein.example.com -Email admin@example.com -PfxPath C:\WeVerein\certs\site.pfx
```

Das Skript fragt zuerst das PFX-Kennwort verdeckt in der Konsole ab. Für die Erstausstellung öffnet Windows PowerShell 5.1 standardmäßig ein Anmeldefenster. Dort den **IONOS Public Prefix als Benutzername** und das **IONOS Secret als Kennwort** eintragen. In PowerShell 7 erfolgt die Abfrage in der Konsole. Sind `IONOS_PREFIX` und `IONOS_SECRET` beide gesetzt, entfällt die IONOS-Abfrage.

Im Installer kann alternativ die Frage nach der Zertifikatshilfe mit `j` beantwortet werden. Eine Erneuerung erfolgt mit `-Renew`; sie ersetzt die PFX-Datei am angegebenen Pfad. Eine ausführlichere Anleitung zur automatischen Erneuerung über die Windows-Aufgabenplanung steht im Projekt-Repository unter `docs/tls-zertifikat-ionos-acme-sh.md`.

## Installieren

1. ZIP-Datei vollständig entpacken.
2. PowerShell im entpackten Ordner öffnen.
3. Installer starten und die Fragen beantworten:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\Install-WeVerein.ps1
   ```

   Der Installer fragt das Datenverzeichnis und den Dateinamen der SQLite-Datenbank ab. Der Vorgabewert für die Datenbankdatei ist `weverein.db`; gültig ist ein Dateiname mit der Endung `.db` ohne Pfadangabe. Auf Wunsch erzeugt die Anwendung beim Erststart ein VAPID-Schlüsselpaar für Web Push; dafür wird eine Kontaktadresse (`mailto:` oder `https:`) abgefragt, Vorgabe ist `mailto:<Administrator-E-Mail-Adresse>`. Node.js, npm oder npx sind dafür nicht erforderlich.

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
powershell -ExecutionPolicy Bypass -File .\Restore-WeVereinBackup.ps1 -BackupFile C:\WeVerein\backups\<Datei>.zip -DatabasePath C:\WeVerein\data\weverein.db
docker compose -p weverein --env-file C:\WeVerein\.env -f C:\WeVerein\docker-compose.deploy.yml start
```

Die bisherige Datenbank bleibt mit Zeitstempel im Datenordner erhalten. Verwenden Sie für `-DatabasePath` das in der Installation gewählte Datenverzeichnis und den gewählten Dateinamen der Datenbank.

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
| `New-WeVereinCertificate.ps1` | Erzeugt ein selbstsigniertes TLS-Zertifikat als PFX- und CER-Datei |
| `New-WeVereinAcmeCertificate.ps1` | Erstellt oder erneuert ein öffentliches Let's-Encrypt-Zertifikat über `acme.sh` und IONOS als PFX-Datei |
| `docker-compose.deploy.yml` | Container für Anwendung und Webserver |
| `docker-compose.deploy.https.yml` | Ergänzung für HTTPS |
| `.env.example` | Vorlage für die Bereitstellung ohne Installer |
| `images` | Docker-Images, nur im Offline-Paket |
| `VERSION` | Version der zugehörigen Docker-Images |
| `LICENSE.txt` | GNU Affero General Public License 3.0 |
