# Installationsanleitung Windows-Dienst

## Meta
- **Stand:** 2026-12-28
- **Bezug:** `installer-windows-service/WeVereinSetup.iss`, `installer-windows-service/WeVerein.Service.ps1`, `installer-windows-service/WeVerein.Service.Helpers.ps1`, `installer-windows-service/LIESMICH.md`, `scripts/New-WindowsServiceSetup.ps1`, `.github/workflows/release.yml`, `code/backend/WeVerein.Api/Program.cs`, `code/backend/WeVerein.Api/Services/DeploymentConfiguration.cs`, `tests/installer/Test-WindowsServiceHelper.ps1`

> **Geltungsbereich:** Aufbau, Installationspaket, Installation, Konfiguration, Firewall, Zertifikatswechsel, Upgrade, Rücknahme und Deinstallation der Windows-Dienst-Variante. Die Schritte für Anwender stehen in der mitgelieferten [installer-windows-service/LIESMICH.md](../installer-windows-service/LIESMICH.md). Die Docker-Variante steht in der [Installationsanleitung Docker](installationsanleitung-docker.md), die Übersicht beider Varianten in [Installationsanleitungen](installationsanleitung.md). Der laufende Betrieb steht im [Betriebshandbuch](betriebshandbuch.md), die Sicherheitsprüfung in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Architektur der Bereitstellung
Die Windows-Dienst-Variante betreibt die gesamte Anwendung in einem Prozess. Das Diagramm zeigt, dass Kestrel WebUI, API und TLS im selben Prozess ausliefert; ein vorgeschalteter Webserver entfällt.

```mermaid
graph TB
    Browser["Browser im LAN"] -->|"HTTP (Port), mit HTTPS: HTTPS (Port)"| Kestrel["WeVerein-Dienst (Kestrel)<br/>WebUI, API, TLS, HTTP-Weiterleitung"]
    Local["Browser auf dem Rechner"] -->|"HTTP (Port)"| Kestrel
    Kestrel -->|"EF Core"| Data[("SQLite<br/>{Datenordner}\data\{Datenbankdatei}<br/>Vorgabe weverein.db")]
    Kestrel -->|"Online-Backup"| Backups[("Sicherungen<br/>{Sicherungsordner}")]
    Kestrel -->|"Data Protection"| Keys[("Schlüssel<br/>{Datenordner}\keys")]
    Kestrel -->|"liest"| Config[("Konfiguration<br/>{Datenordner}\config\weverein.json")]
    Kestrel -->|"liest"| Cert[("Zertifikat<br/>Zertifikatsspeicher Lokaler Computer")]
```

