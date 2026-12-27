# WeVerein-Frontend

Für die Finanzbuchhaltung und damit als Ablösung für DFBnet Finanz empfehlen wir Odoo. Odoo ist eigenständig und nicht Bestandteil von WeVerein.

## Lokaler Start

Voraussetzungen sind Node.js ab 26 und das .NET 11 SDK. Das Backend verwendet SQLite und legt die Datenbank beim ersten Start unter `data\deinverein.db` im Repository-Verzeichnis an. Der bisherige Dateiname bleibt erhalten, damit vorhandene Datenbanken ohne Umzug weiterverwendet werden. Bei Bedarf kann der Pfad über `ConnectionStrings__Database` als SQLite-Verbindungszeichenfolge geändert werden.

Bei einer leeren Datenbank ohne `Bootstrap__OrganizationName`, `Bootstrap__AdministratorEmail` und `Bootstrap__AdministratorPassword` werden die Standardwerte `MeinVerein`, `admin@meinverein` und das Passwort `admin` angelegt. Eigene Werte können gemeinsam gesetzt werden; das [Bootstrap-Skript](../../scripts/Set-AdministratorBootstrap.ps1) fragt diese Werte ab und setzt sie für die aktuelle PowerShell-Sitzung:

```powershell
# Im Stammverzeichnis des Repositorys ausführen
. .\scripts\Set-AdministratorBootstrap.ps1
dotnet run --project .\code\backend\WeVerein.Api
```

Das Administrationskonto wird nur angelegt, wenn noch kein Konto vorhanden ist. Die Schema-Migrationen werden beim Entwicklungsstart angewendet. Vor Schemaänderungen an einer bestehenden Datenbank ist eine Sicherung erforderlich.

Alternativ startet `docker compose up --build` das Backend. Die Datenbank liegt auch dann unter `data\deinverein.db` auf dem Host; die Data-Protection-Schlüssel liegen in einem bestehenden Docker-Volume. Bootstrap-Variablen sind nur beim ersten Start erforderlich; ohne Angaben greifen auf einer leeren Datenbank die Standardwerte.

Die Datenbankdatei darf nicht in Git eingecheckt oder von mehreren Backend-Instanzen gleichzeitig verwendet werden. Für eine konsistente Sicherung die SQLite-Backup-API verwenden oder das Backend stoppen und die Datenbank einschließlich vorhandener WAL-Dateien sichern. Auch die Data-Protection-Schlüssel müssen gesichert werden.

Im Verzeichnis `code\frontend`:

```powershell
npm ci
npm run dev
```

Vite leitet `/api` standardmäßig an `http://localhost:5246` weiter. Bei einer anderen Backend-Adresse vor dem Start `VITE_API_PROXY_TARGET` setzen. Die Oberfläche und die API müssen auch bei einer Bereitstellung über denselben Ursprung erreichbar sein; der Reverse Proxy muss `/api` an das Backend weiterleiten. Beim Veröffentlichen des Backends (`dotnet publish`) wird das Frontend automatisch gebaut und nach `wwwroot` im Publish-Ordner kopiert, sodass die API die Oberfläche unter derselben Adresse ausliefert. Die lokale Datensicherung wird ausschließlich über den Abschnitt `Backup` in den appsettings konfiguriert und hat keine Oberfläche und keine HTTP-Endpunkte; weitere Hinweise stehen in der Haupt-[README](../../README.md).

## Prüfung

```powershell
npm run build
npm run lint
dotnet test ..\WeVerein.slnx
```

Die Backend-Integrationstests verwenden isolierte In-Memory-Datenbanken. Die UI-Tests verwenden ausschließlich eine separate markierte SQLite-Testdatenbank und geschützte Test-Endpunkte:

```powershell
# Im Stammverzeichnis des Repositorys ausführen
docker compose -p weverein-ui-tests -f .\docker-compose.tests.yml up -d --build
cd .\tests\ui
npm ci
npx playwright install chromium
npm test
```

Der Test-Stack verwendet eigene Ports (Frontend `8082`, API `5077`) und ein eigenes SQLite-Volume. Der Reset ist nur im `Testing`-Umfeld mit `EnableTestEndpoints=true`, dem festgelegten Testdateipfad und der Datenbankmarkierung verfügbar. Nach dem Testlauf den Stack stoppen:

```powershell
# Im Stammverzeichnis des Repositorys ausführen
docker compose -p weverein-ui-tests -f .\docker-compose.tests.yml down
```

Das Test-Volume kann nach Prüfung seines exakten Namens und seiner Zugehörigkeit gezielt entfernt werden.
