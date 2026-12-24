// Stories: E8 Dateien, Mitgliederbereich und App/F1 Dateiverwaltung/S1–S5
import { expect, test } from '../fixtures/test'
import type { Page } from '@playwright/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

const adaId = '10000000-0000-0000-0000-000000000003'

/** Meldet die Administration an und öffnet die Dateiverwaltung. */
async function openFiles(page: Page) {
  await new MembersListPage(page).signIn()
  await page.goto('/?bereich=dateien')
  await page.getByRole('heading', { name: 'Dateien.' }).waitFor()
}

/** Legt über die Oberfläche einen Ordner im geöffneten Ordner an. */
async function createFolder(page: Page, name: string) {
  await page.getByRole('button', { name: 'Ordner anlegen' }).click()
  const dialog = page.getByRole('dialog', { name: 'Ordner anlegen' })
  await dialog.getByLabel('Ordnername').fill(name)
  await dialog.getByRole('button', { name: 'Ordner speichern' }).click()
  await expect(dialog).toBeHidden()
}

/** Öffnet das Aktionsmenü eines Eintrags und wählt eine Aktion. */
async function choose(page: Page, item: string, action: string) {
  await page.getByRole('button', { name: `Aktionen für ${item}`, exact: true }).click()
  await page.getByRole('group', { name: `Aktionen für ${item}` }).getByText(action, { exact: true }).click()
}

/** Legt eine Datei direkt über die API an. */
async function upload(page: Page, name: string, folderId?: string, mimeType = 'text/plain') {
  const response = await page.request.post('/api/files', { multipart: {
    File: { name, mimeType, buffer: Buffer.from(`Inhalt ${name}`) }, ...(folderId && { FolderId: folderId }),
  } })
  expect(response.ok()).toBeTruthy()
  return await response.json() as { fileEntryId: string }
}

/** Legt einen Ordner direkt über die API an. */
async function folder(page: Page, name: string, parentFolderId?: string) {
  const response = await page.request.post('/api/files/folders', { data: { name, parentFolderId } })
  expect(response.ok()).toBeTruthy()
  return (await response.json() as { fileFolderId: string }).fileFolderId
}

/** Legt eine Gruppe an und ordnet ihr auf Wunsch Ada zu. */
async function group(page: Page, name: string, withAda = false) {
  const response = await page.request.post('/api/groups', { data: { name } })
  expect(response.ok()).toBeTruthy()
  const { groupId } = await response.json() as { groupId: string }
  if (withAda) expect((await page.request.post(`/api/member-groups/${groupId}/members`, { data: { memberId: adaId, validFrom: '2022-01-01' } })).ok()).toBeTruthy()
  return groupId
}

