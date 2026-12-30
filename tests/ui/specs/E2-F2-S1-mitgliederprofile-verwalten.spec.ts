import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Mitgliederprofile verwalten', () => {
  /**
   * Deckt ab:
   * - AC 3: Ein Profil kann mehrere Mitgliedschaften mit getrennten Laufzeiten enthalten.
   * - AC 6: Berechtigte Administrierende können ein Mitgliederprofil anlegen und bearbeiten.
   * - AC 7: Ein Profil zeigt die gespeicherten Mitgliedschaftszeiträume.
   * Nicht über die UI prüfbar: AC 1, 2 und 4 (serverseitige Pflichtfeld- und E-Mail-Validierung) sowie AC 5 (Änderungsprotokoll) → Backend-Tests.
   */
  test('Personenprofil anlegen, bearbeiten und Mitgliedschaft anzeigen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Mitglied anlegen' }).click()
    const dialog = page.getByRole('dialog')
    const dialogSize = await dialog.evaluate((element) => ({ resize: getComputedStyle(element).resize, width: element.getBoundingClientRect().width }))
    expect(dialogSize.resize).toBe('both')
    expect(dialogSize.width).toBeGreaterThan(600)
    await dialog.getByRole('textbox', { name: 'Vorname' }).fill('Katherine')
    await dialog.getByRole('textbox', { name: 'Nachname' }).fill('Johnson')
    await dialog.getByLabel('Geburtsdatum').fill('1990-01-01')
    await dialog.getByLabel('Straße').fill('5 NASA Road')
    await dialog.getByLabel('Ort').fill('White Sands')
    await dialog.getByLabel('Postleitzahl').fill('88002')
    await dialog.getByRole('textbox', { name: 'E-Mail-Adresse' }).fill('katherine@example.invalid')
    await page.getByLabel('Beginn der Mitgliedschaft').fill('2022-01-01')
    await page.getByRole('button', { name: 'Mitglied speichern' }).click()

    await expect(page.getByRole('status')).toContainText('Mitglied wurde angelegt.')
    await members.search('Katherine')
    await expect(members.memberRow('Katherine Johnson')).toBeVisible()
    await members.openProfile('Katherine Johnson')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Stammdaten' }).focus()
    await page.keyboard.press('ArrowRight')
    await expect(profile.getByRole('tab', { name: 'Mitgliedschaft' })).toHaveAttribute('aria-selected', 'true')
    await profile.getByRole('tab', { name: 'Stammdaten' }).click()
    await expect(profile).toContainText('1.1.1990')
    await expect(profile).toContainText('5 NASA Road, 88002 White Sands')
    await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()
    await expect(profile).toContainText('1.1.2022 bis –')
    await expect(profile.getByRole('tab', { name: 'Ehrungen' })).toBeVisible()
    await profile.getByRole('tab', { name: 'Ehrungen' }).click()
    await expect(profile.getByRole('heading', { name: 'Ehrungen', exact: true })).toBeVisible()
    await expect(profile).toContainText('Für dieses Mitglied sind keine Ehrungen erfasst.')
    await profile.getByRole('tab', { name: 'Stammdaten' }).click()
    await expect(profile.getByRole('heading', { name: 'Ehrungen', exact: true })).toHaveCount(0)
    await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()
    await expect(profile.getByRole('heading', { name: 'Mitgliedschaft hinzufügen' })).toHaveCount(0)
    await expect(profile.getByLabel('Austrittsdatum')).toBeVisible()

    await profile.getByRole('tab', { name: 'Stammdaten' }).click()
    await page.getByRole('button', { name: 'Profil bearbeiten' }).click()
    await profile.getByRole('textbox', { name: 'E-Mail-Adresse' }).fill('katherine.johnson@example.invalid')
    await profile.getByLabel('Geburtsdatum').fill('1991-02-02')
    await profile.getByLabel('Straße').fill('7 NASA Road')
    await page.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(profile).toContainText('katherine.johnson@example.invalid')
    await expect(profile).toContainText('2.2.1991')
    await expect(profile).toContainText('7 NASA Road, 88002 White Sands')
  })

  /**
   * Deckt ab:
   * - AC 51: Die Markierung „Keine Bankverbindung“ ist im Profil setzbar und wird gespeichert.
   * - AC 52: Das Profil zeigt die Markierung „Keine Bankverbindung“ an.
   * - E2/F1/S1 AC 21: Die Mitgliederliste kann auf „Keine Bankverbindung“ gefiltert werden.
   */
  test('Keine Bankverbindung markieren, anzeigen und filtern', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await profile.getByRole('button', { name: 'Profil bearbeiten' }).click()
    await profile.getByRole('checkbox', { name: 'Keine Bankverbindung' }).check()
    await profile.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(profile.locator('dl div').filter({ hasText: /^Bankverbindung/ })).toContainText('Keine Bankverbindung')
    await page.getByRole('button', { name: 'Zur Mitgliederliste' }).click()
    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Keine Bankverbindung' }).check()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 8: Konten ohne Änderungsrecht können Mitgliederprofile nicht bearbeiten.
   */
  test('Profilbearbeitung ist ohne Schreibrecht nicht sichtbar', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Profil bearbeiten' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Mitglied löschen' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Zur Mitgliederliste' })).toBeVisible()
    await expect(profile.getByRole('tab', { name: 'Zahlungen/Forderungen' })).toHaveCount(0)
  })

  /** Prüft, dass der Mitgliedstyp Organisation ohne Freigabe in Anlage und Filter ausgeblendet wird. */
  test('Mitgliedstyp Organisation wird ohne Freigabe nicht angeboten', async ({ page }) => {
    await page.route('**/api/members/options', (route) => route.fulfill({ json: { allowOrganizationMembers: false } }))
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Mitglied anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByLabel('Mitgliedstyp')).toHaveCount(0)
    await expect(dialog.getByLabel('Vorname')).toBeVisible()
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await members.openFilters()
    await expect(page.locator('#member-filter-panel-body').getByText('Mitgliedstyp')).toHaveCount(0)
  })

  /** Prüft Bestätigung, Abbruch und endgültige Löschung eines Mitglieds. */
  test('Mitglied nach Bestätigung endgültig löschen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('button', { name: 'Mitglied löschen' }).click()
    const confirmDialog = page.getByRole('dialog')
    await expect(confirmDialog).toContainText('kann nicht wiederhergestellt werden')
    await confirmDialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(profile).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
    await profile.getByRole('button', { name: 'Mitglied löschen' }).click()
    await confirmDialog.getByRole('button', { name: 'Mitglied löschen' }).click()
    await expect(page.getByRole('status')).toContainText('endgültig gelöscht')
    await expect(members.memberRow('Ada Lovelace')).toHaveCount(0)
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Papierkorb', exact: true }).click()
    await expect(page.getByRole('row', { name: /10000000-0000-0000-0000-000000000003/i })).toHaveCount(0)
  })

  /** Prüft direkte Profil-URL, Navigation im aktuellen Tab und das Öffnen in einem neuen Tab über den Link. */
  test('Mitgliederprofil als eigene Seite und per Link öffnen', async ({ page, context }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const link = members.profileLink('Ada Lovelace')
    const href = await link.getAttribute('href')
    expect(href).toContain('bereich=mitglieder')
    expect(href).toContain('mitglied=10000000-0000-0000-0000-000000000003')
    expect(await link.getAttribute('target')).toBeNull()
    await link.click()
    await expect(page).toHaveURL(/mitglied=10000000-0000-0000-0000-000000000003/)
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await expect(page.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
    await page.getByRole('button', { name: 'Zur Mitgliederliste' }).click()
    await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toHaveCount(0)
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()

    const newPage = await context.newPage()
    await newPage.goto(new URL(href!, page.url()).toString())
    await expect(newPage.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
    await expect(newPage.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
    await newPage.close()
  })
})