Die Docker-Bereitstellung bleibt eine gleichwertige Alternative und wird durch das Windows-Dienst-Setup nicht verändert. Beide Varianten verwenden denselben Anwendungscode, dieselbe Datenbankstruktur und dieselben Berechtigungen. Ein Wechsel von Docker auf den Dienst ist nicht automatisiert (siehe [Umstieg von Docker](#umstieg-von-docker)).

## Verzeichnisse und Dienstkonto
Programm und Daten sind strikt getrennt. Der Installationsordner liegt standardmäßig unter `C:\Program Files\WeVerein`; der Datenordner ist bei der Installation frei wählbar und standardmäßig `C:\ProgramData\WeVerein`, zum Beispiel abweichend `D:\WeVerein-Daten`.

| Ort | Inhalt |
|---|---|
| `C:\Program Files\WeVerein` | Veröffentlichte Anwendung inklusive .NET-Runtime und `wwwroot` sowie `installer\` mit dem Deinstallationshelfer |
| `{Datenordner}\data\{Datenbankdatei}` | SQLite-Datenbank inklusive WAL- und SHM-Dateien; Vorgabe `weverein.db` |
| `{Datenordner}\config\weverein.json` | Bereitstellungskonfiguration als UTF-8-Datei ohne BOM, ohne Kennwörter |
| `{Datenordner}\keys` | Data-Protection-Schlüssel |
| `{Sicherungsordner}` | Sicherungen der Datenbank; Vorgabe `{Datenordner}\backups` |

Der Windows-Dienst heißt `WeVerein` und startet automatisch. Er läuft unter dem virtuellen Dienstkonto `NT SERVICE\WeVerein`. Der Installer setzt NTFS-Rechte so, dass das Dienstkonto im Programmordner lesen und ausführen sowie im Datenordner und Sicherungsordner schreiben und ändern darf. Die Konfigurationsdatei ist für das Dienstkonto und Administratoren lesbar und für andere Benutzer nicht zugänglich. Das Dienstkonto erhält zusätzlich Lesezugriff auf den privaten Schlüssel des TLS-Zertifikats.

## Voraussetzungen
- Windows x64 mit administrativen Rechten zur Installation.
- Freie TCP-Ports für HTTP und optional HTTPS.
- Für den Zugriff aus dem LAN ein TLS-Zertifikat als PFX-Datei mit Kennwort, ausgestellt auf den Namen, unter dem WeVerein aufgerufen wird.
- Ein beschreibbarer Datenordner, möglichst auf einem anderen Laufwerk als das Programm, und ein Sicherungsordner, möglichst auf einem anderen Datenträger als der Datenordner.
- Kein Docker und keine separate .NET-Installation; das Setup enthält die Anwendung samt .NET-Runtime für Windows x64.

## Installationspaket bauen und veröffentlichen
Das Setup wird mit Inno Setup aus `installer-windows-service/WeVereinSetup.iss` erstellt. Das Skript `scripts/New-WindowsServiceSetup.ps1` veröffentlicht die Anwendung nach `win-x64` als self-contained Paket, legt die Setup-Dateien in einem temporären Buildordner ab und ruft `ISCC.exe` auf. Es erzeugt `WeVerein-Setup-<Version>.exe` samt SHA-256-Prüfsumme unter `release/`.

Voraussetzungen auf dem Buildrechner sind das .NET SDK, Node.js ab 26/npm und Inno Setup 6 mit `ISCC.exe` (auf PATH oder per `-IsccPath`). Lokaler Build:

```powershell
.\scripts\New-WindowsServiceSetup.ps1 -Build
```

Im Release-Workflow `.github/workflows/release.yml` erstellt ein eigener Job auf `windows-latest` das Setup, nachdem Version und Tests bestanden sind. Das Setup wird zusammen mit dem Docker-Offline-Paket im selben GitHub-Release veröffentlicht. Beide Pakete erhalten eine SHA-256-Prüfsumme; das Setup wird nur nach bestandenen automatisierten Prüfungen veröffentlicht.

Der Paketinhalt besteht aus:

- der veröffentlichten Anwendung `WeVerein.Api.exe` samt Laufzeitdateien und `wwwroot/`,
- dem Installer-Skript und den Hilfsfunktionen unter `installer/`,
- der Inbetriebnahme-Anleitung `LIESMICH.md`, die das Setup als `LIESMICH.txt` im Installationsordner ablegt und auf der Abschlussseite zur Anzeige anbietet,
- dem Deinstallationsprogramm von Inno Setup.

## Installation
1. `WeVerein-Setup-<Version>.exe` starten und die Abfrage der Benutzerkontensteuerung bestätigen.
2. Die Lizenzbedingungen akzeptieren.
3. Installationsordner wählen (Vorgabe `C:\Program Files\WeVerein`).
4. Datenordner, Sicherungsordner und Datenbankdatei wählen; der Datenordner muss außerhalb des Installationsordners liegen. Vorgaben sind `C:\ProgramData\WeVerein`, `C:\ProgramData\WeVerein\backups` und `weverein.db`; die Datenbankdatei muss die Endung `.db` ohne Pfadangabe besitzen.
5. Sicherungseinstellungen prüfen: Aktivierung, Sicherungszyklus, Aufbewahrungsfrist, Freiraumschwelle, Benachrichtigungsadresse, Meldung bei erfolgreichem Lauf und Prüftakt.
6. Netzwerk festlegen: HTTP-Port, HTTPS-Port, HTTPS aktivieren und bei aktivem HTTPS PFX-Zertifikatsdatei und Zertifikatskennwort.
7. Erst-Einrichtung ausfüllen: Vereinsname, Administrator-E-Mail, Administratorkennwort und Wiederholung.
8. Unter **Web Push** festlegen, ob ein VAPID-Schlüsselpaar erzeugt und hinterlegt wird; bei gewählter Option eine Kontaktadresse (`mailto:` oder `https:`) angeben, Vorgabe ist `mailto:` mit der Administrator-E-Mail-Adresse.
9. Die Installation starten; das Setup kopiert die Programmdateien und führt anschließend die Einrichtung aus.

Das Setup prüft beim Weiter und vor der Installation die Eingaben, freie Ports, Schreibrechte, die Kennwortrichtlinie sowie das Zertifikat. Bei der Einrichtung importiert es das Zertifikat in den Zertifikatsspeicher `Lokaler Computer\Eigene Zertifikate`, erzeugt die Konfiguration, richtet den Dienst ein, setzt NTFS-Rechte, legt die Firewallregeln an, startet den Dienst, prüft `/api/health/ready`, prüft die Anmeldung mit dem angelegten Administrationskonto, bei gewählter Option die gespeicherte Web-Push-Konfiguration und wartet auf die erste Sicherung.

- Das Administratorkennwort und das Zertifikatskennwort werden nicht in `weverein.json` geschrieben.
- Das Bootstrap-Kennwort wird nur vorübergehend in der Dienstumgebung für den Erststart benötigt und nach erfolgreicher Einrichtung wieder entfernt; anschließend wird der Dienst neu gestartet. Das gilt entsprechend für die Bootstrap-Angaben zur VAPID-Erzeugung; der private VAPID-Schlüssel wird in der Anwendung selbst erzeugt und nie an das Setup übergeben.
- Bei einem Fehler während der Installation entfernt das Setup Dienst, importiertes Zertifikat, Firewallregeln und die kopierten Programmdateien; der Datenordner und bereits erstellte Sicherungen bleiben erhalten.
- Nach erfolgreicher Installation zeigt das Setup die Adresse der Anwendung, die Speicherorte und den Pfad der Konfigurationsdatei an.
- Die Anwendung erscheint unter „Apps & Features“ mit Version und Deinstallationsfunktion.

Der HTTP-Endpunkt bindet an alle Netzwerkschnittstellen und ist im lokalen Netz über den konfigurierten HTTP-Port erreichbar. Ohne HTTPS erfolgt der Zugriff im LAN unverschlüsselt über HTTP; das Setup weist auf die unverschlüsselte Übertragung von Zugangsdaten hin. Bei aktivem HTTPS bindet zusätzlich der HTTPS-Endpunkt an alle Netzwerkschnittstellen und HTTP im LAN leitet auf HTTPS um.

## Konfiguration
Die Bereitstellungskonfiguration liegt unter `{Datenordner}\config\weverein.json` und wird beim Start des Dienstes übergeben (`--Deployment:ConfigFile`). Sie ist UTF-8 ohne BOM und enthält keine Kennwörter. Der Installer erzeugt sie; Änderungen an der Datei werden nach einem Neustart des Dienstes wirksam.

```json
{
  "ConnectionStrings": {
    "Database": "Data Source=D:\\WeVerein-Daten\\data\\weverein.db;Foreign Keys=True"
  },
  "Database": {
    "ApplyMigrationsOnStartup": true
  },
  "Kestrel": {
    "Endpoints": {
      "Http": { "Url": "http://0.0.0.0:8080" },
      "Https": { "Url": "https://0.0.0.0:8443" }
    }
  },
  "Deployment": {
    "RedirectHttpToHttps": true,
    "TrustForwardedHeaders": false,
    "DataProtectionKeysPath": "D:\\WeVerein-Daten\\keys",
    "TlsCertificate": {
      "Store": "My",
      "Location": "LocalMachine",
      "Thumbprint": "A1B2C3..."
    }
  },
  "FileStorage": {
    "MaxFileSizeBytes": 26214400
  },
  "Backup": {
    "Enabled": true,
    "DatabaseReference": "weverein",
    "TargetPath": "D:\\WeVerein-Daten\\backups",
    "Schedule": 1440,
    "RetentionPeriod": 30,
    "FreeSpaceWarningBytes": 104857600,
    "NotificationEmail": "betrieb@verein.example",
    "NotifyOnSuccess": false,
    "WorkerIntervalSeconds": 60
  }
}
```

| Schlüssel | Bedeutung |
|---|---|
| `Kestrel:Endpoints:Http:Url` | HTTP-Endpunkt; bindet an alle Netzwerkschnittstellen und ist im LAN erreichbar. |
| `Kestrel:Endpoints:Https:Url` | HTTPS-Endpunkt im LAN; fehlt der Abschnitt, ist HTTPS abgeschaltet. |
| `Deployment:RedirectHttpToHttps` | Leitet HTTP auf den HTTPS-Port um. |
| `Deployment:TlsCertificate` | Speicherort, Speichername und Fingerabdruck des importierten Zertifikats. |
| `Deployment:DataProtectionKeysPath` | Speicherort der Data-Protection-Schlüssel; muss absolut sein. |
| `FileStorage:MaxFileSizeBytes` | Maximale Größe eines Dateiuploads; Kestrel erlaubt die konfigurierte Größe inklusive Mehrteil-Aufschlag. |
| `Backup:*` | Einstellungen der lokalen Datensicherung. |
| `ConnectionStrings:Database` | Pfad der SQLite-Datenbank mit dem bei der Installation gewählten Dateinamen; Vorgabe `weverein.db`. |

Fehlende Werte werden beim Lesen durch die dokumentierten Vorgaben ersetzt; ein ungültiger Wert führt zu einem Startabbruch mit Meldung, die den Schlüssel benennt. Beim Schreiben der Konfigurationsdatei durch den Installer bleiben nicht geänderte Werte und fremde Abschnitte erhalten.

### Data Protection und SMTP-Passwörter
Die Data-Protection-Schlüssel liegen dauerhaft unter `{Datenordner}\keys` und bleiben bei Neustarts und Upgrades erhalten. Verschlüsselte SMTP-Passwörter bleiben dadurch lesbar. Die Schlüssel sind nicht Bestandteil der Datenbanksicherung. Wird eine Sicherung in eine andere Installation eingespielt, muss das SMTP-Passwort in der Administration neu hinterlegt werden.

## Netzwerk, TLS und Firewall
- Der HTTP-Endpunkt bindet an alle Netzwerkschnittstellen und ist im lokalen Netz über den konfigurierten HTTP-Port erreichbar.
- Bei aktivem HTTPS bindet zusätzlich der HTTPS-Endpunkt an alle Netzwerkschnittstellen; der HTTP-Endpunkt leitet im LAN auf den HTTPS-Port um.
- Ohne HTTPS bleibt der HTTP-Zugang im LAN ohne TLS verfügbar.
- Das Setup legt eine eingehende Windows-Firewallregel für TCP auf dem konfigurierten HTTP-Port an und bei aktivem HTTPS zusätzlich eine für den HTTPS-Port. Die Regeln gelten nur für das private Netzwerkprofil, sind auf `WeVerein.Api.exe` beschränkt und gehören zur Regelgruppe `WeVerein`.
- Ist das aktive Netzwerkprofil öffentlich, weist das Setup darauf hin, dass die Regeln nicht greifen.
- Bei geändertem HTTP- oder HTTPS-Port entfernt das Setup die betroffenen bisherigen WeVerein-Regeln und legt die Regeln für die neuen Ports an. Bei Rollback und Deinstallation werden alle von WeVerein angelegten Regeln entfernt; fremde Regeln bleiben unberührt.

Der Dienst verweigert bei aktivem HTTPS den Start mit klarer Meldung, wenn das Zertifikat nicht gefunden werden kann, keinen privaten Schlüssel besitzt oder ungültig ist. Das Zertifikatskennwort wird nur beim Import verwendet und nicht dauerhaft in einer Datei gespeichert.

## Dienst und Ereignisprotokoll
Der Dienst wird mit automatischem Start und einer Wiederholungsregel eingerichtet, die ihn nach einem unerwarteten Beenden erneut startet. Start, Stopp und Startfehler schreibt er in das Windows-Ereignisprotokoll mit der Quelle `WeVerein`; der Installer registriert die Quelle. Es werden keine Kennwörter, Schlüssel oder Zertifikatsinhalte protokolliert.

Der Dienst startet unabhängig vom Arbeitsverzeichnis des Windows-Dienstmanagers; der Installer registriert ihn mit gesetztem Content-Root und dem Startparameter `--Deployment:ConfigFile "<Datenordner>\config\weverein.json"`.

## Zertifikatswechsel
Ein TLS-Zertifikat kann ohne Anwendungsupdate gewechselt werden:

1. `WeVerein-Setup-<Version>.exe` auf dem installierten Rechner starten.
2. Auf der Aktionsseite „TLS-Zertifikat ändern“ wählen.
3. Neue PFX-Datei und Zertifikatskennwort angeben.
4. Das Setup importiert das Zertifikat, aktualisiert Fingerabdruck und HTTPS-Einstellungen in `weverein.json`, gewährt dem Dienstkonto Zugriff auf den neuen privaten Schlüssel, passt die Firewallregeln an und startet den Dienst neu.
5. Das Setup wartet bis zu 120 Sekunden auf HTTP 200 von `/api/health/ready`. Erst danach entfernt es ein vom Installer früher importiertes Zertifikat, das nicht mehr verwendet wird.

Für die lokalen Prüfungen von Bereitschaft, Anmeldung und Web Push verbindet sich das Setup direkt mit `127.0.0.1` am konfigurierten Port. Es verwendet keinen Proxy und folgt keinen Weiterleitungen. Bei HTTPS vergleicht ein .NET-Callback pro Anfrage den Fingerabdruck des präsentierten Zertifikats mit dem für den Dienst vorgesehenen Fingerabdruck. So funktioniert die Prüfung auch bei einem Zertifikat für eine Subdomain. Die DNS-Auflösung und den Zugriff aus dem Vereinsnetz separat im Browser prüfen.

Die Anwendungsversion, die Datenbank und die übrige Konfiguration bleiben beim Zertifikatswechsel unverändert. Schlägt der Wechsel fehl, stellt das Setup die vorherige Konfiguration wieder her und entfernt das neue Zertifikat.

## Aktualisierung (Upgrade)
Ein Upgrade erfolgt mit `WeVerein-Setup-<Version>.exe` der neuen Version. Das Setup erkennt die vorhandene Installation und bietet die Aktion „Installation aktualisieren“ an. Der Ablauf:

1. Dienst stoppen.
2. Datenbank inklusive WAL- und SHM-Dateien und Bereitstellungskonfiguration in den Sicherungsordner unter `vor-update-<Zeitpunkt>` sichern.
3. Programmdateien durch die neue Version ersetzen; veraltete Programmdateien werden entfernt.
4. Dienst mit unveränderter Dienstregistrierung starten; Datenbankmigrationen laufen beim Start.
5. Erreichbarkeit von `/api/health/ready` prüfen.

Erhalten bleiben Datenordner, Datenbank, Konfigurationsdatei, Data-Protection-Schlüssel, Zertifikat im Zertifikatsspeicher, Dienstkonto und Dienstregistrierung. Die vorhandene Konfigurationsdatei wird nicht überschrieben; neue Schlüssel erhalten dokumentierte Vorgaben, unbekannte Abschnitte bleiben erhalten. Bei geändertem HTTP- oder HTTPS-Port passt das Setup die Firewallregeln an.

Schlägt der Start, eine Migration oder die Erreichbarkeitsprüfung fehl, stellt das Setup die vorherige Programmversion, die gesicherte Konfiguration und die Datenbank wieder her und startet den alten Dienst. Die Sicherungen vor dem Upgrade bleiben erhalten. Ein Upgrade von der zuletzt veröffentlichten Version auf die neue Version sowie die Rücknahme bei einem fehlerhaften Paket gehören zum Abnahmetest.

## Deinstallation
Die Deinstallation erfolgt über „Apps & Features“ und benötigt administrative Rechte. Sie stoppt und entfernt den Windows-Dienst `WeVerein`, entfernt alle von WeVerein angelegten Firewallregeln, die Programmdateien und das vom Installer importierte Zertifikat. Der Datenordner mit Konfiguration, Datenbank, Data-Protection-Schlüsseln und Sicherungen bleibt erhalten. Nicht vom Installer angelegte Zertifikate und fremde Firewallregeln bleiben erhalten.

## Wiederherstellung
Die Wiederherstellung ist nicht Bestandteil der Anwendung. Für die Windows-Dienst-Variante:

1. Dienst stoppen:
   ```powershell
   Stop-Service -Name WeVerein -Force
   ```
2. Sicherung mit Prüfsumme und SQLite-Headerprüfung in den Datenordner wiederherstellen; `Restore-WeVereinBackup.ps1` legt die bisherige Datenbank samt WAL-Dateien mit Zeitstempel beiseite:
   ```powershell
   .\Restore-WeVereinBackup.ps1 `
     -BackupFile D:\WeVerein-Daten\backups\weverein-weverein-20261227-120000-....zip `
     -DatabasePath D:\WeVerein-Daten\data\weverein.db `
     -ExpectedChecksum <SHA-256-aus-der-Sicherungsmeldung>
   ```
3. Dienst starten und `/api/health/ready`, Anmeldung und Datenbestand prüfen:
   ```powershell
   Start-Service -Name WeVerein
   ```

Wird die Datenbank aus einer anderen Installation übernommen, muss das SMTP-Passwort in der Administration neu eingegeben werden, weil die Data-Protection-Schlüssel der bisherigen Installation nicht Teil der Datenbanksicherung sind.

## Umstieg von Docker
Ein Wechsel von einer bestehenden Docker-Installation auf den Windows-Dienst ist nicht automatisiert:

1. Docker-Installation stoppen und die vorhandene Datenbank sichern.
2. Windows-Dienst frisch mit dem Setup installieren; dabei werden Datenordner, Administratorkonto und Sicherungseinstellungen eingerichtet.
3. Dienst stoppen, die Sicherung der Docker-Datenbank mit `Restore-WeVereinBackup.ps1` in den neuen Datenordner einspielen und den Dienst wieder starten.
4. Das SMTP-Passwort in der Administration neu hinterlegen.
5. Die Docker-Installation erst nach erfolgreicher Prüfung entfernen.

Docker-Installation und Windows-Dienst dürfen nicht gleichzeitig auf derselben Datenbank laufen.

## Fehlerbehebung
| Meldung oder Symptom | Vorgehen |
|---|---|
| `Das Setup benoetigt administrative Rechte.` | Setup mit administrativen Rechten starten. |
| `Der Port ... ist bereits belegt.` | Anderen freien HTTP- oder HTTPS-Port angeben. |
| `Das Zertifikat konnte nicht geladen werden` | PFX-Pfad und Kennwort prüfen; bei aktivem HTTPS ist ein Zertifikat mit privatem Schlüssel erforderlich. |
| `Der Dienst konnte nicht gestartet werden` | Ereignisprotokoll mit Quelle `WeVerein` und die Datei `{Datenordner}\config\weverein.json` prüfen; Dienstkonto-Rechte und Zertifikatsschlüssel prüfen. |
| `Die Anwendung ist nicht rechtzeitig bereit geworden` | `/api/health/ready` lokal prüfen, Ereignisprotokoll und Datenbankpfad kontrollieren. |
| kein Zugriff aus dem LAN | Gleiches Netz und privates Netzwerkprofil prüfen; Firewallregeln `WeVerein` für HTTP und bei aktivem HTTPS für HTTPS prüfen; bei aktivem HTTPS Zertifikatsname und Port prüfen; bei öffentlichem Netzwerkprofil weist das Setup darauf hin. |
| `Die Anmeldung mit dem Administratorkonto ist fehlgeschlagen` | Eingaben prüfen; bei bestehender Datenbank gelten die vorhandenen Konten, nicht die Bootstrap-Angaben. |
| Upgrade schlägt fehl | Das Setup stellt die vorherige Version automatisch wieder her; Sicherungsordner unter `vor-update-<Zeitpunkt>` und Ereignisprotokoll prüfen. |
| `Datenordner bleibt erhalten` nach Deinstallation | Datenordner und Sicherungen werden absichtlich nicht entfernt; bei Bedarf nach eigener Prüfung manuell archivieren oder löschen. |

## Tests und Abnahme
Automatisierte Backend-Tests prüfen die externe Bereitstellungskonfiguration, die TLS-Zertifikatsprüfung, Schlüsselpfade, das Upload-Limit, die Data-Protection-Persistenz und die Cookie-Eigenschaften für HTTP und HTTPS. `tests/installer/Test-WindowsServiceHelper.ps1` prüft die reinen Hilfsfunktionen des Setups (Konfigurationserzeugung, Zertifikatsaktualisierung, Firewallregeln, Parameterprüfung, Datenbankdateiname und Datenbankkopie). Die vollständige Abnahme auf einem frischen Windows-Rechner umfasst Installation, LAN-Zugriff über HTTP und HTTPS von einem zweiten Gerät, Zertifikatswechsel, Upgrade inklusive Rücknahme bei einem fehlerhaften Paket sowie Deinstallation über „Apps & Features“ mit erhaltenem Datenordner.
