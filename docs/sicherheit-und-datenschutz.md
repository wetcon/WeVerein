# Sicherheits- und Datenschutzprüfung

## Meta
- **Stand:** 2026-12-27
- **Bezug:** `code/backend/WeVerein.Api/Program.cs`, `Security/`, `Services/`, `Controllers/`, `Services/BackupService.cs`, `Services/DeploymentConfiguration.cs`, `code/frontend/docker-entrypoint.sh`, `installer/`, `installer-windows-service/`

## Geltungsbereich
Diese Prüfung fasst den Sicherheits- und Datenschutzstand der Anwendung für die Produktionsfreigabe zusammen. Sie ersetzt keine rechtliche Prüfung der Aufbewahrungsfristen und der Auftragsverarbeitung.

## Authentifizierung und Sitzungen
- Administrations- und Mitgliederbereich verwenden getrennte Cookie-Sitzungen. Beide prüfen den aktuellen Sperr- und Sicherheitsstempel bei Anfragen.
- Passwörter werden über ASP.NET Identity gehasht; es gelten Mindestlänge 12 und Zeichenklassen. Fehlanmeldungen werden gesperrt und protokolliert.
- Passwort-Reset verwendet einmalige, gehashte Token mit 60 Minuten Gültigkeit und beendet bestehende Sitzungen.
- Sitzungscookies tragen im Produktionsmodus das `Secure`-Attribut, wenn die Anfrage über HTTPS läuft; für HTTP-Zugriff im lokalen Netz werden sie ohne `Secure` gesetzt. Bei aktivem HTTPS leitet der Webserver HTTP um; HSTS wird ausgegeben.

## Autorisierung und Mandantentrennung
- Jede geschützte Anfrage prüft die Organisation des angemeldeten Kontos und die erforderliche Berechtigung serverseitig. Die Rechte werden aus direkten Claims und Rollen zum aktuellen Datenbankstand ermittelt.
- Kursleitung prüft den Zugriff auf Teilnehmer und Kontaktdaten datensatzbezogen über die Zuordnung Konto↔Kurs.
- Öffentliche Endpunkte liefern nur veröffentlichte Kurs-, Aufnahme- und Vereinsdaten ohne Teilnehmerdaten und sind von der Ratenbegrenzung `PublicForms` erfasst.
- Rollenverwaltung verhindert die Vergabe nicht eigener Rechte; die neuen Kursrechte kann ein Konto mit `roles.manage` zur Einführung selbst über Rollen vergeben. Der letzte fähige Rollenverwalter kann nicht ausgesperrt werden.
- Mitgliederstatistiken speichern ausschließlich aggregierte Zahlen und keine Mitgliederlisten oder personenbezogenen Einzelwerte; CSV-Exporte unterliegen dem Mitgliederleserecht.
- Neue Rechte werden nicht automatisch an bestehende Konten vergeben.

## Produktions-Erststart und Geheimnisse
- Eine leere Datenbank startet im Produktionsmodus ohne `Bootstrap:OrganizationName`, `Bootstrap:AdministratorEmail` und `Bootstrap:AdministratorPassword` nicht. Der Standardzugang `admin@meinverein` / `admin` bleibt ausschließlich Entwicklung und Test vorbehalten.
- Das Administratorkennwort wird vom Installer nur als Prozessumgebungsvariable für den Erststart übergeben und nicht in `.env` geschrieben. In der Windows-Dienst-Variante wird es vorübergehend in der Dienstumgebung hinterlegt, nach erfolgreicher Einrichtung wieder entfernt und nicht in `weverein.json` geschrieben.
- SMTP-Passwörter werden mit Data Protection verschlüsselt gespeichert und nie zurückgegeben. In der Windows-Dienst-Variante liegen die Data-Protection-Schlüssel unter `{Datenordner}\keys` und sind nicht Bestandteil der Datenbanksicherung; nach dem Einspielen einer Sicherung aus einer anderen Installation muss das SMTP-Passwort neu hinterlegt werden. TLS-Zertifikatskennwörter werden nicht protokolliert und nur beim Import in den Zertifikatsspeicher verwendet.
- Einmalige Bestätigungs- und Einladungstoken werden gehasht gespeichert; Bestätigungslinks in Email Logs werden maskiert.
- Erzeugte SEPA-Dateien und Sicherungen sind vertrauliche Dateien und müssen durch Dateisystemrechte und Zugriffskontrolle geschützt werden.

