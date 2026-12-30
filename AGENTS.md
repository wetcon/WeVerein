# Entwicklung
Bei Änderungen an Funktionen, Technik, Start oder Struktur README.md aktualisieren. Nur umgesetzte Funktionen als verfügbar beschreiben.

# Coding Guidelines
- Jede Klasse und jede Methode erhält unabhängig von ihrer Sichtbarkeit eine kurze Beschreibung ihrer Aufgabe und Funktion. Die Beschreibung soll informativ sein und nicht nur den Namen wiederholen.
- In C# XML-Dokumentationskommentare mit `/// <summary>...</summary>` verwenden; in TypeScript JSDoc-Kommentare mit `/** ... */` verwenden.

# Pull Requests und Änderungsprotokoll
- Jeder Pull Request enthält im PR-Text eine **Zusammenfassung** mit den enthaltenen Änderungen. Jede Zeile beginnt mit einem Bindestrich, einem Marker und Doppelpunkt:

  | Marker | Gruppe im Änderungsprotokoll |
  |---|---|
  | `feat:` | Neue Funktionen |
  | `fix:` | Fehlerbehebungen |

  Nur Zeilen mit `feat:` oder `fix:` werden ins Änderungsprotokoll übernommen.

  Beispiel:
  ```markdown
  ## Zusammenfassung

  - feat: Mitglieder nach fehlender Bankverbindung filtern
  - fix: Fehler beim Speichern der Filter korrigieren
  ```

- Die Vorlage in [PULL_REQUEST_TEMPLATE.md](.github/PULL_REQUEST_TEMPLATE.md) wird automatisch eingefügt.
- Änderungen an `main` erfolgen über Pull Requests. Vor dem Merge müssen Backend, Frontend und UI-Tests auf dem aktuellen Stand erfolgreich sein und alle Diskussionen geklärt sein.
- `CHANGELOG.md` wird **nicht von Hand bearbeitet**. Der [Versionsworkflow](.github/workflows/version.yml) schlägt die nächste Patchversion und das aus den PR-Zusammenfassungen erzeugte Protokoll in einem gemeinsamen Pull Request vor. Den Branch `automation/version` ausschließlich dem Workflow überlassen.
- Die Marker und Gruppen werden im Skript [scripts/generate-changelog.py](scripts/generate-changelog.py) gepflegt.
- Ein Release-Tag `v<Anwendungsversion>` muss zum Stand von `AppVersionInfo.Version` in [AssemblyInfo.cs](code/backend/WeVerein.Api/Properties/AssemblyInfo.cs) passen. Der Versionsworkflow wählt PRs anhand ihrer Merge-Commits seit dem im vorherigen Abschnitt gespeicherten Quell-Commit aus; ältere Abschnitte ohne Quell-Commit verwenden den letzten Änderungs-Commit von `CHANGELOG.md` als Ausgangspunkt.

# Zeichensatz
- Alle Dateien werden als **UTF-8 ohne BOM** gespeichert: Quellcode, Konfiguration, Specs, Ideen, Dokumentation, Testdaten und Commits.
- Deutsche Umlaute und Eszett (`ä ö ü Ä Ö Ü ß`) werden als echte Zeichen geschrieben. Verboten sind Umschreibungen wie `ae/oe/ue/ss`, HTML-Entitäten wie `&auml;`, Unicode-Escapes wie `\u00e4` sowie Zeichensatzumwandlungen nach Windows-1252 oder Latin-1.
- Umlaute werden nur dort ersetzt, wo das Zielformat sie technisch nicht zulässt: in Datei- oder Verzeichnisnamen sowie in URLs ausschließlich URL-kodiert (`%C3%A4`). Datei- und Verzeichnisnamen bleiben im Repository deutsch, z. B. `Vereinsübersicht`.
- Beim Prüfen und Bearbeiten die Kodierung berücksichtigen: Die PowerShell-Konsole dieses Rechners verwendet Windows-1252 und zeigt korrektes UTF-8 als Zeichensalat (`prÃ¼fen`). Eine falsche Anzeige ist kein Beleg für eine falsche Datei — Dateien mit `[System.IO.File]::ReadAllBytes` und `[System.Text.Encoding]::UTF8` prüfen oder ein UTF-8-fähiges Werkzeug verwenden.
- Neue Umlaute niemals über die Konsole in Dateien schreiben, solange die Ausgabekodierung nicht auf UTF-8 gesetzt ist; vorher `[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()` setzen oder den Dateiinhalt über den Editor erzeugen.