test.describe('E8 F1 Dateiverwaltung', () => {
  /** Prüft Navigation, Verlauf, Neuladen, Suche und Mehrfachupload mit Namenskonflikt. */
  test('Verschachtelte Ordner öffnen und Dateien mit Konfliktlösung hochladen', async ({ page }) => {
    await openFiles(page)
    const path = page.getByRole('navigation', { name: 'Ordnerpfad' })
    const content = page.getByRole('region', { name: 'Ordnerinhalt' })
    await createFolder(page, 'Pläne')
    await content.getByRole('button', { name: 'Pläne', exact: true }).click()
    await expect(content).toContainText('Dieser Ordner ist leer.')
    await createFolder(page, '2026')
    await content.getByRole('button', { name: '2026', exact: true }).click()
    await expect(path).toHaveText(/Dateien\s*Pläne\s*2026/)
    await page.goBack()
    await expect(path.getByText('Pläne')).toHaveAttribute('aria-current', 'page')
    await page.goForward()
    await page.reload()
    await expect(path.getByText('2026')).toHaveAttribute('aria-current', 'page')

    await page.locator('header').getByRole('button', { name: 'Dateien hochladen' }).click()
    let dialog = page.getByRole('dialog', { name: 'Dateien hochladen' })
    await expect(dialog).toContainText('Dateien / Pläne / 2026')
    await dialog.getByLabel('Dateien auswählen').setInputFiles([
      { name: 'training.txt', mimeType: 'text/plain', buffer: Buffer.from('Alt') },
      { name: 'spiele.txt', mimeType: 'text/plain', buffer: Buffer.from('Spiele') },
    ])
    await dialog.getByRole('button', { name: '2 Dateien hochladen' }).click()
    await expect(dialog.getByText('Abgeschlossen')).toHaveCount(2)
    await dialog.getByRole('button', { name: 'Schließen', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: '2 Dateien wurden hochgeladen.' })).toBeVisible()

    const transfer = await page.evaluateHandle(() => {
      const data = new DataTransfer()
      data.items.add(new File(['Neu'], 'TRAINING.txt', { type: 'text/plain' }))
      return data
    })
    await page.locator('.files-drop').dispatchEvent('drop', { dataTransfer: transfer })
    dialog = page.getByRole('dialog', { name: 'Dateien hochladen' })
    await dialog.getByRole('button', { name: '1 Datei hochladen' }).click()
    await expect(dialog.getByRole('button', { name: 'Überspringen' })).toBeVisible()
    await dialog.getByRole('button', { name: 'Beide behalten' }).click()
    await expect(dialog.getByText('Abgeschlossen')).toBeVisible()
    await dialog.getByRole('button', { name: 'Schließen', exact: true }).click()
    await expect(content.getByRole('link', { name: 'TRAINING (2).txt' })).toBeVisible()

    await path.getByRole('button', { name: 'Dateien' }).click()
    await page.getByLabel('Dateien und Ordner durchsuchen').fill('spiele')
    await page.getByRole('button', { name: 'Suchen' }).click()
    await expect(page.getByRole('region', { name: 'Treffer in allen Ordnern' }).getByRole('row', { name: /spiele\.txt/ })).toContainText('Dateien / Pläne / 2026')
  })

  /** Prüft Freigabe, Vererbung, Hinweis beim Verschieben, Umbenennen und vollständiges Löschen. */
  test('Ordner für Gruppen freigeben, verschieben und mit Inhalt löschen', async ({ page }) => {
    await openFiles(page)
    await group(page, 'Vorstand')
    const shared = await folder(page, 'Vorstandsakten')
    await upload(page, 'protokoll.txt', shared)
    await upload(page, 'notiz.txt')
    await page.reload()
    await expect(page.getByRole('row', { name: /notiz\.txt/ })).toContainText('Nur Verwaltung')
    await page.getByRole('button', { name: /Vorstandsakten verwalten$/ }).click()
    let dialog = page.getByRole('dialog', { name: 'Vorstandsakten' })
    await expect(dialog.getByLabel('Hauptverein (Alle Mitglieder)')).toBeVisible()
    await dialog.getByLabel('Vorstand', { exact: true }).check()
    await dialog.getByRole('button', { name: 'Zugriff speichern' }).click()
    await expect(page.getByRole('row', { name: /Vorstandsakten/ }).locator('.dt-badge')).toHaveText('Vorstand')

    await choose(page, 'notiz.txt', 'Verschieben')
    dialog = page.getByRole('dialog', { name: /notiz\.txt/ })
    await dialog.getByRole('radio', { name: 'Vorstandsakten' }).check()
    await expect(dialog).toContainText('Zusätzlich Zugriff erhalten: Vorstand')
    await dialog.getByRole('button', { name: 'Hierher verschieben' }).click()
    await page.getByRole('button', { name: 'Vorstandsakten', exact: true }).click()
    await expect(page.getByRole('row', { name: /notiz\.txt/ })).toContainText('Vorstand')
    await choose(page, 'notiz.txt', 'Zugriff verwalten')
    dialog = page.getByRole('dialog', { name: 'notiz.txt' })
    await expect(dialog.getByRole('region', { name: 'Geerbter Zugriff' })).toContainText('aus Ordner „Vorstandsakten“')
    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()

    await choose(page, 'notiz.txt', 'Umbenennen')
    dialog = page.getByRole('dialog', { name: 'Umbenennen' })
    await dialog.getByLabel('Dateiname').fill('Protokoll.txt')
    await dialog.getByRole('button', { name: 'Namen speichern' }).click()
    await expect(dialog.getByRole('alert')).toContainText('bereits vorhanden')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()

    await page.getByRole('navigation', { name: 'Ordnerpfad' }).getByRole('button', { name: 'Dateien' }).click()
    await choose(page, 'Vorstandsakten', 'Löschen')
    dialog = page.getByRole('dialog', { name: 'Endgültig löschen' })
    await expect(dialog).toContainText('0 Unterordner und 2 Dateien')
    await dialog.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(page.getByText('Dieser Ordner ist leer.')).toBeVisible()
  })

  /** Prüft Ablaufdatum, Filter, Sammeldownload sowie Erstellen und Deaktivieren eines öffentlichen Links. */
  test('Dateien befristen, gesammelt herunterladen und öffentlich verlinken', async ({ page, playwright }) => {
    await openFiles(page)
    await upload(page, 'satzung.txt')
    await upload(page, 'plan.txt')
    await page.reload()
    await page.getByLabel('Alle Einträge auswählen').check()
    await page.getByRole('button', { name: 'Ablaufdatum setzen' }).click()
    let dialog = page.getByRole('dialog', { name: '2 Einträge' })
    await dialog.getByLabel('Verfügbar bis').fill('2099-12-31')
    await dialog.getByRole('button', { name: 'Datum speichern' }).click()
    await expect(page.getByText('31.12.2099')).toHaveCount(2)
    await choose(page, 'satzung.txt', 'Ablaufdatum')
    dialog = page.getByRole('dialog', { name: 'satzung.txt' })
    await dialog.getByRole('button', { name: 'Datum entfernen' }).click()
    await expect(page.getByText('31.12.2099')).toHaveCount(1)
    await page.getByLabel('Nur abgelaufene Dateien').check()
    await expect(page.getByText('Keine Dateien oder Ordner gefunden.')).toBeVisible()
    await page.getByLabel('Nur abgelaufene Dateien').uncheck()

    await page.getByLabel('Alle Einträge auswählen').check()
    await page.getByRole('button', { name: 'Auswahl herunterladen' }).click()
    const archive = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Download starten' }).click()
    expect((await archive).suggestedFilename()).toBe('dateien.zip')
    const single = page.waitForEvent('download')
    await page.getByRole('link', { name: 'plan.txt' }).click()
    expect((await single).suggestedFilename()).toBe('plan.txt')

    await choose(page, 'satzung.txt', 'Zugriff verwalten')
    dialog = page.getByRole('dialog', { name: 'satzung.txt' })
    await dialog.getByRole('button', { name: 'Öffentlichen Link erstellen' }).click()
    await expect(dialog).toContainText('ohne Anmeldung')
    await dialog.getByRole('button', { name: 'Öffentlich verlinken' }).click()
    const address = await dialog.getByLabel('Adresse').inputValue()
    const anonymous = await playwright.request.newContext()
    const published = await anonymous.get(address)
    expect(published.status()).toBe(200)
    expect(await published.text()).toBe('Inhalt satzung.txt')
    await dialog.getByRole('button', { name: 'Link deaktivieren' }).click()
    await expect(dialog).toContainText('Kein öffentlicher Link aktiv.')
    expect((await anonymous.get(address)).status()).toBe(404)
    await anonymous.dispose()
  })

  /** Prüft die schmale Ansicht samt Aktionen ohne horizontales Scrollen und das reine Leserecht. */
  test('Schmale Ansicht und reines Leserecht', async ({ page }) => {
    await openFiles(page)
    await group(page, 'Organisationsteam für das Sommerfest')
    const parent = await folder(page, 'Ein sehr langer Ordnername für die Unterlagen des Sommerfestes')
    await upload(page, 'eine-sehr-lange-datei-ohne-leerzeichen-im-namen-2026.txt', parent)
    await page.setViewportSize({ width: 320, height: 640 })
    await page.goto(`/?bereich=dateien&ordner=${parent}`)
    await page.getByRole('button', { name: /^Aktionen für/ }).click()
    await expect(page.getByRole('button', { name: 'Zugriff verwalten' })).toBeInViewport()
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
    await page.getByRole('button', { name: 'Zugriff verwalten' }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    expect(await page.getByRole('dialog').evaluate((element) => element.scrollWidth <= element.clientWidth)).toBeTruthy()

    await page.route('**/api/auth/session', async (route) => {
      const response = await route.fetch()
      const session = await response.json() as { permissions: string[] }
      await route.fulfill({ response, json: { ...session, permissions: session.permissions.filter((item) => item !== 'files.write') } })
    })
    await page.reload()
    await page.getByRole('button', { name: /^Aktionen für/ }).click()
    await expect(page.locator('.files-menu').getByRole('link', { name: 'Herunterladen' })).toBeVisible()
    await expect(page.locator('.files-menu').getByRole('button')).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Ordner anlegen' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Dateien hochladen' })).toHaveCount(0)
  })

  /** Prüft die Mitgliederansicht mit Gruppenrechten, verborgenen Ordnern, Suche, Zurück und entzogenem Zugriff. */
  test('Mitglieder sehen und öffnen nur Dateien ihrer Gruppen', async ({ page, browser }) => {
    await openFiles(page)
    const board = await group(page, 'Vorstand', true)
    const secret = await folder(page, 'Interner Bereich')
    const plans = await folder(page, 'Pläne', secret)
    await upload(page, 'training.txt', plans)
    const image = await upload(page, 'aushang.png', plans, 'image/png')
    await upload(page, 'geheim.txt', secret)
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      const app = member.page
      await app.setViewportSize({ width: 320, height: 640 })
      await app.getByRole('button', { name: 'Austausch', exact: true }).click()
      await app.getByRole('navigation', { name: 'Austausch' }).getByRole('button', { name: 'Dateien' }).click()
      const files = app.getByRole('region', { name: 'Dateien des Vereins' })
      await expect(files).toContainText('Für Sie sind derzeit keine Dateien freigegeben.')
      expect((await page.request.put(`/api/files/folders/${plans}/shares`, { data: { groupIds: [board] } })).ok()).toBeTruthy()
      await app.reload()
      await files.getByRole('button', { name: 'Pläne' }).click()
      await expect(app.getByRole('heading', { name: 'Pläne', level: 1 })).toBeVisible()
      await expect(files.getByRole('listitem')).toHaveCount(2)
      expect(await app.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
      const download = app.waitForEvent('download')
      await files.getByRole('button', { name: 'training.txt herunterladen' }).click()
      expect((await download).suggestedFilename()).toBe('training.txt')
      const popup = app.waitForEvent('popup')
      await files.getByRole('button', { name: /^aushang\.png \d/ }).click()
      await (await popup).waitForURL(/view=true/)
      await (await popup).close()

      await app.goBack()
      await expect(files.getByRole('button', { name: 'Pläne' })).toBeVisible()
      await expect(files).not.toContainText('Interner Bereich')
      await files.getByLabel('Dateien durchsuchen').fill('.txt')
      await files.getByRole('button', { name: 'Suchen' }).click()
      await expect(files.getByRole('listitem')).toHaveCount(1)
      expect((await page.request.put(`/api/files/folders/${plans}/shares`, { data: { groupIds: [] } })).ok()).toBeTruthy()
      await files.getByRole('button', { name: 'training.txt herunterladen' }).click()
      await expect(files.getByRole('alert')).toContainText('„training.txt“ ist nicht mehr verfügbar.')
      await expect(files.getByRole('listitem')).toHaveCount(1)
      expect((await app.request.get(`/api/member-access/files/${image.fileEntryId}/download`)).status()).toBe(404)
      expect((await app.request.post('/api/files/folders', { data: { name: 'Versuch' } })).status()).toBe(401)
    } finally {
      await member.context.close()
    }
  })

  /** Verweigert Konten ohne Dateirechte sowohl den Menüeintrag als auch die API. */
  test('Konto ohne Dateirecht hat keinen Zugriff', async ({ page }) => {
    await page.goto('/')
    await page.getByLabel('E-Mail-Adresse').fill('reader@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' }).waitFor()
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const appModule = nav.getByRole('button', { name: 'Mitglieder App', exact: true })
    await expect(appModule).toBeVisible()
    if (await appModule.getAttribute('aria-expanded') !== 'true') await appModule.click()
    await expect(nav.getByRole('button', { name: 'Dateiverwaltung', exact: true })).toHaveCount(0)
    expect((await page.request.get('/api/files')).status()).toBe(403)
  })
})
