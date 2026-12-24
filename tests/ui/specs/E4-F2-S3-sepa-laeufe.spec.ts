import { readFile } from 'node:fs/promises'
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S3 Beitragslauf für SEPA-Lastschriften', () => {
  /** Prüft Vorschau, Skip-Grund, Vorabinformation, XML-Export, Einzugsbestätigung und Rückgabe mit Freigabe. */
  test('Beitragslauf vorbereiten, exportieren, bestätigen und Rückgabe freigeben', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const fixtureResponse = await page.request.post('/api/testdata/sepa-run')
    expect(fixtureResponse.ok()).toBeTruthy()
    const fixture = await fixtureResponse.json() as {
      groupId: string
      groupName: string
      contributionYear: number
      plannedCollectionDate: string
      preNotificationLeadDays: number
    }

    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const financeParent = nav.getByRole('button', { name: 'Buchhaltung und Finanzen', exact: true })
    const financeChild = nav.getByRole('button', { name: 'Beitragslauf für SEPA-Lastschriften', exact: true })
    await expect(financeChild).toHaveCount(0)
    await financeParent.click()
    await expect(financeParent).toHaveAttribute('aria-expanded', 'true')
    await expect(financeChild).toBeVisible()
    await financeParent.click()
    await expect(financeChild).toHaveCount(0)
    await financeParent.click()
    await financeChild.click()
    await expect(page.getByRole('heading', { name: 'Beitragslauf für SEPA-Lastschriften.' })).toBeVisible()

    await page.getByLabel('Abteilung oder Hauptverein').selectOption(fixture.groupId)
    await page.getByLabel('Beitragsjahr').fill(String(fixture.contributionYear))
    await page.getByLabel('Zusammenfassung').selectOption('PerPayer')
    await page.getByLabel('Geplantes Einzugsdatum').fill(fixture.plannedCollectionDate)
    await page.getByLabel('Vorabfrist').fill(String(fixture.preNotificationLeadDays))
    await page.getByRole('button', { name: 'Beitragslauf vorbereiten' }).click()
    await expect(page.getByRole('status')).toContainText('Der Beitragslauf wurde vorbereitet.')
    await expect(page.getByRole('heading', { name: `Beitragslauf ${fixture.contributionYear}` })).toBeVisible()
    await expect(page.getByText(new RegExp(`Bereich: ${fixture.groupName}\\.`))).toBeVisible()
    await expect(page.getByText(/1 enthaltene Forderungen in 1 Lastschriften/)).toBeVisible()
    const claims = page.getByRole('region', { name: 'Beitragsforderungen' })
    await expect(claims.getByRole('row', { name: /Ada Lovelace.*SEPA-Jahresbeitrag.*120,00.*Enthalten/ })).toBeVisible()
    await expect(claims.getByRole('row', { name: /Grace Hopper.*SEPA-Jahresbeitrag.*Kein gültiges Mandat\./ })).toBeVisible()
    await claims.getByLabel('Mitglied filtern').fill('Grace')
    await expect(claims.getByRole('row', { name: /Ada Lovelace/ })).toHaveCount(0)
    await expect(claims.getByRole('row', { name: /Grace Hopper/ })).toBeVisible()
    await claims.getByLabel('Mitglied filtern').fill('Niemand')
    await expect(claims.getByText('Keine Beitragsforderungen für die Filter gefunden.')).toBeVisible()
    await claims.getByLabel('Mitglied filtern').fill('')
    await claims.getByLabel('Status filtern').selectOption('Enthalten')
    await expect(claims.getByRole('row', { name: /Ada Lovelace/ })).toBeVisible()
    await expect(claims.getByRole('row', { name: /Grace Hopper/ })).toHaveCount(0)
    await claims.getByLabel('Status filtern').selectOption('')
    await claims.getByLabel('Hinweis filtern').fill('Mandat')
    await expect(claims.getByRole('row', { name: /Grace Hopper/ })).toBeVisible()
    await expect(claims.getByRole('row', { name: /Ada Lovelace/ })).toHaveCount(0)
    await claims.getByLabel('Hinweis filtern').fill('')
    await expect(page.getByRole('button', { name: 'Lastschriftdatei erzeugen' })).toBeEnabled()

    await page.getByRole('button', { name: 'Lastschriftdatei erzeugen' }).click()
    const optionalExportDialog = page.getByRole('dialog', { name: 'Lastschriftdatei erzeugen.' })
    await expect(optionalExportDialog.getByLabel('Vorabinformation vor dem Export an alle Mitglieder mit E-Mail-Adresse senden')).toBeVisible()
    await optionalExportDialog.getByRole('button', { name: 'Abbrechen', exact: true }).click()

    await page.getByRole('button', { name: 'Vorabinformation senden' }).click()
    await expect(page.getByRole('status')).toContainText('Die Vorabinformationen wurden an Mitglieder mit E-Mail-Adresse versendet und protokolliert.')
    await expect(page.getByRole('row', { name: /Ada Lovelace.*ada@example\.invalid.*Gesendet/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Grace Hopper.*grace@example\.invalid.*Gesendet/ })).toBeVisible()

    await page.getByRole('button', { name: 'Lastschriftdatei erzeugen' }).click()
    const exportDialog = page.getByRole('dialog', { name: 'Lastschriftdatei erzeugen.' })
    await exportDialog.getByLabel('Lastschriftdatei ausdrücklich bestätigen').check()
    await exportDialog.getByRole('button', { name: 'Erzeugen', exact: true }).click()
    await expect(page.getByRole('status')).toContainText('Die Lastschriftdatei wurde erstellt und kann heruntergeladen werden.')
    await expect(page.getByRole('button', { name: 'Lastschriftdatei herunterladen' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Geplante Lastschriften' })).toBeVisible()
    await expect(claims.getByRole('row', { name: /Ada Lovelace.*SEPA-Jahresbeitrag.*In Datei aufgenommen/ })).toBeVisible()

    const downloadPromise = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Lastschriftdatei herunterladen' }).click()
    const download = await downloadPromise
    expect(download.suggestedFilename()).toMatch(/^sep-lastschrift-\d{4}(-[0-9a-f]+)?\.xml$/)
    const downloadPath = await download.path()
    expect(downloadPath).not.toBeNull()
    const xml = await readFile(downloadPath!, 'utf8')
    expect(xml).toContain('urn:iso:std:iso:20022:tech:xsd:pain.008.001.02')
    expect(xml).toContain('<MndtId>UI-MANDATE-1</MndtId>')
    expect(xml).toContain('<IBAN>DE89370400440532013000</IBAN>')

    await page.getByRole('button', { name: 'Einzug bestätigen', exact: true }).click()
    const collectionDialog = page.getByRole('dialog', { name: 'Einzug bestätigen.' })
    await collectionDialog.getByLabel('Erfolgreichen Einzug ausdrücklich bestätigen').check()
    await collectionDialog.getByRole('button', { name: 'Einzug bestätigen', exact: true }).click()
    await expect(page.getByRole('status')).toContainText('Der erfolgreiche Einzug wurde bestätigt.')
    await expect(page.getByRole('region', { name: 'Geplante Lastschriften' })).toHaveCount(0)
    await expect(page.getByRole('region', { name: 'Beitragsforderungen' })).toBeVisible()
    await expect(claims.getByRole('row', { name: /Ada Lovelace.*SEPA-Jahresbeitrag.*Bezahlt/ })).toBeVisible()
    const debitList = page.locator('details', { has: page.getByText('Lastschriftenliste', { exact: true }) })
    await expect(debitList).not.toHaveAttribute('open', '')
    await debitList.locator('summary').click()
    await expect(debitList.getByRole('row', { name: /Ada Lovelace.*UI-MANDATE-1.*120,00/ })).toBeVisible()

    await page.getByRole('button', { name: 'Rückgabe erfassen' }).click()
    const returnDialog = page.getByRole('dialog', { name: 'Rückgabe erfassen.' })
    await returnDialog.getByLabel('Grund der Rückgabe').fill('Konto nicht gedeckt')
    await returnDialog.getByRole('button', { name: 'Rückgabe speichern' }).click()
    await expect(returnDialog).toBeHidden()
    await expect(page.getByRole('status')).toContainText('Die Rückgabe wurde erfasst.')
    await expect(claims.getByRole('row', { name: /Ada Lovelace.*SEPA-Jahresbeitrag.*Fehlgeschlagen/ })).toBeVisible()
    await page.getByRole('button', { name: 'Erneuten Einzug freigeben' }).click()
    await expect(page.getByRole('status')).toContainText('Der erneute Einzug der Forderung wurde freigegeben.')

    await nav.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Zahlungen/Forderungen' }).click()
    await expect(profile.getByRole('heading', { name: 'Zahlungen und Stornierungen' })).toBeVisible()
    await expect(profile).toContainText('Abbuchung')
    await expect(profile).toContainText('Stornierung')
    await expect(profile).toContainText('Konto nicht gedeckt')
    await expect(profile.getByRole('heading', { name: 'Forderungen' })).toBeVisible()
  })

  /** Prüft, dass ein vorbereiteter Beitragslauf nach Bestätigung gelöscht werden kann. */
  test('Vorbereiteten Beitragslauf löschen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const fixtureResponse = await page.request.post('/api/testdata/sepa-run')
    expect(fixtureResponse.ok()).toBeTruthy()
    const fixture = await fixtureResponse.json() as {
      groupId: string
      contributionYear: number
      plannedCollectionDate: string
    }
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    await nav.getByRole('button', { name: 'Buchhaltung und Finanzen', exact: true }).click()
    await nav.getByRole('button', { name: 'Beitragslauf für SEPA-Lastschriften', exact: true }).click()
    await page.getByLabel('Abteilung oder Hauptverein').selectOption(fixture.groupId)
    await page.getByLabel('Beitragsjahr').fill(String(fixture.contributionYear))
    await page.getByLabel('Geplantes Einzugsdatum').fill(fixture.plannedCollectionDate)
    await page.getByRole('button', { name: 'Beitragslauf vorbereiten' }).click()
    await expect(page.getByRole('heading', { name: `Beitragslauf ${fixture.contributionYear}` })).toBeVisible()

    await page.getByRole('button', { name: 'Beitragslauf löschen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Beitragslauf löschen.' })
    await dialog.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('status')).toContainText('Der Beitragslauf wurde gelöscht.')
    await expect(page.getByText('Noch keine Beitragsläufe vorhanden.')).toBeVisible()
    await expect(page.getByRole('heading', { name: `Beitragslauf ${fixture.contributionYear}` })).toHaveCount(0)
    await nav.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Zahlungen/Forderungen' }).click()
    await expect(profile).toContainText('Für dieses Mitglied sind keine Beitragsforderungen erfasst.')
  })

  /** Prüft, dass der Finanzbereich ohne Finanzleserecht nicht angeboten und serverseitig verweigert wird. */
  test('Beitragsläufe erfordern Finanzleserecht', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await expect(page.getByRole('navigation', { name: 'Hauptnavigation' })
      .getByRole('button', { name: 'Buchhaltung und Finanzen', exact: true })).toHaveCount(0)
    await expect(page.getByRole('navigation', { name: 'Hauptnavigation' })
      .getByRole('button', { name: 'Beitragslauf für SEPA-Lastschriften', exact: true })).toHaveCount(0)
    expect((await page.request.get('/api/contribution-runs')).status()).toBe(403)
  })
})
