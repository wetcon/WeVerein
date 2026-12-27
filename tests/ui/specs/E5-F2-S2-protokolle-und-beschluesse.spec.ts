// Story: E5 Termine, Sitzungen und Abstimmungen/F2 Sitzungen und Protokolle/S2 Protokolle und Beschlüsse dokumentieren.md
// Gruppe „Protokoll und Beschluss dokumentieren und veröffentlichen“: AK 1, 2, 3
// Gruppe „Veröffentlichung im Änderungsprotokoll nachvollziehen“: AK 4
import { expect, test } from '../fixtures/test'
import { MeetingsAdminPage } from '../pages/MeetingsPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

test.describe('S2 Protokolle und Beschlüsse dokumentieren', () => {
  /**
   * Deckt ab:
   * - AK 1: Das Backend speichert `Meeting.Minutes` getrennt vom Entwurf und veröffentlichten Status.
   * - AK 2: Ein Beschluss ist einer Sitzung über `Resolution.MeetingId` zugeordnet.
   * - AK 3: Ein veröffentlichter Beschluss enthält `Resolution.Text` und `Resolution.Result`.
   */
  test('Protokoll und Beschluss dokumentieren und veröffentlichen', async ({ page, browser }) => {
    await signInAdmin(page)
    const admin = new MeetingsAdminPage(page)
    await admin.openMeetings()
    await page.getByRole('button', { name: 'Sitzung anlegen' }).click()
    const createDialog = page.getByRole('dialog')
    await createDialog.getByLabel('Sitzungstitel').fill('Mitgliederversammlung')
    await createDialog.getByLabel('Beginn der Sitzung').fill('2027-10-01T18:00')
    await createDialog.getByLabel('Ende der Sitzung').fill('2027-10-01T20:00')
    await createDialog.getByRole('button', { name: 'Sitzung speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Sitzung wurde angelegt.' })).toBeVisible()

    const row = page.getByRole('row', { name: /Mitgliederversammlung/ })
    await row.getByRole('button', { name: 'Bearbeiten' }).click()
    await expect(page.getByRole('heading', { name: 'Mitgliederversammlung.' })).toBeVisible()
    await page.getByRole('textbox', { name: 'Protokolltext', exact: true }).fill('Die Versammlung beginnt um 18 Uhr.')
    await page.getByRole('button', { name: 'Protokoll speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Das Protokoll wurde gespeichert.' })).toBeVisible()
    await page.getByRole('navigation', { name: 'Tagesordnung im Protokoll' }).getByRole('button', { name: 'Allgemein' }).click()
    const general = page.getByRole('region', { name: 'Allgemein', exact: true })
    await general.getByRole('button', { name: 'Bearbeiten' }).click()
    await general.getByRole('button', { name: 'Beschluss erfassen' }).click()
    await general.getByLabel('Beschluss 1', { exact: true }).fill('Beitragserhöhung um 5 Euro')
    await general.getByLabel('Ergebnis 1', { exact: true }).fill('Angenommen')
    await page.getByRole('button', { name: 'Protokoll speichern' }).click()
    await expect(general).toContainText('Beitragserhöhung um 5 Euro')
    await expect(general).toContainText('Angenommen')

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    await expect(ada.page.getByRole('region', { name: 'Sitzungen im Mitgliederbereich' })).not.toContainText('Mitgliederversammlung')

    await page.getByText('Status und Videomeeting', { exact: true }).click()
    await page.getByRole('combobox', { name: 'Status', exact: true }).selectOption('Published')
    await page.getByRole('button', { name: 'Sitzung speichern', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Sitzung wurde gespeichert.' })).toBeVisible()
    await expect(page.getByText(/Veröffentlicht/).first()).toBeVisible()
    await expect(page.getByText(/Änderungen sind nach dem Speichern für die freigegebene Zielgruppe sichtbar/)).toBeVisible()

    await ada.page.reload()
    await ada.page.getByRole('button', { name: 'Termine', exact: true }).click()
    const portalMeetings = ada.page.getByRole('region', { name: 'Sitzungen im Mitgliederbereich' })
    await expect(portalMeetings).toContainText('Mitgliederversammlung')
    await expect(portalMeetings).toContainText('Die Versammlung beginnt um 18 Uhr.')
    await expect(portalMeetings).toContainText('Beitragserhöhung um 5 Euro')
    await expect(portalMeetings).toContainText('Ergebnis: Angenommen')
    await ada.context.close()
  })

  /**
   * Deckt ab:
   * - AK 4: Eine Veröffentlichung wird mit Zeitpunkt und verantwortlichem Administrationskonto protokolliert.
   */
  test('Veröffentlichung im Änderungsprotokoll nachvollziehen', async ({ page }) => {
    await signInAdmin(page)
    await new MeetingsAdminPage(page).openMeetings()
    await page.getByRole('button', { name: 'Sitzung anlegen' }).click()
    const createDialog = page.getByRole('dialog')
    await createDialog.getByLabel('Sitzungstitel').fill('Protokollsitzung')
    await createDialog.getByLabel('Beginn der Sitzung').fill('2027-11-01T18:00')
    await createDialog.getByLabel('Ende der Sitzung').fill('2027-11-01T20:00')
    await createDialog.getByRole('button', { name: 'Sitzung speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Sitzung wurde angelegt.' })).toBeVisible()
    await page.getByRole('row', { name: /Protokollsitzung/ }).getByRole('button', { name: 'Bearbeiten' }).click()
    await page.getByText('Status und Videomeeting', { exact: true }).click()
    await page.getByRole('combobox', { name: 'Status', exact: true }).selectOption('Published')
    await page.getByRole('button', { name: 'Sitzung speichern', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Sitzung wurde gespeichert.' })).toBeVisible()
    await page.getByRole('button', { name: 'Zur Sitzungsliste' }).click()

    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const administration = nav.getByRole('button', { name: 'Administration', exact: true })
    if (await administration.getAttribute('aria-expanded') !== 'true') await administration.click()
    await nav.getByRole('button', { name: 'Änderungsprotokoll', exact: true }).click()
    await page.getByLabel('Objektart').fill('Meeting')
    await page.getByLabel('Aktion').fill('MeetingPublished')
    await page.getByRole('button', { name: 'Filter anwenden' }).click()
    const auditRow = page.getByRole('row', { name: /MeetingPublished/ })
    await expect(auditRow).toBeVisible()
    await expect(auditRow).toContainText('admin@example.invalid')
  })
})
