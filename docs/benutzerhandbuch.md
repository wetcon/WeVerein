# Benutzerhandbuch

## Meta
- **Stand:** 2026-12-30
- **Bezug:** `code/frontend/src/App.tsx`, `AdministrationPage.tsx`, `ContributionsPage.tsx`, `FamilyGroupsPanel.tsx`, `BlsvAssignmentPage.tsx`, `MemberStatisticsPage.tsx`, `MemberAccess.tsx`, `MembershipCard.tsx`, `CoursesPage.tsx`, `PublicCoursesPage.tsx`, `README.md`

## Worum geht es hier?
WeVerein besteht aus zwei Bereichen. Die **Vereinsverwaltung** ist für Administrierende und Vereinsämter. Der **Mitgliederbereich** ist die persönliche App für Mitglieder. Beide Bereiche sind über den Kopf der Anmeldeseite erreichbar und trennen ihre Sitzungen voneinander.

## Anmeldung
1. Öffnen Sie die Adresse der Anwendung im Browser.
2. Geben Sie E-Mail-Adresse und Passwort ein und wählen Sie bei Bedarf **Angemeldet bleiben**.
3. Über **Zum Mitgliederbereich** wechseln Sie in die Mitglieder-App. Mitglieder melden sich dort mit ihrem persönlichen Zugang an.
4. Vergessen Sie das Passwort, senden Sie sich über **Passwort vergessen?** einen einmaligen Link an die hinterlegte E-Mail-Adresse.

## Vereinsverwaltung
Die dunkle Navigation auf der linken Seite gliedert die Verwaltung in Module. Welche Einträge sichtbar sind, hängt von den Rechten des Kontos ab.

