# WeVerein

WeVerein ist eine Vereinsverwaltungsanwendung für Vereine und Organisationen. Sie soll zentrale Aufgaben der Mitgliederverwaltung und Vereinsadministration an einem Ort unterstützen. Die Software wurde im Verein entwickelt; die langjährige Erfahrung im Einsatz mit DFBnet fließt in die Entwicklung und den DFBnet-Import ein. Das Projekt befindet sich in aktiver Entwicklung; die vorhandenen Anforderungen beschreiben einen größeren Zielumfang als die derzeit umgesetzte Anwendung.

Die Produktwebseite mit Funktionsübersicht, Screenshots und Hinweisen zur Ablösung von DFBnet Verein steht unter [weverein.de](https://weverein.de/).

## Aktueller Funktionsumfang

Der aktuelle Stand konzentriert sich auf:

- Anmeldung und sitzungsbasierte, berechtigungsabhängige Zugriffe; Anzeige der in `code/backend/WeVerein.Api/Properties/AssemblyInfo.cs` gepflegten Anwendungsversion in Anmeldung und Seitenleiste (Haupt- und Nebenversion manuell, Patchversion über einen automatischen Versionsvorschlag); „Passwort vergessen?“ in Vereinsverwaltung und Mitgliederbereich mit neutraler Anforderung, 60 Minuten gültigem Einmal-Link per E-Mail und Beendigung bestehender Sitzungen nach erfolgreichem Zurücksetzen; der Versand erfolgt im Hintergrund, die Anmeldung der Vereinsverwaltung ist je IP-Adresse begrenzt
- Dashboard als Startseite mit berechtigten Kennzahlen, Mitgliederentwicklung, Gruppenzuordnungen, aktuellen Änderungen, Handlungsbedarf und persönlich anpassbaren Widgets; die Widgets für überfällige Aufgaben und anstehende Termine zeigen direkt navigierbare Listen und Aktionen zur Aufgaben- beziehungsweise Terminliste
- Aufgabenverwaltung mit Titel, Beschreibung, Fälligkeit, mehreren zuständigen Administrationskonten, optionaler Gruppenbeschränkung mit Zugriffschutz, Statusfilter sowie Zuständigkeits- und Fälligkeitsfilter, Statuswechsel und chronologischen Kommentaren inklusive Änderungsprotokollierung; erledigte und abgebrochene Aufgaben können mit `tasks.write` nach Bestätigung samt Kommentaren gelöscht werden
- Dateiverwaltung mit verschachtelten Ordnern nach dem Vorbild von OneDrive: Mehrfach-Upload per Auswahl oder Drag-and-drop bis standardmäßig 25 MiB je Datei (`FileStorage__MaxFileSizeBytes` konfigurierbar); neue Dateiinhalte liegen nicht mehr in der Datenbank, sondern im Ordner `Dateiablage` neben der SQLite-Datei oder unter `FileStorage__Root`, Prüfsumme SHA-256 je Datei, Suche über alle Ebenen, Umbenennen, Verschieben, Löschen und Sammeldownload als ZIP. Lesezugriff für Mitglieder wird je Ordner oder Datei an eine oder mehrere Gruppen vergeben und an den Inhalt vererbt. Optional sind ein Ablaufdatum und ein öffentlicher Link je Datei
- Mitgliederprofile als eigene, direkt verlinkbare Seite (Öffnen im aktuellen Tab oder per Strg-Klick/Mittelklick in neuem Tab) und Mitgliederliste mit bestätigter endgültiger Einzel- oder Mehrfachlöschung einschließlich Gruppenbeziehungen, Mitgliedschaften, Statusänderungen und Austritten; Mitglieder können als „Keine Bankverbindung“ markiert und in der Mitgliederliste danach gefiltert werden, und die Mitgliederliste bietet Filter nach Zugangsstatus, Gruppe (gültige Zuordnung am heutigen Tag in der Zeitzone der Organisation), mehreren Ehrungen (mindestens eine zugeordnete Ehrung) und **Jubilaren** (frei wählbares Jahr, Basisart Geburtstag/Mitgliedschaft/Beide), kombinierbar mit Status und weiteren Filtern. Die Auswahl der Spalten und alle Filter liegen in einem gemeinsamen, aufklappbaren Bereich „Filter und Spalten“. Die Jubiläumsstufen (frei pflegbare Jahreslisten für Alter und Mitgliedsjahre) und die Ein-/Ausschalter der Basisarten werden je Organisation unter **Administration → Ehrungen** gepflegt. Ob neben Personen auch Organisationen als Mitglieder zugelassen sind, steuert die Option „Organisationen als Mitglieder zulassen“ unter **Administration → Vereinsdaten**; ohne Freigabe erscheint der Mitgliedstyp bei der Anlage und in Filtern nicht, und die Freigabe kann nicht deaktiviert werden, solange Organisationsmitglieder vorhanden sind. Die Zahlungshistorie des Mitgliederprofils enthält mit `finance.read` und `courses.read` zusätzlich ausgeführte Kurs-Einzüge als Bereich „Kurs“ mit Kurstitel.
- Pflichtgruppe „Hauptverein“, die die Vereinsmitgliedschaft abbildet: Sie entsteht mit dem Eintrittsdatum, und ein Austritt beendet sie zusammen mit allen weiteren Gruppen des Mitglieds
- Überarbeitete Verwaltungsoberfläche mit dunkler, einheitlich aufgebauter und verbreiterbarer Seitenleiste, responsivem Menü und einheitlichen Design-Tokens; die Seitenleiste gliedert sich in Mitglieder (inklusive Online-Aufnahme), Adressen und Kommunikation, Termine, Sitzungen und Aufgaben, Kurse, Mitglieder App (Dateiverwaltung, Chat, Abstimmungen), Gruppen/Abteilungen, Buchhaltung und Finanzen sowie Administration
- Vereinsweit fortlaufende Mitgliedsnummern bei Neuanlage; die Nummer ist im Profil und als optionale Listenspalte sichtbar
- Ehrungen als organisationsgebundener Katalog unter Administration „Ehrungen“ mit Bezeichnung, optionaler Beschreibung, Beitragsbefreiung (Hauptverein oder alle Beiträge) und Aktivstatus; Zuweisung mehrerer Ehrungen im eigenen Profil-Tab „Ehrungen“ mit optionalem Verleihdatum und internem Kommentar, Drei-Punkte-Aktion für Bearbeiten und bestätigtes Entfernen mit sofortigem Speichern, Bestandsschutz deaktivierter Ehrungen und Löschschutz bei Zuordnungen und Beitragsforderungen. Beitragsbefreiende Ehrungen erzeugen befreite Beitragsforderungen und werden im Mitgliederbereich schreibgeschützt ohne Kommentar angezeigt.
- Vereinsadministration mit Konten (einladen, verwalten und nach Bestätigung löschen), Einladungen, Rollen, Gruppen und individuellen Feldern; Einladungslink wird per E-Mail versendet und angezeigt; die E-Mail-Adresse eines gelöschten Administrationskontos kann erneut verwendet werden; im Bereich **Ehrungen** zusätzlich die organisationsgebundenen Jubiläumsstufen für den Jubilarenfilter; die Gruppenliste zeigt jede Gruppe als Karte mit allen Angaben, dem Button „Zuordnungen anzeigen“ und einem Drei-Punkte-Menü für Bearbeiten und Löschen in der Kopfzeile, ohne horizontales Scrollen der Seite
- Hauptbereich „Gruppen/Abteilungen“ mit Übersicht aller Gruppen, aktueller Mitgliederzahl, Mitgliederlisten und Mitgliedszuordnungen
- Vereinslogo-Verwaltung mit getrenntem WeVerein-App-Icon im Markenbereich; Vereinsname und Logo erscheinen auch auf den Anmeldeseiten von Verwaltung und Mitgliederbereich
- Adressbuch mit Kontakten und Verknüpfungen zu Mitgliedern
- CSV-Export ausgewählter Mitglieder und freigegebener Profilfelder sowie vollständiger XML-Export ausgewählter Mitglieder samt direkt zugeordneter Zahler, Kontakte, Beiträge, Gruppen und Finanzdaten (Formatversion 1, ohne feste Auswahlgrenze)
- BLSV-Bestandserhebung als vollständige Excel-Datei aller aktuellen Personenmitglieder mit einer Zeile je Sparte; Spartenkennzeichen je Gruppe mit Vorschlag aus der BLSV-Zuordnungsliste, Geschlecht als optionale Mitgliedsangabe. Die BLSV-Meldung berücksichtigt nur aktive, ausdrücklich als verbandsmeldungsrelevant markierte Gruppen (`Group.IsClubAssociationRelevant`); der Export bleibt gesperrt, solange Pflichtangaben fehlen oder ein Mitglied keiner relevanten Gruppe mit Spartenkennzeichen angehört
- Modulbereich **Verbände** mit **BLSV**: Die BLSV-Bestandserhebung ist über die Menüpunkte **Export** und **BLSV-Bestandserhebung** unter **Verbände → BLSV** erreichbar; die Mitgliederliste bietet die Aktion nicht mehr an. Die Seite **Zuordnen der Gruppen auf Basis der Liste** importiert die BLSV-Zuordnungsliste als CSV, gleicht aktive Gruppen normalisiert ab, setzt eindeutige Spartenkennzeichen ohne bestehende Werte zu überschreiben und bietet für mehrdeutige oder nicht gefundene Gruppen eine manuelle Zuordnung aus der importierten Liste samt Report und Protokollierung
- Mitgliederstatistiken nach Altersstufen im Menübereich **Verbände**: benannte und bearbeitbare Vorlagen mit frei definierten, lückenlosen Altersstufen ab 0, wählbarer Altersberechnung (vollendetes Alter am Stichtag oder Jahrdifferenz) und optionaler Geschlechteraufschlüsselung; Ausführungen für Gesamtverein oder ausdrücklich gewählte Gruppen (auch inaktive und im Papierkorb vorhandene) je Stichtag bis heute, unveränderlich gespeicherte aggregierte Auswertungen mit Tabellen, gestapelten Balkendiagrammen, „Alter unbekannt“, separaten Firmenzahlen, CSV-Export und unabhängigem Löschen. Regulär beendete Gruppenzugehörigkeiten erhalten ihren Zeitraum; die irrtümliche Entfernung bleibt eine ausdrückliche Korrektur
- DFBNet-Datenimport mit Vorschau und Prüfung auf Zahlungsketten zwischen Importzeilen, bestätigter Übernahme, Importentwürfen, Abteilungs- und Beitragszuordnungen sowie ausgewählten Bank- und Mandatsdaten ohne Zahlungsart; beim Nachtragen fehlender Beiträge aus gespeicherten Importdaten bleiben aktuelle und vorgemerkte Beitragszuordnungen derselben Gruppe maßgeblich
- Beitragsgruppen mit Geltungsbereich Hauptverein oder Gruppe (Löschung nur ohne Mitgliedszuordnungen und ohne Gruppenzuordnung), Zuordnung mehrerer Gruppenbeiträge je Gruppe in „Gruppe bearbeiten“ ohne automatische Beitragszuordnung bestehender Mitglieder, je Gruppenbeitrag einstellbar ob obligatorisch (automatische Zuweisung bei Gruppenzuordnung) oder selektiv (nur ausdrückliche Auswahl), verpflichtender Auswahl von Gruppe oder Abteilung bei der Mitgliedszuordnung von Gruppenbeiträgen sowie Auswahl und Änderung der Beitragsgruppe für Hauptverein und Abteilungen am Mitglied; Gruppen mit zugewiesenen Beiträgen können nicht gelöscht werden; Zahlerverwaltung einschließlich externer Zahler; Mitglieder mit der Rolle als Zahler für andere sind in Liste und Profil sichtbar und gegen Löschung geschützt
- Im Mitgliederprofil unter **Stammdaten → Zahlendes Mitglied ändern** können Berechtigte ein anderes Vereinsmitglied als Zahler suchen und zuordnen oder auf Selbstzahlung zurückstellen.
- Familienbeitrag und Familiengruppen: Jede Beitragsgruppe kann unabhängig von ihrem Geltungsbereich als Familienbeitrag (`ContributionGroup.IsFamilyContribution`) gekennzeichnet werden. Für Familienbeiträge mit Jahresbetrag größer als 0 können optional die Personengrenzen `MaxAdults` und `MaxPersonsUpTo18` gepflegt werden. Unter **Mitglieder → Familiengruppen** wählt man einen Familienbeitrag und sieht nur Mitglieder mit gültiger Zuordnung zu diesem Beitrag sowie je Mitglied die weiteren Personen der Familiengruppe mit Alter, Rolle und Beiträgen; die Liste lässt sich nach Regelstatus („Alle“, „OK“, „Nicht OK“) filtern. Zusätzlich zu den Personengrenzen wird geprüft, dass genau ein Mitglied einen Beitrag größer als 0 und alle übrigen Mitglieder der Familiengruppe einen Beitrag von 0 besitzen und dass der Zahler mindestens ein weiteres Familienmitglied hat; eine Familiengruppe nur mit dem Zahler wird als „Nicht OK“ angezeigt. Der Regelstatus erscheint grün als „OK“ oder rot als „Nicht OK“; während des Ladens wird ein Fortschrittsindikator angezeigt. Die Auswertung speichert nichts und verändert keine Zuordnungen oder Beitragsläufe
- Beitragsläufe für SEPA-Lastschriften mit Auswahl einer Abteilung mit Gruppenbeitrag oder des Hauptvereins, Berücksichtigung nur der Mitglieder mit einem der Abteilung zugeordneten Beitrag sowie aller zugeordneten Beiträge je Mitglied, Ausschluss von Mitgliedern mit der Markierung „Keine Bankverbindung“ samt abhängiger Zahllasten, Jahresforderungen mit dem aktuell in der Beitragsgruppe erfassten Jahresbetrag (Änderungen der Beitragsdefinition wirken beim nächsten Lauf), Vorschau übersprungener Beiträge samt Grund, Altersstaffelung, wählbarer Zusammenfassung je Zahlendem oder je Mitglied und Beitragsgruppe, optionaler Vorabinformation per E-Mail an Mitglieder mit hinterlegter E-Mail-Adresse und Versandprotokoll, SEPA-XML-Export nach ISO 20022 `pain.008.001.02` auch ohne Vorabinformation, Download, manueller Einzugsbestätigung und Rückgabe mit erneuter Freigabe
- Persönlicher Mitgliederzugang mit E-Mail-Verifikation, eigenen freigegebenen Profilfeldern (einschließlich schreibgeschützter eigener Mitgliedsnummer) und Benachrichtigungseinstellungen, digitalem Mitgliedsausweis mit QR-Code zur öffentlichen Gültigkeitsprüfung ohne Anmeldung (der Status wird bei jeder Prüfung neu aus der Mitgliedschaft ermittelt) und Selbstbedienungsanträgen mit administrativer Entscheidung, direkten Zahlerbeziehungen, eigenen Beitragsgruppen, Bankverbindung und Online-SEPA-Mandat (inklusive Erteilungsnachweis) sowie sichtbaren Terminen mit Teilnahmeantworten und veröffentlichten Sitzungsunterlagen; Mitgliederprofil mit Zahlungshistorie zu ausgeführten SEPA-Abbuchungen und Stornierungen im Bereich „Zahlungen/Forderungen“. Für ausgewählte oder alle gefilterten Mitglieder ohne aktiven Zugang können berechtigte Administrierende Massen-Einladungen mit Vorschau, Begründung übersprungener Mitglieder, Hintergrundverarbeitung, dauerhaft abrufbarem Ergebnis je Mitglied sowie gezielter Wiederholung fehlgeschlagener Empfänger auslösen; die Aktion erfordert `members.write` und `administration.write`, bereits eingeladene Mitglieder erhalten dabei einen neuen Link und ihr bisheriger Link wird ungültig.
- Termineinladungen per E-Mail mit iCalendar-Anhang, Deep-Link in den Mitgliederbereich (`#termin=<eventId>`), Empfänger- und Überspringervorschau, bestätigtem Versand, Wiederholung nur fehlgeschlagener Empfänger und Email-Logs-Ansicht für das Modul `events`; Mitglieder können Termine und bestätigte Kurstermine aus der Terminübersicht zusätzlich als iCalendar-Datei (`.ics`) in ihren Kalender übertragen oder über das System-Teilen-Menü teilen
- Termine mit Ort, Kapazität und Sichtbarkeit (`Public`, `Internal`, `Group`), mehrzeiliger Beschreibung in Verwaltung und Mitgliederbereich, Sichtbarkeitsfilterung für Mitglieder, Teilnehmerübersicht mit Statusfilter, Änderungsprotokollierung sowie bestätigtem endgültigem Löschen samt Teilnahmen, Einladungen und Hinweisen (mit Sitzungen verknüpfte Termine sind geschützt); die Vereinsverwaltung startet in der Listenansicht und bietet Woche, Monat, Jahr und Liste über ein kompaktes Umschaltfeld, eine standardmäßig eingeklappte Suche mit sofort wirkenden Filtern und die Terminanlage aus dem Kalender. Die Darstellung verwendet die Organisationszeitzone. Orte werden zentral unter Administration „Vereinsdaten“ konfiguriert und in Termin-, Sitzungs- und Kursformularen als Vorschläge angeboten, wobei die Eingabefelder frei überschrieben werden können; neue Termine starten mit leerer Endezeit; erst bei Eingabe der Beginnzeit wird eine leere Endezeit automatisch auf Beginnzeit plus eine Stunde gesetzt
- Lesbare Kalenderabos im Mitgliederbereich: ein öffentlicher Link für öffentliche Vereinstermine sowie ein geheimer, erneuer- und widerrufbarer persönlicher Link für sichtbare Vereinstermine und bestätigte Kurstermine. Kalenderprogramme aktualisieren das Abo nach ihrem eigenen Zeitplan.
- Sitzungen & Protokolle mit eingebetteter Detailseite: Protokoll und Beschlüsse lassen sich mit `meetings.read` als fortlaufendes Dokument lesen und mit `meetings.write` während der Sitzung direkt je Tagesordnungspunkt mitschreiben. Stabile Tagesordnungskennungen erhalten Zuordnungen beim Umsortieren, bisherige Inhalte bleiben unter „Allgemein“ erhalten. Das gespeicherte Protokoll kann mit Leserecht als PDF heruntergeladen werden. Veröffentlichte Unterlagen sind für Mitglieder nur innerhalb der freigegebenen Zielgruppe abrufbar. Noch nicht veröffentlichte Entwürfe können mit `meetings.write` nach Bestätigung samt Tagesordnung, Beschlüssen, Anlagen und verknüpftem Termin gelöscht werden; veröffentlichte und archivierte Sitzungen bleiben geschützt
- Geschützte Anzeige historischer Quelldaten sowie versionsgeprüfte Nachbearbeitung vorhandener Bank- und Mandatsdaten im Mitgliederprofil; Bankverbindungen verwenden ausschließlich die IBAN als Kontokennung und speichern keine Zahlungsart
- Adressen und Kommunikation mit E-Mail-Vorlagen samt Platzhalterprüfung und Vorschau, Zuordnung aktiver Vorlagen zu Systembenachrichtigungen mit Vorschau und Standardtext-Fallback, Serien-E-Mails mit Personensuche über alle Mitglieder und Kontakte mit E-Mail-Adresse, Empfängerfiltern, Vorschau, geplantem oder bestätigtem Versand und Wiederholung fehlgeschlagener Empfänger sowie automatisierten Geburtstags- und Jubiläumsnachrichten; E-Mail-Einwilligung und Automatisierungseinstellung sind am Mitglied und Kontakt pflegbar
- Sammelaktion „E-Mail aus Vorlage“ in der Mitgliederliste: Einzel- oder gefilterte Gesamtauswahl mit Abwahlen in einen Kampagnenentwurf übernehmen, aktive Vorlage wählen, Empfänger prüfen und Versand bestätigen
- Online-Aufnahme mit konfigurierbaren veröffentlichten Aufnahmeformularen (inklusive schreibgeschütztem Freitext, optionalem Freitextfeld und Mehrfachauswahl der je Gruppe freigegebenen Abteilungen samt Beitragsbestätigung), serverseitig validierter öffentlicher Einreichung, Bestätigungsmail im Modul `integrations` und Bearbeitung von Aufnahmeanträgen inklusive Entscheidung und Übernahme als Mitglied mit `Hauptverein`-Mitgliedschaft, gewähltem Hauptvereinsbeitrag und den angegebenen Abteilungen samt Beiträgen; die Aufnahmebestätigung enthält ausschließlich Name, Vorname, Mitgliedsnummer, Beitrag und Abteilungen sowie bei erteiltem SEPA-Mandat die Mandatsreferenz; bei SEPA-Zustimmung werden Bankverbindung und aktives SEPA-Mandat mit Erteilungsnachweis in die Mitgliedsdaten übernommen
- Online-Aufnahme mit direktem Formularlink und Testlink samt iframe-Einbettungscode pro veröffentlichtem Formular auf der normalen Dienstadresse; es werden keine separate Website-API, Integrationen oder API-Zugänge benötigt
- Email-Logs-Übersicht und -Detailansicht für Kommunikation, Mitgliedereinladungen, Termine und Aufnahmebestätigungen mit Modulberechtigungen, Filterung, Status, Fehlermeldung, maskiertem Nachrichtentext und Verknüpfung zum Vorgang
- SMTP-Einstellungen und Web-Push-Konfiguration (VAPID) je Organisation in der Administration unter „Benachrichtigungen“; Passwort und privater Schlüssel werden mit Data Protection verschlüsselt gespeichert, nie zurückgegeben und nie protokolliert (Fallback auf `Smtp__*`- beziehungsweise `WebPush__*`-Umgebungsvariablen bleibt erhalten)
- Lokale Datensicherung als interne Betriebsfunktion ohne Vereinszugang und ohne eigene API oder Oberfläche: Konfiguration ausschließlich im `appsettings`-Abschnitt `Backup` mit absolutem Zielordner, empfohlen auf einem anderen Datenträger, konfigurierbarem Sicherungszyklus und Freiraumschwelle, unverschlüsselten ZIP-Sicherungen mit SQLite-Online-Kopie der Datenbank und der Dateiablage sowie SHA-256-Prüfsumme sowie Fehler- und Freiraumwarnungen per E-Mail und Betriebsprotokoll; keine automatische Löschung von Sicherungen. Eine Wiederherstellung ist nicht Bestandteil der Anwendung und erfolgt durch den Administrator außerhalb der Anwendung.
- Betrieb als Windows-Dienst als gleichwertige Alternative zur Docker-Installation: eigenständiges Inno-Setup `WeVerein-Setup-<Version>.exe` mit Kestrel für WebUI, API und TLS in einem Prozess, virtuellem Dienstkonto `NT SERVICE\WeVerein`, importiertem TLS-Zertifikat aus dem Windows-Zertifikatsspeicher, Firewallfreigabe für HTTP und optional HTTPS, Bereitstellungskonfiguration in `{Datenordner}\config\weverein.json`, Data-Protection-Schlüsseln im Datenordner sowie Upgrade mit Sicherung und Rücknahme und Deinstallation ohne Verlust des Datenordners; die Docker-Bereitstellung bleibt unverändert bestehen
- Kursbuchungen in einem exportierten, noch nicht abgeschlossenen Kurslauf können bis zum Abschluss des Laufs weder storniert noch manuell als bezahlt markiert werden.
- Kursbestätigungs- und Nachrücklinks verwenden die öffentliche Basisadresse der effektiven SMTP-Einstellungen; bei öffentlicher Buchung dient ersatzweise die Anfrageadresse. Kursnachrichten werden erst nach dem Speichern des jeweiligen Zustands versendet; ein dauerhafter Versandauftrag mit Wiederholung ist nicht implementiert.
- Kursbuchungen und Nachrücken werden gegen parallele Änderungen abgesichert; Wartende haben Vorrang und werden bei freien Plätzen vom Hintergrunddienst erneut berücksichtigt. Nach Kontaktlöschung verbergen Kursliste und CSV Zahlerkontaktdaten; für die Abrechnung gespeicherte Rechnungs- und Zahlungsdaten bleiben bestehen, sodass keine vollständige Anonymisierung vorliegt. Bei bereits zuvor kontaktgelöschten Buchungen können außerdem ältere Kopien der Zahler-E-Mail in der Datenbank verbleiben.
- Zusammenarbeit und mobile Nutzung: Abstimmungen mit Einzel-/Mehrfachauswahl, Zeitfenster, Gruppen-/Mitgliedersichtbarkeit und Ergebnisregeln sowie bestätigtem Löschen samt Stimmen durch Administrierende; externe Videomeeting-Verweise für laufende Sitzungen; Direkt- und Gruppenchats mit Gruppenbindung, Meldungen und Moderation sowie bestätigtem Löschen samt Nachrichtenverlauf durch Administrierende mit Mitglieder-Schreibrechten; Mitgliederforum mit öffentlichen und gruppenbezogenen Themen; Zahlungen/Forderungen einschließlich SEPA-Abbuchungen und Stornierungen im Mitgliederbereich; installierbare Web-App (PWA) mit Manifest, Service Worker für statische Ressourcen, Offline-Hinweis, Installationshinweisen, revalidierten Einstiegsdateien und Neuladehinweis bei einer neu aktivierten Anwendungsversion
- Mitglieder-App mit kompaktem Kopf und Startseite: nächster freigegebener Termin mit direkter Zusage oder Absage, Vorschau „Meine Kurse“ und „Verfügbare Kurse“ (bei veröffentlichten Kursen), offene Abstimmung, ungelesene Chats und eigene Beiträge. Stimmabgaben, Mitgliedsanträge und Kursanmeldungen öffnen sich als Blatt über der aktuellen Ansicht; die Zurück-Geste führt zur vorherigen Ansicht. Die Navigation gliedert den Mitgliederbereich in Start, Termine (dort Untertab „Kurse“), Beiträge, Austausch und Profil und bleibt auf schmalen Bildschirmen am unteren Rand erreichbar. Der Link „Hilfe“ in App-Kopf und Profil öffnet den App-Einstieg unter `https://weverein.de/help/index.html#einstieg-2-mitglieder-app`; im Kopf der Vereinsverwaltung und ihrer Anmeldeseite öffnet er die öffentliche Hilfe unter `https://weverein.de/help/` jeweils in einem neuen Tab.
- Kursverwaltung im Adminbereich „Kurse“ mit Kursprogramm (Kursreihen und Einzeltermine, zwei Preise je Kurs für Mitglieder und Externe, Kategorie, Ort, Zusatzfragen, einheitlicher Stornobetrag, Nachweispflicht, Kennzeichnung „Nur für Mitglieder buchbar“; Terminwiederholung mit Anzahl von 0 bis 100 und Abstand täglich, wöchentlich oder monatlich aus dem ersten Termin, anschließend frei bearbeitbare Terminliste mit manuellem Hinzufügen und mindestens einem verbleibenden Termin; bei Eingabe der Startzeit eines Termins wird eine noch leere Endezeit automatisch auf Startzeit plus eine Stunde gesetzt; die Kursliste blendet beendete Kurse standardmäßig aus und bietet dafür die Filteroption „Beendete Kurse ausblenden“), frei wählbarer Kursleitung sowie Zuordnung von Administrationskonten mit Kurs-Leserecht und datensatzbezogenem Zugriff, öffentlicher einbettbarer Kursansicht (`?kurse=<organizationId>`, optional gefiltert nach Kategorie oder Einzelkurs) und Direktlink/iframe-Einbettungscode. Kurse mit der Kennzeichnung „Nur für Mitglieder buchbar“ bleiben in der öffentlichen Kursansicht sichtbar, werden dort gekennzeichnet und bieten keine externe Anmeldung. Externe buchen zum Externenpreis mit zwingender SEPA-Verbindung, getrennt erfassbarem Zahler und Double-Opt-in; unbestätigte Reservierungen laufen nach einer Stunde ab, die gemeinsame Ratenbegrenzung `PublicForms` gilt auch für die Online-Aufnahme. Mitglieder buchen in der App zum Mitgliederpreis für sich selbst und können im Anmeldeblatt zusätzlich Personen aus ihrer Zahlergemeinschaft (Mitglieder derselben Zahlergemeinschaft nach `ContributionPayerAssignment`) mitbuchen; für jede Person entsteht eine eigene Mitgliedsanmeldung mit deren Zahlerzuordnung. Automatische Warteliste mit Nachrücken und 24 Stunden Bestätigungsfrist, Teilnehmerdatenbank mit Buchungshistorie, CSV-Export, E-Mail an Teilnehmende, Kontaktlöschung nach Kursende mit Namenserhalt bei Nachweispflicht, gebündelte Kursläufe mit SEPA-Datei (`CourseDirectDebit`) über die vorhandene Vorlage, manueller Bezahlerfassung, Einzugsbestätigung und Rückgabe sowie Kurs-Einzüge in der Zahlungshistorie (im Mitgliederprofil nur mit `finance.read` und `courses.read`). Neue Rechte `courses.read` und `courses.write`, die nicht automatisch an bestehende Konten verteilt werden; Kursläufe erfordern für die Anzeige zusätzlich `finance.read` oder `finance.write` und für das Anlegen, Erzeugen, Bestätigen, Zurückgeben und Löschen zusätzlich `finance.write`; Email Logs im Modul `courses`.
- Das Profil der Mitglieder-App führt zu Kontaktdaten, Anträgen und Benachrichtigungen sowie zu Bereichswechsel, Hilfe und Abmeldung. Anträge auf Auslagenersatz verlangen Beschreibung, Betrag in Euro und mindestens einen Beleg als PDF oder JPG/JPEG (höchstens fünf Belege mit je höchstens 10 MiB); Mitglieder und berechtigte Administrierende sehen und laden die unveränderlichen Belege, die zehn Jahre ab dem Ende des Entscheidungsjahres aufbewahrt und danach automatisch gelöscht werden. Eine Mitgliederliste ist im Mitgliederbereich nicht verfügbar. In der Vereinsverwaltung und auf den Anmeldeseiten steht der Bereichswechsel und der Link „Hilfe“ zur öffentlichen WeVerein-Hilfe in der Kopfleiste. Im Browser öffnet „Als App installieren“ den Installationsdialog oder die passende Anleitung; im installierten Modus entfällt die Aktion.
- Unter „Austausch“ bietet der Chat eine Gesprächsliste mit Vorschauen und Zählern für ungelesene Nachrichten sowie automatisch aktualisierte Verläufe, auf schmalen Bildschirmen im Vollbild. Über „Neuer Chat“ lassen sich Mitglieder nach Vor- oder Nachnamen suchen. Ein Klick auf einen Treffer oder Enter im Suchfeld bei genau einem Treffer öffnet den Direktchat. Das Mitgliederforum trennt vereinsweite und gruppenbezogene Themen in eigene Untertabs mit Themenlisten und Diskussionen. Auf schmalen Bildschirmen scrollen die Foren-Untertabs bei Bedarf seitlich innerhalb ihrer eigenen Leiste. „Dateien“ zeigt die für die eigenen Gruppen freigegebenen Vereinsdateien zum Ansehen und Herunterladen.
- Das Verwaltungs-Dashboard zeigt unter „Handlungsbedarf“ offene Mitgliedsanträge mit Direktlinks und die Anzahl offener Aufnahmeanträge mit einem Link zu „Mitglieder → Aufnahmen“. Freigegebene Abstimmungsergebnisse erscheinen in der Vereinsverwaltung und im Mitgliederbereich als horizontales Balkendiagramm mit ergänzender Ergebnistabelle.
- Änderungsprotokoll, Anmeldeprotokoll mit getrennten Tabs für Vereinsverwaltung und Mitgliederbereich, Datenqualitätsprüfung und Papierkorb

Für E4 besteht das Epic ausschließlich aus SEPA-Zahlungen/Überweisungen und Beitragsläufen; weitere E4-Funktionen sind nicht Bestandteil der Anforderungen.

- Terminabsagen mit optionalem Grund und persönliche Hinweise zu Änderungen von Zeit und Ort. Die Glocke im Mitgliederbereich führt zu gelesenen und ungelesenen Hinweisen sowie zur Geräte- und Kanalauswahl. Web Push ist optional.

## Buchhaltung und DFBnet Finanz

Für die Finanzbuchhaltung und damit als Ablösung für DFBnet Finanz empfehlen wir **Odoo**. WeVerein erzeugt die SEPA-Dateien für Beitrags- und Kursläufe, führt aber selbst keine Finanzbuchhaltung. Odoo ist eine eigenständige Software und nicht Bestandteil von WeVerein.

## Technologie

- **Frontend:** React, TypeScript und Vite
- **Backend:** ASP.NET Core Web API mit .NET 11
- **Datenhaltung:** SQLite im WAL-Modus und Entity Framework Core
- **Tests:** .NET-Integrationstests und Playwright-UI-Tests
- **GitHub Actions:** Die JavaScript-Actions verwenden intern Node.js 24. Für Frontend-Build und UI-Tests richten die Workflows Node.js 26 ein.
- **Lokaler Betrieb:** Frontend und Backend einzeln, Backend mit Docker Compose oder als Windows-Dienst

## Schnellstart

[Entwicklerdokumentation](docs/entwicklung.md): Aufbau, API, Datenbank und isolierte Tests.

Voraussetzungen für den lokalen Start sind das .NET 11 SDK und Node.js ab 26.

1. Öffnen Sie in PowerShell das Repository-Verzeichnis.
2. Starten Sie das Backend:

   ```powershell
   dotnet run --project .\code\backend\WeVerein.Api
   ```

   Bei einer leeren Datenbank ohne Bootstrap-Angaben werden automatisch der Verein `MeinVerein` und das Administratorkonto `admin@meinverein` mit dem Passwort `admin` angelegt. Eigene Werte können wie bisher vorab über `. .\scripts\Set-AdministratorBootstrap.ps1` gesetzt werden.

3. Öffnen Sie ein zweites Terminal und starten Sie das Frontend:

   ```powershell
   cd .\code\frontend
   npm ci
   npm run dev
   ```

Vite zeigt nach dem Start die lokale Adresse der Anwendung an. Die Entwicklungsumgebung leitet API-Anfragen standardmäßig an `http://localhost:5246` weiter. Das Backend legt die SQLite-Datenbank beim ersten Start unter `data\deinverein.db` an. Der bisherige Dateiname bleibt erhalten, damit vorhandene Datenbanken ohne Umzug weiterverwendet werden.

Alternativ starten die Skripte im Repository-Stamm das Frontend direkt:

- `.\Start-Npm-Debug.ps1` startet den Vite-Entwicklungsserver im Debug-Modus (Standard `http://localhost:5173`) und installiert bei Bedarf die npm-Pakete.
- `.\Start-Npm-Release.ps1` erstellt den Produktions-Build (`npm run build`) und startet den Vorschau-Server im Release-Modus (Standard `http://localhost:4173`).

Beide Skripte leiten `/api` an `http://localhost:5246` weiter; mit `-ApiProxyTarget` und `-Port` lassen sich Backend-Adresse und Port anpassen. Für einen produktiven Betrieb wird `dist` über einen Reverse Proxy ausgeliefert; der Vorschau-Server dient dem lokalen Prüfen des Release-Builds.

Alternativ lässt sich das Backend mit `docker compose up --build` starten. Beim ersten Start einer leeren Datenbank gelten ohne Bootstrap-Variablen dieselben Standardwerte (`MeinVerein`, `admin@meinverein`, `admin`). Der Container liefert die gebaute Oberfläche unter derselben Adresse wie die API aus (Standard `http://localhost:5246`); für die Entwicklung kann das Frontend weiterhin separat mit Vite gestartet werden.

### Anwendung veröffentlichen (Publish)

`dotnet publish` baut das Frontend automatisch mit (`npm ci`, falls `node_modules` fehlt, und `npm run build`), kopiert die gebaute Oberfläche aus `code/frontend/dist` nach `wwwroot` und erzeugt eine ausführbare Anwendung inklusive WebUI:

```powershell
dotnet publish .\code\backend\WeVerein.Api\WeVerein.Api.csproj -c Release -o .\publish
```

Auf einem Windows-Buildrechner enthält `.\publish` unter anderem:

- `WeVerein.Api.exe` – ausführbarer Server für API und WebUI
- `wwwroot/` – gebaute WebUI (`index.html`, `assets/`, Icons)
- `appsettings.json` – Konfiguration (Datenbank, `Urls`, Datensicherung, Bootstrap)

Auf dem Zielrechner wird `WeVerein.Api.exe` gestartet; die Oberfläche ist danach auf derselben Adresse und demselben Port wie die API erreichbar, zum Beispiel `http://localhost:5246`. Ein separater Webserver oder Reverse Proxy ist dafür nicht erforderlich. Voraussetzung für das Veröffentlichen ist Node.js ab 26/npm auf dem Buildrechner; auf dem Zielrechner wird nur die veröffentlichte Anwendung benötigt (bei framework-abhängigem Publish zusätzlich die passende .NET-Runtime). Für den Zugriff aus anderen Netzen wird HTTPS empfohlen; über HTTP werden Zugangsdaten und Sitzungscookies unverschlüsselt übertragen. Die WebUI wird nicht in `wwwroot` ausgeliefert, wenn `SkipFrontendBuild=true` gesetzt ist und zuvor kein `dist` gebaut wurde; der Docker-Build erledigt den Frontend-Build in einer eigenen Stage.

Für Mitgliedereinladungen, Passwort-Resets, Vorabinformationen für SEPA-Beitragsläufe, Systembenachrichtigungen sowie Serien- und Automatisierungsnachrichten werden die SMTP-Angaben (`Host`, `Port`, `From`, `PublicBaseUrl`, optional `Username` und Passwort) je Organisation in der Administration unter „Benachrichtigungen“ im Bereich „E-Mail-Versand (SMTP)“ gepflegt. Das Passwort wird mit Data Protection verschlüsselt gespeichert, nie zurückgegeben und nie protokolliert. Die `appsettings.json` enthält keinen `Smtp`-Abschnitt mehr; für Bereitstellungen bleibt der Fallback über `Smtp__*`-Umgebungsvariablen erhalten. Der Versand verwendet STARTTLS. Ohne vollständige Konfiguration meldet der Versand einen Fehler; vorhandene Funktionen bleiben nutzbar. Für SEPA-Beitragsläufe werden Gläubiger-ID (`sepaCreditorIdentifier`), Gläubiger-IBAN (`sepaCreditorIban`), optional Gläubigername und Gläubiger-BIC sowie die Standard-Vorabfrist (`sepaPreNotificationLeadDays`, Vorgabe 14) in den Systemeinstellungen der Organisation hinterlegt. Die Vorabinformation ist optional; die Lastschriftdatei kann auch ohne sie erzeugt werden.

### Kalender abonnieren

Unter **Termine → Kalender abonnieren** können Mitglieder den öffentlichen Link anzeigen und einen persönlichen Link erzeugen. Die Adresse lässt sich im Kalenderprogramm als Internetkalender per URL abonnieren; die Installation muss dafür öffentlich über HTTPS erreichbar sein. Im klassischen Outlook führt der Weg über **Kalender öffnen → Aus dem Internet**, in Outlook.com und Outlook im Web über **Kalender hinzufügen → Vom Web abonnieren**, nicht über den einmaligen Datei-Upload. Der öffentliche Link zeigt allen Abrufenden öffentliche Vereinstermine. Der persönliche Link ist geheim: Wer ihn kennt, kann die sichtbaren Termine und bestätigten Kurstermine des Mitglieds lesen. Er kann erneuert oder widerrufen werden; bei Sperrung des Mitgliederzugangs wird er ungültig. Bereits von Kalenderprogrammen gespeicherte Daten können dort verbleiben. Betreiber müssen persönliche Linkpfade in Zugriffs- und Proxy-Protokollen ausblenden und den Data-Protection-Schlüsselring dauerhaft schützen; bei dessen Verlust müssen Mitglieder ihre Links neu erzeugen. Die Häufigkeit des Abrufs bestimmt das Kalenderprogramm, nicht WeVerein.

Die E-Mail-Adresse eines Mitgliederzugangs muss über alle Vereine hinweg eindeutig sein. Die Mitgliedersitzung ist von der Administrationssitzung getrennt; der Mitgliederbereich zeigt die eigenen Zahlerzuordnungen, freigegebene Profilfelder, Benachrichtigungseinstellungen, Anträge, Bankverbindung und Online-SEPA-Mandat, digitalen Mitgliedsausweis mit öffentlich prüfbarem QR-Code sowie sichtbare Termine und veröffentlichte Sitzungsunterlagen. Eine Mitgliederliste ist im Mitgliederbereich nicht verfügbar.

### Vorlagen für Benachrichtigungen

Beim Update die SQLite-Datenbank sichern und die Migration `AddNotificationEmailTemplates` über den bestehenden Migrationsprozess anwenden. Bestehende Systembenachrichtigungen verwenden ohne Zuordnung weiterhin unverändert ihren eingebauten Standardtext. Eine zugeordnete Vorlage darf nur die gemeinsamen und die für die jeweilige Benachrichtigungsart zulässigen Platzhalter verwenden und muss im Nachrichtentext alle Pflichtplatzhalter enthalten; sie kann nicht deaktiviert oder gelöscht werden, solange die Zuordnung besteht. Ist eine zugeordnete Vorlage zum Versandzeitpunkt nicht mehr aktiv, wird der Standardtext verwendet.

### Terminbenachrichtigungen und Web Push

Vor dem Update die SQLite-Datenbank sichern und die Migrationen `EventNotifications` und `AddWebPushSettings` über den bestehenden Migrationsprozess anwenden. Die Zentrale funktioniert ohne Schlüssel und ohne externe Push-Dienste. Sie berücksichtigt bestätigte Teilnahmen und nachgewiesene Einladungen ohne Antwort bei weiterhin sichtbaren Terminen. Ab diesem Update wird der Empfängerkreis einer bestätigten Einladung unabhängig vom E-Mail-Erfolg gespeichert. Frühere Einladungen ohne eindeutige Mitgliedszuordnung werden nicht nachträglich rekonstruiert.

Bei einer frischen Installation erzeugen der Docker-Installer und das Windows-Dienst-Setup auf Wunsch ein VAPID-Schlüsselpaar für Web Push. Dafür sind weder Node.js noch npm, npx oder ein Internetzugang erforderlich. Die Anwendung erzeugt das P-256-Schlüsselpaar beim Erststart selbst und speichert öffentlichen Schlüssel, Kontaktadresse und den mit Data Protection verschlüsselten privaten Schlüssel in der Datenbank; der private Schlüssel verlässt den Serverprozess nicht. Die Werte sind anschließend in der Administration unter **Benachrichtigungen → Web Push (VAPID)** sichtbar und änderbar. Alternativ kann ein Schlüsselpaar weiterhin manuell erzeugt, beispielsweise mit `npx web-push generate-vapid-keys`, und in der Administration eingetragen werden: Der öffentliche Schlüssel wird dort angezeigt und ist änderbar; der private Schlüssel wird verschlüsselt gespeichert und nie wieder angezeigt. Für die Kontaktadresse eine `mailto:`- oder `https:`-Adresse angeben. Gespeicherte Werte gelten sofort für neue Registrierungen und den Versand, ohne Neustart. Ein Wechsel des Schlüsselpaars erfordert eine erneute Browserregistrierung.

Alternativ oder als Fallback ohne gespeicherte Organisationseinstellungen können die VAPID-Werte über die Serverkonfiguration gesetzt werden. `WebPush__Mode` steuert die Betriebsart (`WebPush` als Standard, `Simulation` nur in `Development`/`Testing`):

| Umgebungsvariable | Wert |
|---|---|
| `WebPush__Mode` | `WebPush` (Standard) oder `Simulation` nur für Entwicklung/Tests |
| `WebPush__PublicKey` | Öffentlicher VAPID-Schlüssel im Base64url-Format (Fallback) |
| `WebPush__PrivateKey` | Privater VAPID-Schlüssel im Base64url-Format, ausschließlich serverseitig (Fallback) |
| `WebPush__Subject` | Kontaktadresse der Installation, z. B. `mailto:technik@example.org` (Fallback) |

Bei Docker Schlüssel über die gespeicherte Administration oder als vertrauliche Container-Umgebungsvariable übergeben. Den ASP.NET-Data-Protection-Schlüsselbund dauerhaft sichern; ohne ihn lassen sich gespeicherte Zugangsdaten nach einem Neuaufsetzen des Volumes nicht mehr entschlüsseln. Die API verwendet `Lib.Net.Http.WebPush` und benötigt ausgehendes HTTPS zu den unterstützten Push-Diensten von Google, Mozilla, Apple oder Microsoft. Nur eine versendende API-Instanz je Datenbank betreiben.

Mitglieder öffnen **Profil → Benachrichtigungen → Meine Geräte**, erlauben Push auf dem aktuellen Gerät, senden eine Testnachricht und wählen Push je Anlass. Wird die Web-App oder der Tab wieder in den Vordergrund geholt oder besteht wieder eine Verbindung, lädt der Mitgliederbereich Termine und Zähler neu und meldet ein vorhandenes Browserabonnement erneut an, sodass ein abgelaufener oder verlorener Geräteeintrag ohne Neuanmeldung wiederhergestellt wird. Eine Abmeldung entfernt die Gerätezuordnung. Push enthält nur einen neutralen Anlass, der Link prüft die Berechtigung erneut. Auf iPhone und iPad funktioniert Push nur in der über den Home-Bildschirm installierten Web-App (iOS 16.4 oder neuer) mit HTTPS und erteilter Mitteilungsfreigabe; die Benachrichtigungsansicht nennt die jeweilige Voraussetzung. Push kann ausfallen oder verspätet eintreffen. Es gibt keine automatische Ersatz-E-Mail. Gelesene Hinweise werden nach 30 Tagen, ungelesene nach 90 Tagen beim täglichen Bereinigungslauf entfernt.

Echter Empfang erfordert einen sicheren Browserkontext. Lokal ist `localhost` möglich, im LAN ist ein auf dem Mobilgerät vertrauenswürdiges HTTPS-Zertifikat erforderlich. Auf iPhone und iPad die App vom Home-Bildschirm starten. Zum Prüfen die Ansicht nach Auslösen der Testnachricht schließen und zusätzlich eine Absage von einem zweiten Gerät auslösen. Eine Annahme durch den Dienst bestätigt keinen Empfang.

Für isolierte Tests in `Development` oder `Testing` kann `WebPush__Mode=Simulation` gesetzt werden. Der UI-Teststack verwendet diesen Modus. Testgeräte benötigen weder Schlüssel noch Systemfreigabe; die Übergabe erfolgt ausschließlich lokal. Die Simulation ist im Produktivbetrieb gesperrt. Die automatisierten Tests laufen mit `dotnet test code/WeVerein.slnx --filter FullyQualifiedName~NotificationTests` und im UI-Teststack unter `tests/ui` mit `npx playwright test E15-F1 E1-F3-S1`.

### Serverinstallation und Betrieb

Der Ordner [installer](installer) enthält alles, was für eine Installation auf einem Windows-Rechner mit Docker verteilt wird; die Schritte stehen in [installer/LIESMICH.md](installer/LIESMICH.md). Der PowerShell-Installer `installer/Install-WeVerein.ps1` erfragt unter anderem Datenverzeichnis und Datenbankdateinamen, erzeugt `.env` und die Compose-Dateien, verwendet die im Offline-Paket mitgelieferten Images oder lädt sie aus der GitHub Container Registry und startet, aktualisiert oder entfernt den Stack; für HTTPS erzeugt `installer/New-WeVereinCertificate.ps1` auf Wunsch ein selbstsigniertes Zertifikat als PFX- und CER-Datei, und auf ausdrücklichen Wunsch stellt `installer/New-WeVereinAcmeCertificate.ps1` per `acme.sh` und IONOS DNS-01 ein öffentliches Let's-Encrypt-Zertifikat als PFX-Datei aus oder erneuert es. Der Ordner [installer-windows-service](installer-windows-service) enthält das Inno-Setup-Skript, die internen Hilfsskripte und die für Anwender bestimmte Inbetriebnahme-Anleitung [installer-windows-service/LIESMICH.md](installer-windows-service/LIESMICH.md) für die Windows-Dienst-Variante ohne Docker; das Setup fragt unter anderem Datenordner (Vorgabe `C:\ProgramData\WeVerein`), Sicherungsordner und Datenbankdateinamen (Vorgabe `weverein.db`) ab, legt die Anleitung im Installationsordner ab und bietet sie auf der Abschlussseite zur Anzeige an. Das Setup wird mit `scripts/New-WindowsServiceSetup.ps1` gebaut und als `WeVerein-Setup-<Version>.exe` mit SHA-256-Prüfsumme veröffentlicht. Der Workflow [.github/workflows/release.yml](.github/workflows/release.yml) veröffentlicht nach bestandenen Tests das Offline-Paket mit den mitgelieferten Docker-Images und das Windows-Dienst-Setup als GitHub-Release; Docker-Images werden derzeit nicht in eine Registry hochgeladen. Lokal erzeugt `scripts/New-InstallerPackage.ps1 -Build` das Offline-Paket; der Workflow wird manuell auf `main` gestartet, liest die Version aus `AssemblyInfo.cs` und legt den passenden Versionstag, zum Beispiel `v1.0.24`, erst beim Veröffentlichen an. Ein Tag-Push startet keinen Workflow. Aufbau und Veröffentlichung beschreiben die [Übersicht der Installationsanleitungen](docs/installationsanleitung.md), die [Installationsanleitung Docker](docs/installationsanleitung-docker.md) und die [Installationsanleitung Windows-Dienst](docs/installationsanleitung-windows-dienst.md). TLS wird im Webserver-Container beendet; die API ist nur im internen Docker-Netz erreichbar. In der Windows-Dienst-Variante beendet Kestrel TLS selbst, liefert WebUI und API in einem Prozess aus und öffnet den HTTP-Port und bei aktivem HTTPS zusätzlich den HTTPS-Port im privaten Firewallprofil. Betriebsüberwachung, Updates, Sicherung, Wiederherstellung mit `installer/Restore-WeVereinBackup.ps1` und das Verhalten bei Ausfällen externer Dienste stehen im [Betriebshandbuch](docs/betriebshandbuch.md); die Sicherheits- und Datenschutzprüfung in [docs/sicherheit-und-datenschutz.md](docs/sicherheit-und-datenschutz.md); die Beschaffung und Erneuerung eines öffentlichen Let's-Encrypt-Zertifikats für eine IONOS-Subdomain mit `acme.sh` in [docs/tls-zertifikat-ionos-acme-sh.md](docs/tls-zertifikat-ionos-acme-sh.md). Die API bietet `/api/health` und `/api/health/ready` für Überwachung und Container-Healthchecks. Im Produktionsmodus startet eine leere Datenbank nur mit expliziten Bootstrap-Angaben; der Standardzugang bleibt Entwicklung und Test vorbehalten.

Das Windows-Dienst-Setup erkennt eine bereits installierte neuere WeVerein-Version, zeigt beide Versionsnummern an und bricht vor Änderungen am Dienst oder an Dateien ab.

### Lokale Datensicherung konfigurieren

Die lokale Datensicherung ist eine interne Betriebsfunktion. Sie ist nicht Teil der Vereinsnavigation, hat **keine HTTP-Endpunkte und keine Bedienoberfläche** und wird nicht über Vereinsrollen gesteuert. Alle Einstellungen werden ausschließlich im Abschnitt `Backup` der `appsettings.json` beziehungsweise `appsettings.{Environment}.json` hinterlegt. Änderungen an den Einstellungen werden nach einem Neustart des Backends wirksam.

Eine Wiederherstellung ist nicht Bestandteil der Anwendung. Der Administrator beziehungsweise Betreiber stellt die Datenbank außerhalb der Anwendung aus einer Sicherungsdatei wieder her. Das Sicherungsarchiv `weverein-*.zip` enthält die Datenbank unter ihrem ursprünglichen Dateinamen und die gesicherten Dateien unter `Dateiablage`. Ältere ZIP-Sicherungen enthalten die Datenbank unter `datenbank.db`. Zur Wiederherstellung die Datenbank entnehmen und gegebenenfalls auf den konfigurierten Namen umbenennen sowie die gesicherte Dateiablage zurückkopieren (`FileStorage__Root`, Standard `Dateiablage` neben der Datenbank); Datenbank und Dateiablage gehören zusammen. Ältere Sicherungen ohne Dateiablage sind einfache SQLite-Dateien mit der Endung `.db`.

#### Einstellungen im Abschnitt `Backup`

| Schlüssel | Beschreibung |
|---|---|
| `Enabled` | `true` aktiviert den Hintergrunddienst für planmäßige Sicherungen; `false` deaktiviert planmäßige Sicherungsläufe. |
| `DatabaseReference` | Frei wählbare Bezeichnung der gesicherten Datenbank, Standard `default`. Sie wird in den Sicherungsläufen und Dateinamen geführt. |
| `TargetPath` | **Absoluter Pfad** zum vorhandenen, beschreibbaren Zielordner, zum Beispiel `C:\WeVerein-Sicherungen` oder `/backup`. Ein anderer Datenträger beziehungsweise Einhängepunkt als für die SQLite-Datenbank wird empfohlen; bei gleichem Datenträger erfolgt eine Warnung. Relative Pfade und `~` werden abgelehnt. |
| `Schedule` | Sicherungszyklus in Minuten (1 bis 525600), Standard `1440` (täglich). |
| `RetentionPeriod` | Aufbewahrungsfrist in Tagen (1 bis 36500), Standard `30`. Der Wert wird in `RetainUntil` der Sicherungsläufe dokumentiert; eine automatische Löschung findet bewusst nicht statt. |
| `FreeSpaceWarningBytes` | Freiraumschwelle in Bytes, Standard `104857600` (100 MB). Unterschreitet der freie Speicher im Zielordner diesen Wert, wird eine Warnung per E-Mail gemeldet. |
| `NotificationEmail` | E-Mail-Adresse für Warnungen und Fehlermeldungen zu Sicherungsläufen. |
| `WorkerIntervalSeconds` | Prüfintervall des Hintergrunddienstes in Sekunden, Standard `60`. Der Dienst prüft dabei, ob der nächste Sicherungslauf gemäß `Schedule` fällig ist. |

Beispiel für `code/backend/WeVerein.Api/appsettings.Development.json` oder `appsettings.json`:

```json
{
  "Backup": {
    "Enabled": true,
    "DatabaseReference": "default",
    "TargetPath": "C:\\WeVerein-Sicherungen",
    "Schedule": 1440,
    "RetentionPeriod": 30,
    "FreeSpaceWarningBytes": 104857600,
    "NotificationEmail": "betrieb@verein.example",
    "WorkerIntervalSeconds": 60
  }
}
```

#### Zielordner vorbereiten

1. Legen Sie den Zielordner vor dem Start des Backends an, zum Beispiel auf einem anderen Laufwerk als die Datenbank:

   ```powershell
   New-Item -ItemType Directory -Force C:\WeVerein-Sicherungen
   ```

2. Die Standarddatenbank liegt unter `data\deinverein.db` im Repository. Wählen Sie deshalb einen Zielordner auf einem anderen Laufwerk wie `C:\WeVerein-Sicherungen`. Wenn Sie die Datenbank über `ConnectionStrings__Database` auf ein anderes Laufwerk verschieben, wählen Sie entsprechend wiederum einen abweichenden Datenträger.
3. Der Ordner muss für das Backend-Konto beschreibbar sein. Der Pfad bezeichnet immer einen Ordner, keine Datei. Die Sicherungsdateien werden automatisch mit Zeitstempel und Prüfsumme im Ordner abgelegt.
4. Prüfen Sie die Konfiguration: Bei nicht vorhandenem oder nicht beschreibbarem Zielordner oder ungültigen Werten wird der Sicherungslauf als fehlgeschlagen erfasst und per E-Mail gemeldet. Ein identischer Datenträger führt dagegen zu einer Warnung; Sicherung und Datenbank können gemeinsam ausfallen.

Beim Start über Docker liegt die Datenbank unter `/data/deinverein.db`. Hängen Sie für die Sicherung einen weiteren Host-Ordner auf einem anderen Laufwerk als separates Volume ein, zum Beispiel in `docker-compose.yml`:

```yaml
    volumes:
      - ./data:/data
      - C:/WeVerein-Sicherungen:/backup
```

Als `Backup:TargetPath` tragen Sie dann `/backup` ein. Der Zielordner muss beschreibbar sein; ein separater Datenträger schützt vor dem gemeinsamen Ausfall von Datenbank und Sicherung.

Ausführliche Hinweise zu Konfiguration, Datenbanksicherung und Tests stehen in der [Frontend-README](code/frontend/README.md).

### Mitgliederdaten aus einer Datenbank entfernen

Das Skript [scripts/purge-member-data.py](scripts/purge-member-data.py) entfernt aus einer SQLite-Datenbank Mitglieder mit allen abhängigen Daten, Logs, Termine, Sitzungen mit Tagesordnung und Beschlüssen, Chats, Foren, Aufgaben, Dateien, Kontakte, Kurse, Anträge und Einladungen. Gruppen, Administratoren und Rollen, Beitragsmodelle, Beitragsgruppen, Beitragsläufe, Ehrungen, Vorlagen und Einstellungen bleiben erhalten. Ohne Zusatzoption zeigt es nur eine Vorschau:

```powershell
python scripts\purge-member-data.py C:\WeVerein\data\weverein.db
python scripts\purge-member-data.py C:\WeVerein\data\weverein.db --ausfuehren --vacuum
```

Vor dem Ausführen die API stoppen. Mit `--ausfuehren` legt das Skript zuerst eine Sicherungskopie `*.vor-bereinigung-<Zeitstempel>.db` neben der Datenbank an und führt die Bereinigung in einer Transaktion aus; bei Fehlern wird nichts verändert.

## Repository-Aufbau

| Pfad | Inhalt |
|---|---|
| `code/backend/WeVerein.Api` | ASP.NET-Core-API, Datenmodell und Migrationen |
| `code/backend/WeVerein.Api.Tests` | Backend-Integrationstests |
| `code/frontend` | React-Webanwendung |
| `tests/ui` | Playwright-UI-Tests |
| `installer` | Inhalt des Docker-Installationspakets: Installer, Wiederherstellung, Produktions-Compose-Dateien, `.env`-Vorlage und Anleitung |
| `installer-windows-service` | Inno-Setup-Skript, PowerShell-Hilfsskripte mit lokaler HTTPS-Prüfung anhand des Zertifikatsfingerabdrucks und die mitgelieferte Inbetriebnahme-Anleitung für die Windows-Dienst-Variante |
| `tests/installer` | Tests des Installationspakets mit Docker, der Zertifikatshilfe mit nachgebildetem IONOS-Anmeldedialog und `acme.sh` sowie der Hilfsfunktionen des Windows-Dienst-Setups |
| `scripts` | Hilfsskripte für die Administrator-Einrichtung in der Entwicklung und die Erzeugung der Offline-Pakete |
| `docs` | Anwenderdokumentation (Startseite, Erste Schritte, Module unter `user-docs`), Installationsanleitung, Betriebshandbuch, TLS-Zertifikat über IONOS und acme.sh sowie Sicherheits- und Datenschutzprüfung |
| `docker-compose.yml` | Lokaler Docker-Start des Backends |
| `docker-compose.tests.yml` | Separater Stack für UI-Tests |
| `CHANGELOG.md` | Automatisch erzeugtes Änderungsprotokoll |
| `cliff.toml` | Regeln für `git-cliff` (derzeit nicht aktiv; CHANGELOG.md wird aus PR-Zusammenfassungen erzeugt) |

## Lizenz

WeVerein steht unter der [GNU Affero General Public License 3.0](LICENSE).

Die Software wird als Quellcode auf GitHub bereitgestellt. wetcon IT Solutions stellt sie „as is“ und ohne jedwede Gewährleistung oder Zusicherung bereit, soweit gesetzlich zulässig. Es gelten ausschließlich die Gewährleistungs- und Haftungsbestimmungen der GNU AGPL 3.0. Support, Änderungen, Hosting, Datenmigration und weitere Leistungen werden nur aufgrund eines gesonderten Vertrags geschuldet.

## Änderungsprotokoll

Änderungen an `main` erfordern einen aktuellen Pull Request mit erfolgreichen Prüfungen **Backend-Tests**, **Frontend prüfen** und **UI-Tests**. Vor dem Merge alle Diskussionen abschließen. Ein zusätzliches Review ist freiwillig.

Der [Versionsworkflow](.github/workflows/version.yml) erstellt nach Änderungen auf `main` einen gemeinsamen Pull Request für die nächste Patchversion und das aus den PR-Zusammenfassungen erzeugte [Änderungsprotokoll](CHANGELOG.md). Solange der PR offen ist, aktualisieren weitere Änderungen denselben Vorschlag. Der Workflow startet die Tests für den reservierten Branch `automation/version` ausdrücklich. Nach bestandenen Prüfungen den PR manuell zusammenführen. Änderungen ausschließlich an `AssemblyInfo.cs` und `CHANGELOG.md` lösen keinen neuen Vorschlag aus. Die Datei `CHANGELOG.md` wird nicht von Hand bearbeitet.

- Übernommen und gruppiert werden ausschließlich Zeilen mit `feat:` (Neue Funktionen) oder `fix:` (Fehlerbehebungen), mit oder ohne führenden Aufzählungspunkt. Zeilen in Codeblöcken und HTML-Kommentaren werden ignoriert. Die Marker sind in [AGENTS.md](AGENTS.md) festgelegt, die Zuordnung im Skript [scripts/generate-changelog.py](scripts/generate-changelog.py).
- Der Workflow übernimmt PRs anhand ihrer Merge-Commits auf der Hauptlinie seit dem im vorherigen Abschnitt gespeicherten Quell-Commit. So werden auch ohne Release-Tag keine alten PRs erneut aufgenommen; bei älteren Abschnitten ohne Quell-Commit dient der letzte Commit mit einer Änderung an `CHANGELOG.md` als Ausgangspunkt. Der Quell-Commit wird als unsichtbarer Kommentar im neuen Abschnitt gespeichert. Ein Release-Tag `v<Version>` muss zur Anwendungsversion in [AssemblyInfo.cs](code/backend/WeVerein.Api/Properties/AssemblyInfo.cs) passen.
- Zum lokalen Prüfen: `python3 -m unittest discover -s tests/scripts -p 'test_*.py'`. Die Tests laufen auch in der CI. Das Generator-Skript kann mit vorbereiteten PR-Daten aufgerufen werden: `python3 scripts/generate-changelog.py <version> CHANGELOG.md [quell-commit] < prs.json`.

## Prüfungen

Im Frontend-Verzeichnis können Build und Lint ausgeführt werden:

```powershell
npm run build
npm run lint
```

Die Backend-Tests starten Sie vom Repository-Stamm:

```powershell
dotnet test .\code\WeVerein.slnx
```

Die UI-Tests benötigen den separaten Test-Stack. Die vollständigen Schritte dafür finden Sie in der [Frontend-README](code/frontend/README.md).

Die GitHub-Actions-Pipeline `.github/workflows/ci.yml` führt ausschließlich bei Pushes auf `main` automatisch alle Prüfungen aus: Backend-Integrationstests mit `dotnet test`, Frontend-Lint und -Build sowie die Playwright-UI-Tests gegen den Docker-Test-Stack. Der Playwright-Bericht wird als Workflow-Artefakt bereitgestellt.
