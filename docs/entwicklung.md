# WeVerein entwickeln

## Meta
- **Stand:** 2026-12-26
- **Bezug:** `code/WeVerein.slnx`, `code/backend/WeVerein.Api/Program.cs`, `code/frontend/vite.config.ts`, `docker-compose.tests.yml`, `.github/workflows/ci.yml`, `data/fc-musterstadt.db`, `data/fc-musterstadt.md`

> **Geltungsbereich:** Aufbau der Anwendung, Konfiguration und isolierte Integrationstests. Die Startbefehle stehen im [Schnellstart](../README.md#schnellstart).

## Vom Browser zur Datenbank

`code/frontend/src/App.tsx` ist der Einstieg in die React-Oberfläche. Vite leitet `/api` an das ASP.NET-Core-Backend weiter. Das Ziel lässt sich über `VITE_API_PROXY_TARGET` ändern. Beim Publish integriert das API-Projekt den Frontend-Build in `wwwroot`. Für den Betrieb mit zwei Containern beschreibt die [Installationsanleitung](installationsanleitung.md) den Proxy.

`Program.cs` registriert Dienste und konfiguriert die Datenbank sowie die HTTP-Pipeline. Die Controller unter `code/backend/WeVerein.Api/Controllers/` definieren Routen und Eingaben. In der Entwicklungsumgebung liefert `/openapi/v1.json` die API-Beschreibung. Bei Änderungen an Zugriffsrechten die [Sicherheitsregeln](sicherheit-und-datenschutz.md) und die Integrationstests im Projekt `WeVerein.Api.Tests` prüfen.

## Daten und Tests

Beim ersten Entwicklungsstart erzeugt das Backend die SQLite-Datei und wendet die EF-Core-Migrationen an. Die Migrationshistorie beginnt mit einer einzigen Initialmigration; ältere lokale Datenbanken mit abweichender Migrationshistorie müssen neu angelegt werden. Die Datenbank läuft im WAL-Modus, damit parallele Lesezugriffe Schreibvorgänge nicht blockieren; dabei können `-wal`- und `-shm`-Dateien neben der Datenbankdatei entstehen. Für eine andere Entwicklungsdatenbank vor dem Start `ConnectionStrings__Database` setzen, etwa auf `Data Source=C:/Temp/weverein-dev.db;Foreign Keys=True`. Automatische Sicherungen sind im lokalen Standardprofil abgeschaltet. Vor einer Schemaänderung eine wiederherstellbare Kopie erstellen.

Die [CI](../.github/workflows/ci.yml) prüft Backend, Frontend und Browser getrennt. Der [Test-Stack](../docker-compose.tests.yml) verwendet die Umgebung `Testing`, ein eigenes Volume und eine separate SQLite-Datei. `Security/UiTestDatabaseGuard.cs` beschränkt die Testendpunkte auf den vorgesehenen Datenbankpfad. Nur diesen Stack für Playwright verwenden. Vor `npm test` unter `tests/ui/` muss `http://localhost:8082/api/testdata/ready` erfolgreich antworten. Beim Aufräumen ausschließlich das zugehörige Compose-Projekt und dessen Testvolume entfernen.

## Lokales Sprachmodell (Herbert)

Herbert und die Mitgliederfilterung per Frage benötigen optional ein lokal betriebenes Ollama. Ein Beispiel für einen getrennten lokalen Dienst liegt unter [`ollama/ollama-compose.yml`](../ollama/ollama-compose.yml). Die Anwendung bleibt ohne Ollama vollständig nutzbar; die Anbindung wird in der Administration unter **Vereinsdaten** aktiviert und konfiguriert (Basis-URL, Modell, Embedding-Modell und öffentliche Wissensquellen). Der Index der öffentlichen Webseiten wird lokal in der Datenbank gespeichert und kann in der Administration aktualisiert werden. Gesprächsverläufe werden nicht gespeichert.

## Beispieldatenbank

Im Ordner `data/` liegt die Beispieldatenbank `fc-musterstadt.db` für den Verein FC Musterstadt. Für Entwicklung und manuelle Prüfungen vor dem Start eine Kopie anlegen und `ConnectionStrings__Database` darauf setzen, zum Beispiel auf `Data Source=C:/Temp/fc-musterstadt.db;Foreign Keys=True`. Die Zugangsdaten für Administrationskonten und Mitgliederbereich stehen in [fc-musterstadt.md](../data/fc-musterstadt.md). Die eingecheckte Datei `data/fc-musterstadt.db` nicht direkt beschreiben, damit sie als Beispieldatenbank unverändert bleibt.