- **Dashboard:** Kennzahlen, aktuelle Änderungen, Handlungsbedarf wie offene Anträge sowie persönlich auswählbare Widgets.
- **Mitglieder:** Mitglieder suchen, filtern, anlegen, bearbeiten, austreten lassen oder endgültig löschen. Die Option **Organisationen als Mitglieder zulassen** unter **Administration → Vereinsdaten** steuert, ob bei der Anlage und im Filter zusätzlich der Mitgliedstyp **Organisation** erscheint; bestehende Organisationsmitglieder verhindern das Ausschalten. Im Profil stehen Stammdaten, Mitgliedschaften, Ehrungen, Finanzen und Zugang. Die Zahlungshistorie zeigt Beiträge, SEPA-Ereignisse und – mit Finanz- und Kurs-Leserecht – ausgeführte Kurs-Einzüge. Der Filter **Gruppe** schränkt die Liste auf Mitglieder mit einer am heutigen Tag gültigen Zuordnung zu genau dieser Gruppe ein und lässt sich mit Status und weiteren Filtern kombinieren; im Bereich **Austritte** gilt er zusammen mit dem festen Status **Ausgetreten**. Unter **Mitglieder → Familiengruppen** wählt man einen Familienbeitrag und sieht nur Mitglieder mit diesem Beitrag sowie je Mitglied die weiteren Personen der Familiengruppe mit Alter, Beiträgen und rot/grünem Regelstatus („OK“ / „Nicht OK“). Die Liste lässt sich nach Regelstatus filtern.
- **BLSV-Bestandserhebung:** In der Mitgliederliste und unter **Verbände → BLSV → Export** erstellt diese Aktion die Excel-Datei für verein360. Hinterlegen Sie vorher unter **Administration**, **Gruppen** je Sparte das Kürzel aus verein360 und markieren Sie die Abteilungen, die für die Verbandsmeldung relevant sind, oder nutzen Sie **Verbände → BLSV → Zuordnen der Gruppen auf Basis der Liste**: Dort importieren Sie die BLSV-Zuordnungsliste als CSV, lassen aktive, relevante Gruppen automatisch abgleichen und ergänzen offene Gruppen manuell. Der Dialog nennt Mitglieder, bei denen noch Angaben oder eine Gruppe mit Kürzel fehlen.
- **Mitgliederstatistiken:** Unter **Verbände → Mitgliederstatistiken** Statistikvorlagen mit Altersstufen, Altersberechnung und optionaler Geschlechteraufschlüsselung pflegen; Auswertungen für einen Stichtag und den Gesamtverein oder ausgewählte Gruppen erstellen, als Tabelle und Balkendiagramm ansehen, als CSV exportieren und bestätigt löschen. Gespeicherte Auswertungen bleiben unverändert. Reguläre Gruppenzugehörigkeiten werden in **Administration → Gruppen → Zuordnungen** mit „Beenden“ samt Zeitraum erhalten; „Zuordnung entfernen“ bleibt die ausdrückliche Korrektur einer irrtümlichen Erfassung.
- **Online-Aufnahme:** Aufnahmeformular konfigurieren und veröffentlichen, Link und iframe-Einbettungscode kopieren, Aufnahmeanträge prüfen und als Mitglied übernehmen.
- **Adressen und Kommunikation:** Kontakte pflegen, E-Mail-Vorlagen, Serien-E-Mails, automatisierte Geburtstags- und Jubiläumsnachrichten sowie Email Logs.
- **Termine, Sitzungen und Aufgaben:** Vereinskalender mit Wochen-, Monats-, Jahres- und Listenansicht, Suche und Sichtbarkeitsfilter; Terminanlage direkt aus dem Kalender mit Schreibrecht, Teilnahmen, bestätigtes Löschen und Einladungen mit Kalenderanhang. Sitzungen mit Tagesordnung, Protokoll, Beschlüssen und Anlagen (Entwürfe mit Schreibrecht bestätigt löschbar), Aufgaben mit Zuständigkeit und Kommentaren (erledigte und abgebrochene Aufgaben mit Schreibrecht bestätigt löschbar), Videomeeting-Verweise und Email Logs.
- **Kurse:** Kursprogramm mit Terminen inklusive Terminwiederholung, Preisen, Zusatzfragen, Kursleitung und Einbettungscode, Teilnehmerdatenbank, gebündelte Kursläufe mit SEPA-Datei sowie Email Logs.
- **Mitglieder App:** Dateiverwaltung mit Gruppenfreigaben, Chat-Moderation und Abstimmungen.
- **Gruppen/Abteilungen:** Gruppen anlegen, Mitglieder zuordnen und Beitragsgruppen festlegen.
- **Verbände:** BLSV-Bestandserhebung exportieren oder die BLSV-Zuordnungsliste importieren und Gruppen den Sparten zuordnen (benötigt Mitgliederlese-, Administrationslese- und für Schreibaktionen Administrationsschreibrecht).
- **Buchhaltung und Finanzen:** Beitragslauf für SEPA-Lastschriften vorbereiten, exportieren, Einzug bestätigen und Rückgaben erfassen.
- **Administration:** Vereinsdaten, Administrierende, Rollen und Berechtigungen, Gruppen, individuelle Felder, Änderungs- und Anmeldeprotokoll, Benachrichtigungen, Papierkorb und Datenqualität. Administrierende können andere Administrationskonten nach Bestätigung löschen; das eigene Konto bleibt dabei geschützt. Unter **Administration → Beiträge** werden Familienbeiträge gekennzeichnet und deren Personengrenzen gepflegt; die Auswertung erfolgt unter **Mitglieder → Familiengruppen**.

## Mitglieder-App
Die Mitglieder-App ist eine installierbare Web-App. Sie zeigt auf **Start** den nächsten Termin, die Abschnitte **Meine Kurse** und **Verfügbare Kurse** sowie **Für Sie** mit Abstimmungen, ungelesenen Chats und eigenen Beiträgen. Die Navigation enthält fünf Tabs: **Start**, **Termine**, **Beiträge**, **Austausch** und **Profil**.

- **Termine:** Persönlicher Kalender mit Wochen-, Monats-, Jahres- und Listenansicht, Suche und Sichtbarkeitsfilter für freigegebene Vereinstermine und bestätigte Kurstermine. Vereinstermine bieten Zu- und Absage; nicht abgesagte Termine die Aktion **In Kalender übertragen** (iCalendar-Datei `.ics`, bei unterstützten Browsern zusätzlich **Teilen**). Der Untertab **Kurse** enthält Kursliste, Anmeldung, Storno und Platzbestätigung.
- **Beiträge:** Zahlungen und Forderungen, Beitragsgruppen, Zahlerübersicht sowie Bankverbindung und SEPA-Mandat.
- **Austausch:** Chat, Forum, Abstimmungen und Dateien.
- **Profil:** eigene Mitgliedsnummer, Kontaktdaten, digitaler Mitgliedsausweis mit QR-Code zur Prüfung am Eingang, Anträge, Ehrungen, Benachrichtigungen, Installation als App, Bereichswechsel und Abmeldung. Die **Prüfansicht** zeigt den QR-Code groß; die öffentliche Seite **Ausweisprüfung** bestätigt den Status **Gültig** oder **Nicht gültig** ohne Anmeldung und ohne Beiträge, Bank- oder Kontaktdaten. Eine Mitgliederliste steht in der Mitglieder-App nicht zur Verfügung.

