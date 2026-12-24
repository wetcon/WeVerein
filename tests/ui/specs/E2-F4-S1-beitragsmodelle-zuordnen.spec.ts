// Story: E2 Mitglieder und Mitgliedschaften/F4 Beiträge und Datenübernahme/S1 Beitragsmodelle zuordnen.md
// Gruppe „Eintrittsregel auswählen“: AK 9, 10, 11, 19, 21, 30.
// Gruppe „Mehrere Gruppen zuordnen“: AK 4.
// Gruppe „Gruppenbeitrag verlangt Gruppe oder Abteilung“: AK 27.
// Nicht über die UI prüfbar: AK 1, 2, 3, 5, 6, 7, 8, 12, 13, 14, 15, 16, 17, 20, 22, 23, 24, 25, 26, 28, 29, 31 (serverseitige Validierung und Berechnung, zeitliche Wirkung, Löschregeln und Beitragsforderungen).
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { ContributionsPage } from '../pages/ContributionsPage'

test.describe('S1 Beitragsmodelle zuordnen', () => {
  /**
   * Deckt ab:
   * - AK 9: Für `ContributionGroup.EntryRule` kann der volle Jahresbeitrag gewählt werden.
   * - AK 10: Für `ContributionGroup.EntryRule` kann eine monatsanteilige Berechnung einschließlich des Eintrittsmonats gewählt werden.
   * - AK 11: Für `ContributionGroup.EntryRule` kann der erste Beitrag ab dem folgenden Kalenderjahr gewählt werden.
   */
  test('Eintrittsregel auswählen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await new ContributionsPage(page).open()
    await page.getByRole('button', { name: 'Beitragsgruppe anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByRole('option', { name: 'Voller Jahresbeitrag' })).toHaveCount(1)
    await expect(dialog.getByRole('option', { name: 'Monatsanteilig einschließlich Eintrittsmonat' })).toHaveCount(1)
    await expect(dialog.getByRole('option', { name: 'Erster Beitrag im Folgejahr' })).toHaveCount(1)
    await dialog.getByLabel('Name', { exact: true }).fill('Erwachsene')
    await dialog.getByLabel('Geltungsbereich').selectOption('Group')
    await expect(dialog.getByLabel('Gruppe/Abteilung')).toHaveCount(0)
    await expect(dialog.getByLabel('Obligatorischer Gruppenbeitrag')).toBeVisible()
    await dialog.getByLabel('Jahresbetrag in Euro').fill('120,00')
    await dialog.getByLabel('Eintrittsregel').selectOption('MonthlyProrated')
    await dialog.getByRole('button', { name: 'Beitragsgruppe speichern' }).click()
    await expect(page.getByRole('row', { name: /Erwachsene/ })).toContainText('Gruppe')
    await expect(page.getByRole('row', { name: /Erwachsene/ })).toContainText('120,00')
  })

  /**
   * Deckt ab:
   * - AK 4: Ein Mitglied kann mehreren aktiven Beitragsgruppen zugeordnet werden.
   */
  test('Mehrere Gruppen einem Mitglied zuordnen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    for (const name of ['Gruppe A', 'Gruppe B']) {
      const response = await page.request.post('/api/contributions/groups', { data: { name, annualAmount: 120, currency: 'EUR', entryRule: 'FullYear', isActive: true } })
      expect(response.ok()).toBeTruthy()
    }
    const contributions = new ContributionsPage(page)
    await contributions.open()
    await contributions.selectMember('Ada Lovelace')
    for (const name of ['Gruppe A', 'Gruppe B']) {
      await page.getByLabel('Zusätzliche Beitragsgruppe').selectOption({ label: name })
      await page.getByRole('button', { name: 'Gruppe zuordnen' }).click()
      await expect(page.getByRole('region', { name: 'Zugeordnete Beitragsgruppen' }).getByRole('row', { name: new RegExp(name) })).toBeVisible()
    }
    const assignments = page.getByRole('region', { name: 'Zugeordnete Beitragsgruppen' })
    await expect(assignments.getByRole('row', { name: /Gruppe A/ })).toBeVisible()
    await expect(assignments.getByRole('row', { name: /Gruppe B/ })).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 27: Die Beitragsverwaltung verlangt bei der Zuordnung oder beim Wechsel zu einem Gruppenbeitrag eine Auswahl in „Gruppe/Abteilung“ und zeigt die gewählte Gruppe oder Abteilung in der Tabelle der Beitragszuordnungen an.
   */
  test('Gruppenbeitrag verlangt Gruppe oder Abteilung', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const departmentResponse = await page.request.post('/api/groups', {
      data: { name: 'Fußball', description: 'Abteilung', isActive: true },
    })
    expect(departmentResponse.ok()).toBeTruthy()
    for (const name of ['Fußballbeitrag', 'Handballbeitrag']) {
      const response = await page.request.post('/api/contributions/groups', {
        data: { name, annualAmount: 60, currency: 'EUR', entryRule: 'FullYear', isActive: true, scope: 'Group' },
      })
      expect(response.ok()).toBeTruthy()
    }

    const contributions = new ContributionsPage(page)
    await contributions.open()
    await contributions.selectMember('Ada Lovelace')
    const assignments = page.getByRole('region', { name: 'Zugeordnete Beitragsgruppen' })
    await page.getByLabel('Zusätzliche Beitragsgruppe').selectOption({ label: 'Fußballbeitrag' })
    const departmentSelect = page.getByLabel('Gruppe/Abteilung', { exact: true })
    await expect(departmentSelect).toHaveAttribute('required', '')
    await page.getByRole('button', { name: 'Gruppe zuordnen' }).click()
    await expect(assignments.getByRole('row', { name: /Fußballbeitrag/ })).toHaveCount(0)
    await departmentSelect.selectOption({ label: 'Fußball' })
    await page.getByRole('button', { name: 'Gruppe zuordnen' }).click()
    await expect(assignments.getByRole('row', { name: /Fußballbeitrag/ })).toContainText('Fußball')

    await page.getByLabel('Bisherige Beitragsgruppe').selectOption({ label: 'Fußballbeitrag' })
    await page.getByLabel('Neue Beitragsgruppe').selectOption({ label: 'Handballbeitrag' })
    const changeDepartmentSelect = page.getByLabel('Gruppe/Abteilung für Wechsel', { exact: true })
    await expect(changeDepartmentSelect).toHaveAttribute('required', '')
    await page.getByRole('button', { name: 'Wechsel zum Jahresbeginn vormerken' }).click()
    await expect(assignments.getByRole('row', { name: /Handballbeitrag/ })).toHaveCount(0)
    await changeDepartmentSelect.selectOption({ label: 'Fußball' })
    await page.getByRole('button', { name: 'Wechsel zum Jahresbeginn vormerken' }).click()
    await expect(assignments.getByRole('row', { name: /Handballbeitrag/ })).toContainText('Fußball')
  })

  /**
   * Deckt die Pflege einer Altersstaffelung und den berechneten Erstbeitrag ab.
   */
  test('Altersstaffelung anlegen und anwenden', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const contributions = new ContributionsPage(page)
    await contributions.open()
    await page.getByRole('button', { name: 'Beitragsgruppe anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Name', { exact: true }).fill('Staffel')
    await dialog.getByLabel('Jahresbetrag in Euro').fill('120,00')
    await dialog.getByRole('button', { name: 'Altersstufe hinzufügen' }).click()
    await dialog.getByRole('button', { name: 'Altersstufe hinzufügen' }).click()
    await dialog.getByLabel('Von Alter Stufe 1').fill('0')
    await dialog.getByLabel('Bis Alter Stufe 1').fill('15')
    await dialog.getByLabel('Jahresbetrag Stufe 1').fill('60,00')
    await dialog.getByLabel('Von Alter Stufe 2').fill('16')
    await dialog.getByLabel('Jahresbetrag Stufe 2').fill('100,00')
    await dialog.getByRole('button', { name: 'Beitragsgruppe speichern' }).click()
    await expect(page.getByRole('row', { name: /Staffel/ })).toContainText('2 Stufen')

    await contributions.selectMember('Ada Lovelace')
    await page.getByLabel('Zusätzliche Beitragsgruppe').selectOption({ label: 'Staffel' })
    await page.getByRole('button', { name: 'Gruppe zuordnen' }).click()
    await expect(page.getByRole('region', { name: 'Zugeordnete Beitragsgruppen' }).getByRole('row', { name: /Staffel/ })).toContainText('100,00')
  })

  /**
   * Deckt die bestätigte Löschung ohne Mitgliedszuordnung und den sichtbaren Konflikt bei Referenzen ab.
   */
  test('Beitragsgruppen löschen oder referenzierte Löschung ablehnen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    for (const name of ['Gruppe ohne Mitglied', 'Gruppe mit Mitglied']) {
      const response = await page.request.post('/api/contributions/groups', { data: { name, annualAmount: 120, currency: 'EUR', entryRule: 'FullYear', isActive: true } })
      expect(response.ok()).toBeTruthy()
    }

    await new ContributionsPage(page).open()
    await new ContributionsPage(page).selectMember('Ada Lovelace')
    await page.getByLabel('Zusätzliche Beitragsgruppe').selectOption({ label: 'Gruppe mit Mitglied' })
    await page.getByRole('button', { name: 'Gruppe zuordnen' }).click()

    const assignedRow = page.getByRole('row', { name: /Gruppe mit Mitglied/ })
    await assignedRow.getByRole('button', { name: 'Löschen' }).click()
    const deleteDialog = page.getByRole('dialog', { name: 'Beitragsgruppe löschen' })
    await deleteDialog.getByRole('button', { name: 'Beitragsgruppe löschen' }).click()
    await expect(deleteDialog.getByRole('alert')).toContainText('solange sie einem Mitglied zugeordnet ist')
    await deleteDialog.getByRole('button', { name: 'Abbrechen' }).click()

    const unusedRow = page.getByRole('row', { name: /Gruppe ohne Mitglied/ })
    await unusedRow.getByRole('button', { name: 'Löschen' }).click()
    await page.getByRole('dialog', { name: 'Beitragsgruppe löschen' }).getByRole('button', { name: 'Beitragsgruppe löschen' }).click()
    await expect(page.getByRole('row', { name: /Gruppe ohne Mitglied/ })).toHaveCount(0)
    await expect(page.getByRole('status')).toContainText('Die Beitragsgruppe wurde gelöscht.')
  })
})
