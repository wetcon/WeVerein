// Story: E2 Mitglieder und Mitgliedschaften/F4 Beiträge und Datenübernahme/S4 DFBNet-Daten importieren.md
// Gruppe „DFBNet-Datei prüfen“: AK 1, 2.
// Gruppe „Alle Quelldaten prüfen“: AK 36, 37, 38, 43.
// Gruppe „Importübersicht und Fehler“: AK 39, 40, 41, 42.
// Gruppe „Ergebnistabelle und Korrektur“: AK 66–68, 82–87.
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { DfbNetPreviewPage } from '../pages/DfbNetPreviewPage'

test.describe('S4 DFBNet-Daten importieren', () => {
  /** Prüft Vorauswahl, Sperre und manuelle Auflösung einer Zahlungskette. */
  test('Zahlungskette vor der Übernahme korrigieren', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await new DfbNetPreviewPage(page).preview(
      'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied\n' +
      '91;Max;Kind;01.01.2010;Weg;Ort;12345;92\n' +
      '92;Inga;Mitte;01.01.1980;Weg;Ort;12345;93\n' +
      '93;Karl;Zahler;01.01.1970;Weg;Ort;12345;')
    const submit = page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })
    const child = page.getByLabel('Zeile 2 zur Übernahme auswählen')
    await expect(child).not.toBeChecked()
    await expect(page.getByRole('status')).toContainText('1 Fehler')
    await expect(page.getByText('Zahler aus Zeile 3 hat selbst einen abweichenden Zahler (Zeile 4)')).toBeVisible()
    await child.check()
    await expect(submit).toBeDisabled()
    await page.getByText('Zeile 2: Max Kind (91)').click()
    await page.getByLabel('Zahler für Zeile 2').selectOption('row:4')
    await expect(page.getByRole('status')).toContainText('0 Fehler')
    await page.route('**/api/imports/dfbnet/import', route => route.fulfill({ status: 409, json: { title: 'Zuordnung geändert' } }), { times: 1 })
    await submit.click()
    await expect(page.locator('.member-import-action').getByRole('alert')).toHaveText('Zuordnung geändert')
    await submit.click()
    await expect(page.getByRole('status')).toContainText('Übernahme: 3 Mitglieder')
    await expect(page.getByRole('status')).toBeFocused()
  })

  /** Erkennt ein wahres Zahlerkennzeichen ohne abweichenden Zahler als Zahler für andere Mitglieder. */
  test('Zahlerkennzeichen ohne Namen markiert Zahler für andere Mitglieder', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Mitglied\n' +
      '95;Karl;Zahler;26.01.1941;Weg;Ort;12345;true;\n' +
      '96;Max;Kind;01.01.2010;Weg;Ort;12345;;Zahler, Karl'
    await new DfbNetPreviewPage(page).preview(csv)
    const row = page.getByRole('table', { name: 'DFBNet-Importvorschau' }).getByRole('row').filter({ hasText: 'Karl Zahler' })
    await expect(row).not.toContainText('Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    await page.getByText('Zeile 2: Karl Zahler (95)').click()
    await expect(page.getByText('Dieses Mitglied ist als Zahler für andere Mitglieder gekennzeichnet.')).toBeVisible()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('keep')
    const imported = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('Übernahme: 2 Mitglieder')
    const result = await (await imported).json() as { members: { row: number; memberId: string; issues: string[] }[] }
    const payer = result.members.find((item) => item.row === 2)
    const dependent = result.members.find((item) => item.row === 3)
    expect(payer?.issues).toEqual([])
    expect(dependent?.issues).toEqual([])
    const payerResponse = await page.request.get(`/api/contributions/members/${dependent!.memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: payer!.memberId, externalPayerId: null })

    await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.search('Zahler')
    await expect(members.memberRow('Karl Zahler')).toContainText('Zahlt für andere')
    await members.openProfile('Karl Zahler')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(profile.locator('dl div').filter({ hasText: /^Zahlt für andere Mitglieder/ })).toContainText('Max Kind')
    await expect(profile.locator('dl div').filter({ hasText: /^Zahlendes Mitglied/ })).toContainText('Selbstzahlung')
    await profile.getByRole('button', { name: 'Mitglied löschen' }).click()
    const deleteDialog = page.getByRole('dialog')
    await deleteDialog.getByRole('button', { name: 'Mitglied löschen' }).click()
    await expect(deleteDialog.getByRole('alert')).toContainText('Zahler für andere Mitglieder')
    await expect(deleteDialog.getByRole('alert')).toBeVisible()
  })

  /** Prüft die neue Nummer, das editierbare Freifeld und die manuelle Entscheidung bei mehrfachen Alt-Nummern. */
  test('Alte Mitgliedsnummern und Wiederholungsimport', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n' +
      '42;Mia;Test;01.01.2000;Weg;Ort;12345\n42;Kim;Test;01.01.2001;Weg;Ort;12345\n;Eva;Test;01.01.2002;Weg;Ort;12345'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('Übernahme: 3 Mitglieder')
    await page.getByLabel('DFBNet-CSV-Datei').setInputFiles({
      name: 'beispiel.csv', mimeType: 'text/csv', buffer: Buffer.from(csv, 'utf8'),
    })
    await page.getByRole('button', { name: 'Vorschau erstellen' }).click()
    const row = page.getByRole('table', { name: 'DFBNet-Importvorschau' }).getByRole('row').filter({ hasText: 'Mia Test' })
    await expect(row).toContainText('bei mehreren Mitgliedern hinterlegt')
    await row.getByText('Zeile 2: Mia Test (42)', { exact: false }).click()
    await expect(page.getByLabel('Mitglied in Zeile 2')).toHaveValue('')
    await expect(page.getByLabel('Mitglied in Zeile 2').locator('option', { hasText: 'Alte Mitgliedsnummer:' })).toHaveCount(2)
    await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await page.getByText('Spalten', { exact: true }).click()
    await page.getByLabel('Mitgliedsnummer', { exact: true }).check()
    await page.getByText('Spalten', { exact: true }).click()
    await expect(members.memberRow('Mia Test')).toContainText('4')
    await members.search('4')
    await expect(members.memberRow('Mia Test')).toBeVisible()
    await expect(members.memberRow('Kim Test')).toHaveCount(0)
    await members.openProfile('Mia Test')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(profile.locator('dl div').filter({ hasText: /^Mitgliedsnummer/ })).toContainText('4')
    await expect(profile.locator('dl div').filter({ hasText: /^Alte Mitgliedsnummer/ })).toContainText('42')
    await profile.getByRole('button', { name: 'Profil bearbeiten' }).click()
    await profile.getByLabel('Alte Mitgliedsnummer').fill('alt-42')
    await profile.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(profile.locator('dl div').filter({ hasText: /^Alte Mitgliedsnummer/ })).toContainText('alt-42')
    await page.getByRole('button', { name: 'Zur Mitgliederliste' }).click()
    await new DfbNetPreviewPage(page).preview(csv.replace('42;Mia', 'alt-42;Mia'))
    await page.getByText('Zeile 2: Mia Test (alt-42)').click()
    await expect(page.getByLabel('Mitglied in Zeile 2').locator('option:checked')).toContainText('Mia Test')
  })

  /** Prüft die Übernahme mehrerer Ehrungen aus der DFBNet-Quelldatei ins Mitgliederprofil. */
  test('Ehrungen importieren', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await new DfbNetPreviewPage(page).preview(
      'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Ehrungen\n' +
      '42;Mia;Beispiel;01.01.2000;Weg;Ort;12345;"Ehrenmitglied;Silber\nGold"',
    )
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await expect(page.getByLabel('Quelldaten Ehrungen, Zeile 2')).toHaveValue('Ehrenmitglied;Silber\nGold')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('Übernahme: 1 Mitglieder')
    await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.openProfile('Mia Beispiel')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Ehrungen' }).click()
    await expect(profile.getByRole('heading', { name: 'Ehrungen', exact: true })).toBeVisible()
    await expect(profile).toContainText('Ehrenmitglied')
    await expect(profile).toContainText('Silber')
    await expect(profile).toContainText('Gold')
  })

  /**
   * Deckt ab:
   * - AK 1: Die Importvorschau zeigt erkannte Mitglieder, Abteilungen, Beiträge und Zahler vor der Übernahme an.
   * - AK 2: Die Importvorschau schlägt vorhandene Mitglieder anhand von Name und Geburtsdatum für den erstmaligen Abgleich vor.
   */
  test('DFBNet-Datei prüfen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Betrag_1_1;Intervall_1_1;Fremder Zahler\n' +
      '42;Ada;Lovelace;10.12.1815;Teststraße 1;London;12345;Fußball;Erwachsene;10,00;monatlich;Testperson'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('status')).toContainText('1 Mitglieder · 0 Fehler')
    await page.getByText('Zeile 2: Ada Lovelace (42)').click()
    await expect(page.getByText('Abteilung: Fußball', { exact: false })).toBeVisible()
    await expect(page.getByText('Erwachsene: 10,00 / jährlich', { exact: false })).toBeVisible()
    await expect(page.getByText('Zahler: Testperson', { exact: false })).toBeVisible()
    await expect(page.getByText('Bestehende Mitglieder zur Prüfung: Ada Lovelace')).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 36: Die Importvorschau zeigt für jedes Mitglied alle nichtleeren Spalten und unveränderten Werte der eingelesenen CSV-Datei.
   * - AK 37: Die Importvorschau zeigt feldbezogene Fehler bei fehlenden Pflichtangaben und nicht erkannten Datums-, Beitragsbetrags- und E-Mail-Formaten.
   * - AK 38: Die Importvorschau kennzeichnet die Werte als fachlich zu prüfen, solange keine vollständige fachliche Prüfung durchgeführt wurde.
   * - AK 43: Leere und ausschließlich aus Leerzeichen bestehende CSV-Felder werden in der Importvorschau nicht angezeigt.
   * - AK 86: Fehlerhafte und fehlende Quelldaten sind in der Vorschau editierbar.
   */
  test('Alle Quelldaten prüfen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;E-Mail;IBAN;Unbekannt;Beitragsstart_1_1;Betrag_1_1;Leerfeld\n' +
      '42;Mia;Beispiel;31.02.2000;;Ort;12345;kaputt;DE001234;"  A; B  ";irgendwann;betrag;   '
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    const fields = page.getByRole('table', { name: 'Quelldaten Zeile 2' })
    await expect(fields.getByRole('row')).toHaveCount(13)
    await expect(fields.getByLabel('Quelldaten IBAN, Zeile 2')).toHaveValue('DE001234')
    await expect(fields.getByLabel('Quelldaten Unbekannt, Zeile 2')).toHaveValue('  A; B  ')
    await expect(fields.getByRole('row', { name: /Straße/ })).toHaveCount(1)
    await expect(fields.getByLabel('Quelldaten Straße, Zeile 2')).toHaveValue('')
    await expect(fields.getByRole('row', { name: /Leerfeld/ })).toHaveCount(0)
    await expect(page.getByText('Straße fehlt.')).toBeVisible()
    await expect(fields.getByLabel('Quelldaten Geburtsdatum, Zeile 2')).toHaveValue('31.02.2000')
    await expect(fields.getByText('Datumsformat nicht erkannt.').first()).toBeVisible()
    await expect(fields.getByLabel('Quelldaten Betrag_1_1, Zeile 2')).toHaveValue('betrag')
    await expect(fields.getByText('Beitragsbetrag nicht erkannt.')).toBeVisible()
    await expect(fields.getByLabel('Quelldaten E-Mail, Zeile 2')).toHaveValue('kaputt')
    await expect(fields.getByText('E-Mail-Format nicht erkannt.')).toBeVisible()
    await expect(fields.getByText('Fachlich prüfen').first()).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 39: Der DFBNet-Import ist über den Menüpunkt „Import“ im Mitgliederbereich erreichbar.
   * - AK 40: Nach der Vorschau zeigt die Oberfläche die Anzahl der eingelesenen Mitgliederzeilen.
   * - AK 41: Nach der Vorschau zeigt die Oberfläche die Anzahl einzelner erkannter Fehler; mehrfach dargestellte Fehlermeldungen zu demselben Problem zählen nur einmal.
   * - AK 42: Die Importvorschau markiert jede Mitgliederzeile mit mindestens einem erkannten Fehler.
   */
  test('Importübersicht und Fehler', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;E-Mail\n' +
      '1;Mia;Beispiel;31.02.2000;;Ort;12345;kaputt\n' +
      '2;Kim;Test;01.01.2000;Weg;Ort;12345;kaputt\n' +
      '3;Eva;Test;01.01.2000;Weg;Ort;12345;eva@example.org'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('heading', { name: 'Import.' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Mitgliederliste' })).toHaveCount(0)
    await expect(page.getByRole('status')).toContainText('3 Mitglieder')
    await expect(page.getByRole('status')).toContainText('4 Fehler')
    const firstRow = page.getByRole('table', { name: 'DFBNet-Importvorschau' }).getByRole('row').filter({ hasText: 'Mia Beispiel' })
    await expect(firstRow).toContainText('Geburtsdatum: Datumsformat nicht erkannt.')
    await expect(firstRow).toContainText('Straße: Pflichtangabe fehlt.')
    await expect(firstRow).toContainText('E-Mail: E-Mail-Format nicht erkannt.')
    await expect(page.getByText('Zeile 2: Mia Beispiel (1)', { exact: false })).toContainText('3 Fehler')
    await expect(page.getByText('Zeile 3: Kim Test (2)', { exact: false })).toContainText('1 Fehler')
    await expect(page.getByText('Zeile 4: Eva Test (3)', { exact: false })).not.toContainText('Fehler')
  })

  /**
   * Deckt die bestätigte Anlage eines Mitglieds und einer Beitragsgruppe mit offenem Jahresbetrag ab.
   */
  test('Mitglied und Beitrag übernehmen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Betrag_1_1;Intervall_1_1\n' +
      '42;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Fußball;Erwachsene;10,00;monatlich'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await expect(page.getByText(/Jahresbetrag als Vorschlag: 10,00/)).toBeVisible()
    await page.getByLabel('Mitglied in Zeile 2').selectOption('new')
    await page.getByLabel('Gruppe für Abteilung Fußball').selectOption('new')
    await page.getByLabel('Beitragsgruppe für Fußball: Erwachsene').selectOption('new')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('1 Mitglieder')
    await expect(page.getByText('Beitrag Erwachsene zugeordnet')).toBeVisible()
    await expect(page.getByText('Abteilung Fußball zugeordnet')).toBeVisible()
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    if (await nav.getByRole('button', { name: 'Administration', exact: true }).getAttribute('aria-expanded') !== 'true') {
      await nav.getByRole('button', { name: 'Administration', exact: true }).click()
    }
    await nav.getByRole('button', { name: 'Beiträge', exact: true }).click()
    const group = page.getByRole('row', { name: /Erwachsene/ })
    await expect(group).toContainText('Offen')
    await expect(group).toContainText('Unvollständig')
  })

  /** Prüft das Eintrittsdatum aus einer abgewählten historischen Abteilung und die Löschung nach dem Import. */
  test('Importiertes Mitglied mit historischem Eintritt löschen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Eintrittsdatum;Abteilung_1;Abteilungseintritt_1;Abteilung_2;Abteilungseintritt_2;Abteilungsaustritt_2\n' +
      '71;Mia;Beispiel;01.01.2000;Weg;Ort;12345;01.01.1990;Tennis;01.01.2020;Fußball;01.02.2010;01.01.2015'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await page.getByLabel('Gruppe für Abteilung Fußball').selectOption('skip')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('Übernahme: 1 Mitglieder')
    await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.openProfile('Mia Beispiel')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(profile).toContainText('1.2.2010')
    await profile.getByRole('button', { name: 'Mitglied löschen' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Mitglied löschen' }).click()
    await expect(page.getByRole('status')).toContainText('endgültig gelöscht')
    await expect(members.memberRow('Mia Beispiel')).toHaveCount(0)
  })

  /** Prüft die Vorauswahl und die gezielte Abwahl von Personen und einzelnen Zuordnungen. */
  test('Vorauswahl übernehmen und einzelne Daten abwählen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Abteilungseintritt_1;Beitragsbezeichnung_1_1;Betrag_1_1;Abteilung_2;Beitragsbezeichnung_2_1;IBAN;Mandatsreferenz;Fremder Zahler\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Tennis;01.01.2099;Erwachsene;10,00;Schwimmen;Jugend;DE89370400440532013000;REF-71;nein\n' +
      '72;Tom;Beispiel;01.01.2001;Weg 2;Ort;12345;Tennis;;Erwachsene;10,00;;;;;nein'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByLabel('Alle fehlerfreien Mitglieder auswählen')).toBeChecked()
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).toBeChecked()
    await page.getByLabel('Alle fehlerfreien Mitglieder auswählen').uncheck()
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toHaveAccessibleDescription('Bitte wählen Sie mindestens eine Person zur Übernahme aus.')
    await page.getByLabel('Alle fehlerfreien Mitglieder auswählen').check()
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Mitglied in Zeile 2')).toHaveValue('new')
    await expect(page.getByLabel('Gruppe für Abteilung Tennis')).toHaveValue('new')
    await expect(page.getByLabel('Beitragsgruppe für Tennis: Erwachsene')).toHaveValue('new')
    await expect(page.getByLabel('Zukünftige Abteilung übernehmen').first()).toBeChecked()
    await expect(page.getByLabel('Zukünftigen Beitrag übernehmen').first()).toBeChecked()
    await expect(page.getByLabel('Bankverbindung des Mitglieds übernehmen')).toBeChecked()
    await expect(page.getByLabel('Mandat des Zahlers übernehmen')).toBeChecked()
    await page.getByLabel('Zeile 3 zur Übernahme auswählen').uncheck()
    await page.getByLabel('Gruppe für Abteilung Schwimmen').selectOption('skip')
    await page.getByLabel('Beitragsgruppe für Schwimmen: Jugend').selectOption('skip')
    await page.getByLabel('Bankverbindung des Mitglieds übernehmen').uncheck()
    await page.getByLabel('Mandat des Zahlers übernehmen').uncheck()
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('1 Mitglieder')
    await expect(page.getByText('Abteilung Tennis zugeordnet')).toBeVisible()
    await expect(page.getByText('Beitrag Erwachsene zugeordnet')).toBeVisible()
    await expect(page.getByText('Abteilung Schwimmen zugeordnet')).toHaveCount(0)
    await expect(page.getByText('Mandat mit Referenz aktiv übernommen')).toHaveCount(0)
  })

  /** Prüft, dass mehrdeutige Zuordnungen trotz vorausgewählter Person offenbleiben. */
  test('Mehrdeutige Zuordnung erfordert Entscheidung', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.route('**/api/imports/dfbnet/preview', async (route) => {
      await route.fulfill({ json: {
        columns: ['Mitglieds-Nr'], revision: 'test', payerMembers: [], externalPayers: [],
        members: [{ row: 2, externalNumber: '71', firstName: 'Mia', lastName: 'Beispiel', birthDate: null,
          payer: null, errors: [], matches: [{ id: 'a', name: 'Mia Beispiel' }, { id: 'b', name: 'Mia Beispiel' }],
          departments: [], sourceValues: ['71'], fieldIssues: [], problemCount: 0, identityMemberId: null, identityMemberName: null,
          identityMemberInRecycleBin: false, oldNumberMatches: [], payerIsSelf: false, payerHolderIsSelf: false }],
      } })
    })
    await new DfbNetPreviewPage(page).preview('Mitglieds-Nr;Vorname;Nachname;Geburtsdatum\n71;Mia;Beispiel;01.01.2000')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    const importButton = page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })
    const reason = page.getByText('Wählen Sie für Zeile 2 ein Mitglied aus.')
    await expect(importButton).toBeDisabled()
    await expect(importButton).toHaveAccessibleDescription('Wählen Sie für Zeile 2 ein Mitglied aus.')
    await expect(reason).toBeVisible()
    const buttonBounds = await importButton.boundingBox()
    const reasonBounds = await reason.boundingBox()
    expect(buttonBounds).not.toBeNull()
    expect(reasonBounds).not.toBeNull()
    expect(reasonBounds!.x).toBeGreaterThanOrEqual(buttonBounds!.x + buttonBounds!.width)
    expect(reasonBounds!.y).toBeLessThan(buttonBounds!.y + buttonBounds!.height)
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Mitglied in Zeile 2')).toHaveValue('')
    await page.getByLabel('Mitglied in Zeile 2').selectOption('a')
    await expect(importButton).toBeEnabled()
    await expect(reason).toHaveCount(0)
  })

  /** Ordnet DFBNet-Zahler im Format Nachname, Vorname einer ausgewählten Importzeile zu. */
  test('Zahler aus Importzeile vorauswählen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const external = await page.request.post('/api/contributions/external-payers', { data: { name: 'Kim Test' } })
    expect(external.ok()).toBeTruthy()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Mitglied;Abweichender Zahler Kontoinhaber\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;nein;Test,Kim;Kim Test\n' +
      '72;Kim;Test;01.01.2001;Weg 2;Ort;12345;nein;;'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('row:3')
    await page.getByLabel('Zeile 3 zur Übernahme auswählen').uncheck()
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toBeDisabled()
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toHaveAccessibleDescription(/als Zahler für Zeile 2 zugeordnete Importzeile/)
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveAttribute('aria-invalid', 'true')
    await expect(page.getByRole('status')).toContainText('1 Fehler')
    await page.getByLabel('Zeile 3 zur Übernahme auswählen').check()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveAttribute('aria-invalid', 'false')
    await expect(page.getByRole('status')).toContainText('0 Fehler')
    const importResponse = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder')
    await expect(page.getByText('Zahler zugeordnet')).toBeVisible()
    const response = await importResponse
    expect(response.ok()).toBeTruthy()
    const result = await response.json() as { members: { row: number; memberId: string | null }[] }
    const mia = result.members.find((member) => member.row === 2)?.memberId
    const kim = result.members.find((member) => member.row === 3)?.memberId
    expect(mia).toBeDefined()
    expect(kim).toBeDefined()
    if (!mia || !kim) throw new Error('Die importierten Mitglieder wurden nicht gefunden.')
    const payerResponse = await page.request.get(`/api/contributions/members/${mia}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: kim, externalPayerId: null })
  })

  /** Ordnet ein bereits vorhandenes Mitglied trotz eines gleichnamigen externen Kontoinhabers zu. */
  test('Vorhandenes Mitglied als Zahler übernehmen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const external = await page.request.post('/api/contributions/external-payers', { data: { name: 'Ada Lovelace' } })
    expect(external.ok()).toBeTruthy()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied;Abweichender Zahler Kontoinhaber;Abweichender Zahler IBAN\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Lovelace, Ada;Ada Lovelace;DE89370400440532013000'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('status')).toContainText('1 Mitglieder · 0 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue(/^member:/)
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveAttribute('aria-invalid', 'false')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByText('Zahler zugeordnet')).toBeVisible()
    await expect(page.getByRole('status')).toContainText('0 fehlerhafte Zeilen')
    const response = await page.request.get('/api/members?pageSize=100')
    expect(response.ok()).toBeTruthy()
    const members = await response.json() as { items: { memberId: string; firstName: string; lastName: string }[] }
    const mia = members.items.find((member) => member.firstName === 'Mia' && member.lastName === 'Beispiel')
    const ada = members.items.find((member) => member.firstName === 'Ada' && member.lastName === 'Lovelace')
    expect(mia).toBeDefined()
    expect(ada).toBeDefined()
    if (!mia || !ada) throw new Error('Das importierte Mitglied oder der vorhandene Zahler wurde nicht gefunden.')
    const payerResponse = await page.request.get(`/api/contributions/members/${mia.memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: ada.memberId, externalPayerId: null })
  })

  /** Erkennt den eigenen Namen auch mit Zusatztext als Selbstzahlung statt als separaten Zahler. */
  test('Zahlername mit Vor- und Nachnamen des Mitglieds gilt als Selbstzahlung', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const external = await page.request.post('/api/contributions/external-payers', { data: { name: 'Mia Beispiel' } })
    expect(external.ok()).toBeTruthy()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Mitglied\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;ja;Beispiel, Mia\n' +
      '72;Mia;Beispiel;01.01.2001;Weg 2;Ort;12345;nein;'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('status')).toContainText('2 Mitglieder · 0 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    await page.getByLabel('Zeile 3 zur Übernahme auswählen').uncheck()
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('self')
    await expect(page.getByLabel('Zahler für Zeile 2')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toBeEnabled()

    const importResponse = page.waitForResponse((response) =>
      response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByText('Selbstzahlung bestätigt')).toBeVisible()
    const response = await importResponse
    expect(response.ok()).toBeTruthy()
    const result = await response.json() as { members: { row: number; memberId: string | null }[] }
    const memberId = result.members.find((member) => member.row === 2)?.memberId
    expect(memberId).toBeDefined()
    if (!memberId) throw new Error('Das importierte Mitglied wurde nicht gefunden.')
    const payerResponse = await page.request.get(`/api/contributions/members/${memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: null, externalPayerId: null })
  })

  /** Vermeidet einen Bankfehler, wenn bei Selbstzahlung nur der eigene Kontoinhabername angegeben ist. */
  test('Eigener Kontoinhaber ohne Bankdaten bleibt fehlerfrei', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Kontoinhaber\n' +
      'Mia;Beispiel;01.01.2000;Weg;Ort;12345;ja;Mia Beispiel'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('status')).toContainText('1 Mitglieder · 0 Fehler')
    await page.getByText('Zeile 2: Mia Beispiel').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('self')
    await expect(page.getByLabel('Abweichende Bankverbindung übernehmen')).not.toBeChecked()
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('0 Fehler bei der Übernahme')
  })

  /** Übernimmt einen abweichenden Zahlernamen ohne Mitgliedstreffer als externen Zahler. */
  test('Unbekannter Zahlername wird ohne Fehler extern übernommen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Unbekannt, Alex'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('status')).toContainText('1 Mitglieder · 0 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('new-external')
    await expect(page.getByLabel('Name des externen Zahlers für Zeile 2')).toHaveValue('Alex Unbekannt')
    const imported = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    const result = await (await imported).json() as { members: { memberId: string }[] }
    const payerResponse = await page.request.get(`/api/contributions/members/${result.members[0].memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: null, externalPayerId: expect.any(String) })
  })

  /** Verwendet einen bereits vorhandenen externen Zahler mit passendem Namen erneut. */
  test('Vorhandener externer Zahlername wird wiederverwendet', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const external = await page.request.post('/api/contributions/external-payers', { data: { name: 'Alex Unbekannt' } })
    expect(external.ok()).toBeTruthy()
    const created = await external.json() as { externalPayerId: string }
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Unbekannt, Alex'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue(`external:${created.externalPayerId}`)
    const imported = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    const result = await (await imported).json() as { members: { memberId: string }[] }
    const payerResponse = await page.request.get(`/api/contributions/members/${result.members[0].memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: null, externalPayerId: created.externalPayerId })
  })

  /** Legt ein endgültig gelöschtes Mitglied beim erneuten Import neu an. */
  test('Endgültig gelöschtes Mitglied beim Wiederholungsimport neu anlegen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345'
    await new DfbNetPreviewPage(page).preview(csv)
    const firstImport = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    const firstResult = await (await firstImport).json() as { members: { memberId: string }[] }
    const memberId = firstResult.members[0].memberId
    const deleted = await page.request.delete(`/api/recycle-bin/Member/${memberId}`, { data: { confirmed: true } })
    expect(deleted.ok()).toBeTruthy()
    await page.getByRole('button', { name: 'Vorschau erstellen' }).click()
    await expect(page.getByRole('status')).toContainText('1 Mitglieder · 0 Fehler')
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Mitglied in Zeile 2')).toHaveValue('new')
    const button = page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })
    await expect(button).toBeEnabled()
    const repeatImport = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await button.click()
    const repeatResult = await (await repeatImport).json() as { members: { memberId: string }[] }
    expect(repeatResult.members[0].memberId).not.toBe(memberId)
  })

  /** Ordnet einen ausdrücklich als Fremdzahler bezeichneten Namen einem vorhandenen Mitglied zu. */
  test('Fremdzahlername wird vorhandenem Mitglied zugeordnet', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Ada Lovelace'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue(/^member:/)
    const imported = page.waitForResponse((response) => response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    const result = await (await imported).json() as { members: { memberId: string }[] }
    const membersResponse = await page.request.get('/api/members?pageSize=100')
    const members = await membersResponse.json() as { items: { memberId: string; firstName: string; lastName: string }[] }
    const ada = members.items.find((member) => member.firstName === 'Ada' && member.lastName === 'Lovelace')
    expect(ada).toBeDefined()
    const payerResponse = await page.request.get(`/api/contributions/members/${result.members[0].memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: ada?.memberId, externalPayerId: null })
  })

  /** Bewahrt einen abweichenden Kontoinhaber, ohne daraus einen anderen Zahler abzuleiten. */
  test('Abweichender Kontoinhaber ohne Zahlerverknüpfung', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler IBAN;Abweichender Zahler Kontoinhaber\n' +
      '42;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;DE89370400440532013000;Andere Person'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('keep')
    await expect(page.getByLabel('Abweichende Bankverbindung übernehmen')).toBeChecked()

    const importResponsePromise = page.waitForResponse((response) =>
      response.url().endsWith('/api/imports/dfbnet/import') && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    const importResponse = await importResponsePromise
    expect(importResponse.ok()).toBeTruthy()
    const result = await importResponse.json() as { members: { row: number; memberId: string | null }[] }
    const memberId = result.members.find((member) => member.row === 2)?.memberId
    expect(memberId).toBeDefined()
    if (!memberId) throw new Error('Das importierte Mitglied wurde nicht gefunden.')

    const payerResponse = await page.request.get(`/api/contributions/members/${memberId}/payer`)
    expect(payerResponse.ok()).toBeTruthy()
    expect(await payerResponse.json()).toMatchObject({ payerMemberId: null, externalPayerId: null })
    const paymentResponse = await page.request.get(`/api/members/${memberId}/payment-details`)
    expect(paymentResponse.ok()).toBeTruthy()
    const payment = await paymentResponse.json() as {
      accounts: { payerMemberId: string | null; externalPayerId: string | null; accountHolder: string | null }[]
    }
    expect(payment.accounts).toHaveLength(1)
    expect(payment.accounts[0]).toMatchObject({ payerMemberId: memberId, externalPayerId: null, accountHolder: 'Andere Person' })

    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await page.getByText('Finanzdaten und Quellhistorie anzeigen').click()
    const bank = page.getByRole('listitem').filter({ hasText: 'Mitglied: DE89370400440532013000' })
    await expect(bank).toContainText('Kontoinhaber: Andere Person')
    await bank.getByText('Finanzdaten nachbearbeiten').click()
    await bank.getByLabel('Angabe').selectOption('accountHolder')
    await bank.getByLabel('Neuer Wert für Kontoinhaber').fill('Kontoinhaber aktualisiert')
    await bank.getByLabel('Ich bestätige die Änderung von Kontoinhaber.').check()
    await bank.getByRole('button', { name: 'Änderung speichern' }).click()
    await expect(bank).toContainText('Kontoinhaber: Kontoinhaber aktualisiert')
    const updatedPayerResponse = await page.request.get(`/api/contributions/members/${memberId}/payer`)
    expect(updatedPayerResponse.ok()).toBeTruthy()
    expect(await updatedPayerResponse.json()).toMatchObject({ payerMemberId: null, externalPayerId: null })
  })

  /** Markiert mehrdeutige Zahler und entfernt den Fehler nach einer manuellen Zuordnung. */
  test('Mehrdeutiger abweichender Zahler bleibt offen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Test, Kim\n' +
      '72;Kim;Test;01.01.2001;Weg 2;Ort;12345;\n' +
      '73;Kim;Test;01.01.2002;Weg 3;Ort;12345;'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByRole('status')).toContainText('3 Mitglieder · 1 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').check()
    await expect(page.getByRole('table', { name: 'DFBNet-Importvorschau' }).getByRole('row')).toHaveCount(2)
    await expect(page.getByRole('table', { name: 'DFBNet-Importvorschau' }).getByRole('row').filter({ hasText: 'Mia Beispiel' }))
      .toContainText('Der Zahler konnte nicht eindeutig zugeordnet werden.')
    await expect(page.getByText('Zeile 2: Mia Beispiel (71)', { exact: false })).toContainText('1 Fehler')
    await page.getByText('Zeile 2: Mia Beispiel (71)').click()
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveValue('')
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveAttribute('aria-invalid', 'true')
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveAccessibleDescription(/nicht eindeutig zugeordnet/)
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').uncheck()
    await page.getByLabel('Zahler für Zeile 2').selectOption('row:3')
    await expect(page.getByLabel('Zahler für Zeile 2')).toHaveAttribute('aria-invalid', 'false')
    await expect(page.getByRole('status')).toContainText('3 Mitglieder · 0 Fehler')
    await page.getByLabel('Zeile 2 zur Übernahme auswählen').check()
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toBeEnabled()
  })

  /** Bewahrt eine nicht auflösbare Zahlerzuordnung beim Import anderer Mitglieder als Ergebnisfehler. */
  test('Nicht zuordenbarer Zahler bleibt im Ergebnis als Fehler sichtbar', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;999999\n' +
      '72;Kim;Test;01.01.2001;Weg 2;Ort;12345;'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).toBeChecked()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder · 1 Fehler')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByRole('status')).toContainText('1 fehlerhafte Zeilen')
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').check()
    const results = page.getByRole('table', { name: 'Ergebnis des DFBNet-Imports' })
    await expect(results.getByRole('row', { name: /Mia Beispiel.*Fehler/ })).toContainText('Der Zahler konnte nicht eindeutig zugeordnet werden.')
    await expect(results.getByRole('row', { name: /Kim Test/ })).toHaveCount(0)
  })

  /** Wählt abhängige Mitglieder erst nach der Korrektur ihrer fehlerhaften Zahlerzeile vor. */
  test('Fehlerhafte Zahlerzeile verhindert die Vorauswahl', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler Mitglied\n' +
      '71;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Test, Kim\n' +
      '72;Kim;Test;01.01.2001;;Ort;12345;'
    await new DfbNetPreviewPage(page).preview(csv)
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder · 2 Fehler')
    await expect(page.getByText('Zeile 2: Mia Beispiel (71)', { exact: false })).toContainText('1 Fehler')
    await page.getByText('Zeile 3: Kim Test (72)').click()
    await page.getByLabel('Quelldaten Straße, Zeile 3').fill('Weg 2')
    await page.getByRole('button', { name: 'Korrigierte Daten erneut prüfen' }).click()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder · 0 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).toBeChecked()
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toBeEnabled()
  })

  /** Stellt Tabelle, Fehlerfilter, Namenssuche und Korrektur im Preview- und Ergebnisgrid sicher. */
  test('Ergebniszeilen filtern und fehlerhafte Quelldaten korrigieren', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;E-Mail\n' +
      '81;Mia;Fehler;01.01.2000;;Ort;12345;kaputt\n' +
      '82;Kim;Korrekt;01.01.2001;Weg 2;Ort;12345;kim@example.org'
    await new DfbNetPreviewPage(page).preview(csv)

    await expect(page.getByRole('table', { name: 'DFBNet-Importvorschau' })).toBeVisible()
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).toBeChecked()
    await page.getByLabel('Nach Namen filtern').fill('Mia')
    await expect(page.getByText('Zeile 2: Mia Fehler (81)')).toBeVisible()
    await expect(page.getByText('Zeile 3: Kim Korrekt (82)')).toHaveCount(0)
    await page.getByLabel('Nach Namen filtern').fill('')
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').check()
    await expect(page.getByText('Zeile 2: Mia Fehler (81)')).toBeVisible()
    await expect(page.getByText('Zeile 3: Kim Korrekt (82)')).toHaveCount(0)
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').uncheck()
    await page.getByText('Zeile 2: Mia Fehler (81)').click()
    await page.getByLabel('Quelldaten E-Mail, Zeile 2').fill('mia@example.org')
    await expect(page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' })).toHaveAccessibleDescription(/Bitte prüfen Sie die korrigierten Daten erneut/)
    await page.getByRole('button', { name: 'Korrigierte Daten erneut prüfen' }).click()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder · 1 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).toBeChecked()

    await page.getByLabel('Alle fehlerfreien Mitglieder auswählen').uncheck()
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).not.toBeChecked()
    await page.getByLabel('Alle fehlerfreien Mitglieder auswählen').check()
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).not.toBeChecked()
    await expect(page.getByLabel('Zeile 3 zur Übernahme auswählen')).toBeChecked()
    await page.getByText('Zeile 3: Kim Korrekt (82)').click()
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()

    const results = page.getByRole('table', { name: 'Ergebnis des DFBNet-Imports' })
    await expect(results).toBeVisible()
    await expect(results.getByRole('row')).toHaveCount(3)
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').check()
    await expect(results.getByRole('row').filter({ hasText: 'Mia Fehler' })).toBeVisible()
    await expect(results.getByRole('row').filter({ hasText: 'Kim Korrekt' })).toHaveCount(0)
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').uncheck()
    await page.getByLabel('Nach Namen filtern').fill('Mia')
    await expect(results.getByRole('row').filter({ hasText: 'Mia Fehler' })).toBeVisible()
    await expect(results.getByRole('row').filter({ hasText: 'Kim Korrekt' })).toHaveCount(0)

    await page.getByText('Zeile 2: Mia Fehler (81)').click()
    await page.getByLabel('Quelldaten Straße, Zeile 2').fill('Weg 1')
    await page.getByRole('button', { name: 'Korrigierte Daten erneut prüfen' }).click()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder · 0 Fehler')
    await expect(page.getByLabel('Zeile 2 zur Übernahme auswählen')).toBeChecked()
  })

  /** Prüft Statusfilter für übernommene und nicht übernommene Zeilen sowie ihre Kombination mit weiteren Filtern. */
  test('Importergebnis nach Status filtern', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;E-Mail\n' +
      '91;Mia;Fehler;01.01.2000;Weg 1;Ort;12345;kaputt\n' +
      '92;Kim;Korrekt;01.01.2001;Weg 2;Ort;12345;kim@example.org\n' +
      '93;Eva;Abgewählt;01.01.2002;Weg 3;Ort;12345;eva@example.org\n' +
      '94;Jan;Offen;01.01.2003;Weg 4;Ort;12345;kaputt'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByLabel('Zeile 2 zur Übernahme auswählen').check()
    await page.getByLabel('Zeile 4 zur Übernahme auswählen').uncheck()
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()

    const results = page.getByRole('table', { name: 'Ergebnis des DFBNet-Imports' })
    const mia = results.getByRole('row').filter({ hasText: 'Mia Fehler' })
    const kim = results.getByRole('row').filter({ hasText: 'Kim Korrekt' })
    const eva = results.getByRole('row').filter({ hasText: 'Eva Abgewählt' })
    const jan = results.getByRole('row').filter({ hasText: 'Jan Offen' })
    await expect(mia).toContainText('Übernommen mit Fehlern')
    await expect(kim.getByRole('cell').nth(2)).toHaveText('Übernommen')
    await expect(eva).toContainText('Nicht ausgewählt')
    await expect(jan.getByRole('cell').nth(2)).toHaveText('Fehler')
    const status = page.getByLabel('Nach Importstatus filtern')
    await status.selectOption('imported')
    await expect(mia).toBeVisible()
    await expect(kim).toBeVisible()
    await expect(eva).toHaveCount(0)
    await expect(jan).toHaveCount(0)
    await status.selectOption('not-imported')
    await expect(mia).toHaveCount(0)
    await expect(kim).toHaveCount(0)
    await expect(eva).toBeVisible()
    await expect(jan).toBeVisible()
    await status.selectOption('imported-without-errors')
    await expect(mia).toHaveCount(0)
    await expect(kim).toBeVisible()
    await expect(eva).toHaveCount(0)
    await expect(jan).toHaveCount(0)
    await status.selectOption('imported-with-errors')
    await expect(mia).toBeVisible()
    await expect(kim).toHaveCount(0)
    await expect(eva).toHaveCount(0)
    await expect(jan).toHaveCount(0)
    await page.getByLabel('Nach Namen filtern').fill('Kim')
    await expect(results.getByRole('row')).toHaveCount(1)
    await expect(page.getByText('Keine passenden Importzeilen gefunden.')).toBeVisible()
    await page.getByLabel('Nach Namen filtern').fill('')
    await status.selectOption('imported')
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').check()
    await expect(mia).toBeVisible()
    await expect(kim).toHaveCount(0)
    await expect(eva).toHaveCount(0)
    await expect(jan).toHaveCount(0)
    await page.getByLabel('Nur Zeilen mit Fehlern anzeigen').uncheck()
    await status.selectOption('all')
    await expect(results.getByRole('row')).toHaveCount(5)
  })

  /** Prüft die bestätigte Anlage eines externen Zahlers mit Bankverbindung und Mandat. */
  test('Zahler und Mandat übernehmen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler IBAN;Abweichender Zahler Kontoinhaber;Mandatsreferenz;Mandatsmerkmal;Telefon;Mobil\n' +
      '42;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Extern;DE89370400440532013000;Test Zahler;TEST-42;unbekannt;01234;05678'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await page.getByLabel('Mitglied in Zeile 2').selectOption('new')
    await page.getByLabel('Zahler für Zeile 2').selectOption('new-external')
    await page.getByLabel('Name des externen Zahlers für Zeile 2').fill('Test Zahler')
    await page.getByLabel('Abweichende Bankverbindung übernehmen').check()
    await page.getByLabel('Mandat des Zahlers übernehmen').check()
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByText('Zahler zugeordnet')).toBeVisible()
    await expect(page.getByText('Abweichender Zahler Bankverbindung übernommen')).toBeVisible()
    await expect(page.getByText('Mandat mit Referenz aktiv übernommen')).toBeVisible()
    await expect(page.getByText('Mandatsmerkmal: Der Originalwert muss fachlich geprüft werden.')).toBeVisible()
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await page.getByText('Finanzdaten und Quellhistorie anzeigen').click()
    await expect(page.getByText('TEST-42 · Aktiv', { exact: false })).toBeVisible()
    await expect(page.getByText('Externer Zahler: DE89370400440532013000', { exact: false })).toBeVisible()
    await page.getByText('Quelldaten vom', { exact: false }).click()
    await expect(page.getByRole('row', { name: 'Abweichender Zahler IBAN DE89370400440532013000', exact: true })).toBeVisible()
    const bank = page.getByRole('listitem').filter({ hasText: 'Externer Zahler: DE89370400440532013000' })
    await bank.getByText('Finanzdaten nachbearbeiten').click()
    await bank.getByLabel('Angabe').selectOption('bankName')
    await bank.getByLabel('Neuer Wert für Kreditinstitut').fill('Testbank')
    await expect(bank.getByRole('button', { name: 'Änderung speichern' })).toBeDisabled()
    await bank.getByLabel('Ich bestätige die Änderung von Kreditinstitut.').check()
    await bank.getByRole('button', { name: 'Änderung speichern' }).click()
    await expect(bank).toContainText('Testbank')
    await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await new MembersListPage(page).openProfile('Mia')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(profile.getByText('01234', { exact: true })).toBeVisible()
    await expect(profile.getByText('05678', { exact: true })).toBeVisible()
    await profile.getByRole('tab', { name: 'Finanzen' }).click()
    await expect(profile.getByText('Bankverbindungen')).toBeVisible()
    await expect(profile.getByText('Mandate')).toBeVisible()
    await expect(profile.getByText('TEST-42 · Aktiv', { exact: false })).toBeVisible()
    const ibanField = profile.getByLabel('IBAN').first()
    await ibanField.fill('DE00512108001245126199')
    await expect(profile.getByText('Die IBAN ist ungültig.')).toBeVisible()
    await ibanField.fill('DE75512108001245126199')
    await expect(profile.getByText('IBAN gültig.')).toBeVisible()
    await profile.getByLabel('Mandatsformular hochladen').first().setInputFiles({
      name: 'mandat.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.7\nTestmandat'),
    })
    await expect(profile.getByText('mandat.pdf')).toBeVisible()
    await profile.getByRole('button', { name: 'Anzeigen', exact: true }).first().click()
    await expect(profile.locator('iframe.mandate-document__frame')).toBeVisible()
  })

  /** Prüft die Korrektur eines unvollständigen Entwurfs bis zur bestätigten Übernahme. */
  test('Importentwurf nachbearbeiten', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const csv = 'Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Mia;Beispiel;01.01.2000;;Ort;12345'
    await new DfbNetPreviewPage(page).preview(csv)
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await page.getByLabel('Mitglied in Zeile 2').selectOption('new')
    await page.getByLabel('Zeile 2 zur Übernahme auswählen').check()
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByText(/Zeile wurde als Entwurf gespeichert/)).toBeVisible()
    await page.getByText('Importentwürfe (1)').click()
    await page.getByRole('button', { name: 'Entwurf öffnen' }).click()
    await page.getByLabel('Straße', { exact: true }).fill('Weg 1')
    await page.getByRole('button', { name: 'Entwurf speichern' }).click()
    await page.getByRole('button', { name: 'Vorschau des Entwurfs erstellen' }).click()
    await page.getByText('Zeile 2: Mia Beispiel (42)').click()
    await page.getByLabel('Mitglied in Zeile 2').selectOption('new')
    await page.getByRole('button', { name: 'Auswahl bestätigen und übernehmen' }).click()
    await expect(page.getByText('Mitglied angelegt')).toBeVisible()
    await expect(page.getByText('Importentwürfe (0)')).toBeVisible()
  })
})