## Kurse
Kurse werden in der Vereinsverwaltung unter **Kurse → Kursprogramm** angelegt und veröffentlicht. Über **Anzahl der Terminwiederholungen** und **Abstand** erzeugen Sie aus dem ersten Termin zusätzliche Termine (täglich, wöchentlich oder monatlich); der erste Termin bleibt die Vorlage, und die erzeugten Termine lassen sich anschließend einzeln ändern, löschen oder manuell ergänzen. Die Kursleitung können Sie als freien Namen eintragen; zur Auswahl aus der Datenbank erscheinen nur aktive Administrationskonten mit Kurs-Leserecht. Mit der Option **Nur für Mitglieder buchbar** kennzeichnen Sie einen Kurs, der in der öffentlichen Kursansicht sichtbar bleibt, aber nur von Mitgliedern in der App gebucht werden kann. Mitglieder buchen zum Mitgliederpreis in der App. Externe buchen über die öffentliche Kursansicht auf der Vereinswebseite zum Externenpreis. Die öffentliche Ansicht zeigt keine Teilnehmernamen und keine Warteliste.

## Häufige Fragen
### Warum sehe ich einen Menüpunkt nicht?
Menüpunkte und Aktionen hängen von den Rechten Ihrer Rolle ab. Wenden Sie sich an eine Person mit Rollenverwaltungsrecht, wenn Sie Zugriff benötigen.

### Warum kann ich eine Rolle nicht bearbeiten?
Rollen mit Rechten, die Ihr Konto selbst nicht besitzt, sowie Systemrollen sind geschützt. Die neuen Kursrechte können mit Rollenverwaltungsrecht einmalig selbst zugewiesen werden.

### Warum erscheint eine Kursanmeldung erst nach der E-Mail-Bestätigung?
Externe Anmeldungen nutzen ein Double-Opt-in. Der Platz wird eine Stunde reserviert, bis der Link in der E-Mail bestätigt ist.

### Warum sehe ich meine Kursgebühr nicht unter „Meine Beiträge“?
Offene Kursgebühren stehen unter **Meine Kurse**. Ausgeführte Kursabbuchungen und Stornierungen erscheinen in der Zahlungshistorie unter **Beiträge**.

### Wo finde ich beim Umstieg vom DFBnet Hilfe?
Die Verwaltung bietet den DFBNet-Import mit Vorschau und Zuordnung. Hinweise zu Support und Beauftragung stehen auf der [WeVerein-Webseite](https://weverein.de/).

### Welche Felder soll ich für den DFBNet-Import exportieren?
Wählen Sie beim Export aus DFBNet diese Felder aus:

- Mitglieds-Nr
- Nachname
- Vorname
- Abteilungen
- Geburtsdatum
- Geschlecht
- Abteilungen / Beiträge
- Abweichender Zahler BIC
- Abweichender Zahler IBAN
- Abweichender Zahler Mitglied
- Abweichender Zahler Zahlungsart
- Beiträge
- E-Mail
- Eintrittsdatum
- Geburtstag
- Ehrungen
- Kontoinhaber
- Mitgliedszeit
- Mobil
- Ort
- PLZ
- SEPA-Gültigkeitsdatum
- SEPA-Unterschriftsdatum
- SEPA-Mandatsreferenz
- Zahlungsart
- Straße
- Telefon
- BIC
- IBAN
- SEPA-Mandatsmerkmal
- Familiennummer
- Fremder Zahler

Bank- und Mandatsdaten werden nur nach Ihrer ausdrücklichen Auswahl übernommen. Eine Zahlungsart wird nicht gespeichert.
