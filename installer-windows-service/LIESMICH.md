# WeVerein als Windows-Dienst in Betrieb nehmen

Diese Anleitung beschreibt die Schritte, mit denen Sie WeVerein mit dem Setup auf einem Windows-Rechner installieren und erstmals anmelden.

## Voraussetzungen

- Windows x64. Das Setup wird mit administrativen Rechten ausgeführt; bestätigen Sie die Abfrage der Benutzerkontensteuerung.
- Freie TCP-Ports für HTTP (Vorgabe `8080`) und, falls HTTPS aktiviert wird, HTTPS (Vorgabe `8443`).
- Für den Zugriff von anderen Geräten im selben Netz: HTTPS aktivieren und ein TLS-Zertifikat als PFX-Datei mit Kennwort bereithalten. Das Zertifikat muss auf den Namen ausgestellt sein, unter dem WeVerein aufgerufen wird. Selbst ausgestellte Zertifikate führen im Browser zu einer Warnung, solange sie nicht auf den zugreifenden Geräten als vertrauenswürdig eingetragen sind.
- Ein beschreibbarer Datenordner außerhalb des Programmordners und ein Sicherungsordner, möglichst auf einem anderen Laufwerk als der Datenordner.
- Docker und eine separate .NET-Installation sind nicht erforderlich.

## Setup ausführen

1. Doppelklicken Sie auf `WeVerein-Setup-<Version>.exe` und bestätigen Sie die Abfrage der Benutzerkontensteuerung.
2. Lesen und akzeptieren Sie die Lizenzbedingungen.
3. Wählen Sie den Installationsordner. Vorgabe ist `C:\Program Files\WeVerein`.
4. Tragen Sie unter **Daten und Sicherung** den Datenordner, den Sicherungsordner und die Datenbankdatei ein. Vorgaben sind `C:\ProgramData\WeVerein`, `C:\ProgramData\WeVerein\backups` und `weverein.db`. Der Datenordner muss außerhalb des Installationsordners liegen und als absoluter Pfad angegeben werden. Die Datenbankdatei muss die Endung `.db` besitzen und darf keine Pfadangabe enthalten.
5. Legen Sie unter **Automatische Sicherung** fest, ob Sicherungen automatisch erstellt werden und ob erfolgreiche Sicherungen zusätzlich per E-Mail gemeldet werden.
6. Prüfen Sie unter **Sicherungseinstellungen** den Sicherungszyklus in Minuten, die Aufbewahrungsfrist in Tagen, die Freiraumschwelle in Bytes, die Benachrichtigungsadresse und den Prüftakt des Sicherungsdienstes in Sekunden.
7. Aktivieren Sie unter **Netzwerk** die Option **HTTPS aktivieren**, wenn WeVerein von anderen Geräten im lokalen Netz erreichbar sein soll. Ohne HTTPS ist WeVerein nur auf dem Installationsrechner erreichbar.
8. Geben Sie unter **Netzwerk und Zertifikat** den HTTP-Port, den HTTPS-Port sowie bei aktivem HTTPS die PFX-Zertifikatsdatei und das Zertifikatskennwort an. HTTP- und HTTPS-Port müssen zwischen `1` und `65535` liegen und verschieden sein.
9. Füllen Sie unter **Erst-Einrichtung** den Vereinsnamen, die Administrator-E-Mail-Adresse und das Administratorkennwort aus und wiederholen Sie das Kennwort. Es gilt für die Anmeldung mit dem ersten Administrationskonto. Das Kennwort muss mindestens 12 Zeichen lang sein und Groß- und Kleinbuchstaben, eine Ziffer und ein Sonderzeichen enthalten.
10. Klicken Sie auf **Installieren** und warten Sie, bis das Setup fertig ist. Das Setup kopiert die Anwendung, richtet den Windows-Dienst `WeVerein` ein, legt bei aktivem HTTPS die Firewallregel für den HTTPS-Port im privaten Netzwerkprofil an, startet den Dienst, prüft die Anmeldung mit dem Administrationskonto und erstellt bei aktivierter Sicherung eine erste Sicherung.
11. Schließen Sie das Setup ab. Auf der Abschlussseite können Sie diese Anleitung direkt öffnen. Die Datei liegt nach der Installation im Installationsordner als `LIESMICH.txt`.

Schlägt die Installation fehl, entfernt das Setup den Dienst, die Firewallregel, das importierte Zertifikat und die kopierten Programmdateien. Der Datenordner und bereits erstellte Sicherungen bleiben erhalten.

## Anmelden

- Mit aktivem HTTPS rufen Sie WeVerein von einem Gerät im selben Netz unter `https://<Name aus dem Zertifikat>:<HTTPS-Port>` auf, zum Beispiel `https://weverein.example.local:8443`.
- Ohne HTTPS rufen Sie WeVerein auf dem Installationsrechner unter `http://127.0.0.1:<HTTP-Port>` auf, zum Beispiel `http://127.0.0.1:8080`.
- Melden Sie sich mit der Administrator-E-Mail-Adresse und dem Administratorkennwort an, die Sie bei der Erst-Einrichtung angegeben haben.

Der Dienst `WeVerein` startet automatisch mit Windows. Die Datenbank ist nach der Einrichtung betriebsbereit; weitere Änderungen an der Konfiguration werden nach einem Neustart des Dienstes wirksam.

## Speicherorte nach der Installation

| Inhalt | Ort |
|---|---|
| Programm | Installationsordner, Vorgabe `C:\Program Files\WeVerein` |
| Datenbank | `<Datenordner>\data\<Datenbankdatei>`, Vorgabe `<Datenordner>\data\weverein.db` |
| Konfiguration | `<Datenordner>\config\weverein.json` |
| Verschlüsselungsschlüssel | `<Datenordner>\keys` |
| Sicherungen | Sicherungsordner, Vorgabe `<Datenordner>\backups` |

Der Datenordner bleibt bei einer Aktualisierung oder Deinstallation erhalten.

## Wenn etwas nicht klappt

| Beobachtung | Vorgehen |
|---|---|
| Kein Zugriff von einem anderen Gerät im lokalen Netz | Gleiches Netz prüfen; in den Windows-Netzwerkeinstellungen das aktuelle Netzwerkprofil auf **Privat** stellen, da die Firewallregel nur im privaten Profil gilt; HTTPS aktivieren und den HTTPS-Port prüfen; prüfen, ob der aufgerufene Name im Zertifikat eingetragen ist |
| Browser meldet ein ungültiges Zertifikat | Zertifikat auf den aufgerufenen Namen ausstellen; bei selbst ausgestelltem Zertifikat dieses auf den zugreifenden Geräten als vertrauenswürdig eintragen |
| Ein Port ist bereits belegt | Einen anderen freien HTTP- oder HTTPS-Port angeben |
| Das Administratorkennwort wird abgelehnt | Mindestens 12 Zeichen mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen verwenden |
| Das Zertifikat konnte nicht geladen werden | Pfad zur PFX-Datei und Kennwort prüfen; die PFX-Datei muss den privaten Schlüssel enthalten |
| Der Dienst startet nicht | In der Windows-Ereignisanzeige unter **Windows-Protokolle → Anwendung** nach Einträgen der Quelle `WeVerein` suchen und die Datei `<Datenordner>\config\weverein.json` prüfen |
| WeVerein ist nach einem Neustart des Rechners nicht erreichbar | Im Windows-Dienstmanager prüfen, ob der Dienst `WeVerein` läuft; Ereignisanzeige und Konfigurationsdatei prüfen |