## Transport und Header
- In der Docker-Variante wird TLS im Webserver-Container beendet. Die API ist im internen Docker-Netz erreichbar; `Deployment:TrustForwardedHeaders=true` setzt die Forwarded-Header des lokalen Proxys durch.
- In der Windows-Dienst-Variante beendet Kestrel TLS im selben Prozess wie WebUI und API. Das Zertifikat wird in `Lokaler Computer\Eigene Zertifikate` importiert; der private Schlüssel ist nur für das Dienstkonto und Administratoren lesbar. Der HTTP-Endpunkt bindet an alle Netzwerkschnittstellen und ist im lokalen Netz über HTTP erreichbar; ohne HTTPS werden Zugangsdaten dabei unverschlüsselt übertragen. Mit aktivem HTTPS bindet zusätzlich HTTPS im LAN und HTTP leitet auf HTTPS um. Der Installer legt eine eingehende Firewallregel für den HTTP-Port und bei aktivem HTTPS zusätzlich für den HTTPS-Port im privaten Netzwerkprofil an, beschränkt auf `WeVerein.Api.exe`, und entfernt die Regeln bei Rollback sowie Deinstallation.
- Der Webserver und die API senden `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `X-Permitted-Cross-Domain-Policies: none` und `Permissions-Policy: camera=(), microphone=(), geolocation=()`. In der Windows-Dienst-Variante setzt Kestrel diese Header direkt; die Anwendung liefert WebUI und API unter derselben Adresse aus. Kestrel sendet keinen `Server`-Header; ein `X-Frame-Options`-Header wird bewusst nicht gesetzt, damit die Aufnahme- und Kursansichten eingebettet werden können.
- Bei HTTPS werden `Strict-Transport-Security` und TLS 1.2/1.3 gesetzt. Öffentliche Aufnahme- und Kursansichten bleiben bewusst als iframe einbettbar; deshalb wird keine generelle `frame-ancestors`- oder `X-Frame-Options`-Sperre gesetzt.
- Die Konfigurationsdatei der Windows-Dienst-Variante ist auf das Dienstkonto und Administratoren beschränkt und enthält keine Kennwörter. Der Dienst läuft unter dem virtuellen Dienstkonto `NT SERVICE\WeVerein`; der Programmordner erlaubt ihm nur Lesen und Ausführen, Daten- und Sicherungsordner Schreiben und Ändern.

## Eingabe- und Dateisicherheit
- Eingaben werden serverseitig validiert; unbekannte Felder werden abgelehnt. Fehler werden als strukturierte Problemantworten oder gezielte Statuscodes geliefert.
- Datei-Uploads prüfen Größe, Typ und Kontext; Exporte und Downloads unterliegen denselben Berechtigungen wie die Anzeige. CSV-Exporte neutralisieren Formelausdrücke.
- Massenaktionen sind auf die eigene Organisation und ausdrücklich bestätigte Auswahl begrenzt; Konflikte und Teilergebnisse werden gemeldet.
- Datenbankzugriffe sind organisationsgebunden; öffentliche Links verwendet zufällige Token.

## Datenschutz und Aufbewahrung
- Mitglieder sehen im Mitgliederbereich nur eigene oder ausdrücklich freigegebene Daten.
- Teilnehmerdaten externer Kursanmeldungen werden nach Kursende bereinigt: Kontaktdaten werden gelöscht, `ContactDeletedAt` wird gesetzt; bei Nachweispflicht bleibt der Name mit Kursbezug erhalten, sonst wird anonymisiert. Laufende weitere Kurse schützen die Kontaktdaten.
- Rechnungs- und Zahlungsdaten bleiben für die gesetzliche Aufbewahrung erhalten; die konkrete Frist ist vor Produktivbetrieb rechtlich zu bestätigen.
- Sicherungen werden unverschlüsselt im konfigurierten lokalen Ordner abgelegt. Der Betreiber muss Zugriff auf Dateisystemebene begrenzen und die Aufbewahrung verantworten. Eine automatische Löschung findet nicht statt.
- Betriebsprotokolle und Email Logs enthalten keine Zugangsgeheimnisse oder vollständigen Bestätigungslinks.

## Betriebliche Prüfung und Nachweise
- Health-Endpunkte unter `/api/health` und `/api/health/ready` prüfen Erreichbarkeit und Datenbankbereitschaft.
- Die Wiederherstellung erfolgt außerhalb der Anwendung über `installer/Restore-WeVereinBackup.ps1` mit Prüfsummen- und SQLite-Headerprüfung sowie Sicherung der bisherigen Datenbank.
- Automatisierte Tests prüfen Netzwerk- und Sicherungsparameter, externe Bereitstellungskonfiguration, TLS-Zertifikatsspeicher, Schlüsselpfade, Upload-Limit, Data-Protection-Persistenz, Cookie-Eigenschaften für HTTP und HTTPS, Health-Antworten, Sicherheitsheader, den Produktions-Erststart, Sicherungsläufe und Wiederherstellung. Fachliche Abläufe werden durch Backend- und Playwright-Tests abgesichert; die Hilfsfunktionen des Windows-Dienst-Setups prüft `tests/installer/Test-WindowsServiceHelper.ps1`.

## Offene Punkte vor Produktivfreigabe
- Rechtliche Bestätigung der Aufbewahrungsfristen für Rechnungen und Zahlungsbelege.
- Festlegung von Verantwortlichkeiten für Betrieb, Sicherungen, Zugriff auf Host und Docker sowie Wiederherstellungsübungen.
- Prüfung der Lizenz- und Vertragsunterlagen für Docker und eingesetzte Drittanbieter.
- SMTP-Zustellung und TLS-Zertifikate werden vor Freigabe mit der realen Umgebung geprüft.
- SEPA-Mandatsnachweis, Vorabinformation und Bankrückmeldungen sind mit dem Zahlungsanbieter und rechtlich abzustimmen.
