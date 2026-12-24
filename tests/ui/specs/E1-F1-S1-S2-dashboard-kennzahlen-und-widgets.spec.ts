// Story: E1 Vereinsbetrieb und Administration/F1 Vereinsübersicht/S1 Übersicht und Kennzahlen.md
// Story: E1 Vereinsbetrieb und Administration/F1 Vereinsübersicht/S2 Aktualität und persönliche Widgets.md
// Deckt ab: Dashboard als Startseite, Kennzahlen, persönliche Widget-Auswahl und Wiederherstellung nach erneutem Anmelden.
import { expect, test } from '../fixtures/test'

test.describe('Dashboard', () => {
  test('Dashboard-Kennzahlen und gespeicherte Widgets nach erneutem Anmelden prüfen', async ({ page }) => {
    await page.goto('/')
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await expect(page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' })).toBeVisible()
    await expect(page.getByText(/Datenstand:/)).toBeVisible()
    await expect(page.locator('.dt-stat').filter({ has: page.locator('.dt-stat__label', { hasText: /^Mitglieder$/ }) })).toContainText('2')
    await expect(page.locator('.dt-stat').filter({ has: page.locator('.dt-stat__label', { hasText: /^Neueintritte$/ }) })).toBeVisible()
    await expect(page.locator('.dt-stat').filter({ has: page.locator('.dt-stat__label', { hasText: /^Austritte$/ }) })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Mitgliederentwicklung' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Abteilungen' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Aktuelle Änderungen' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Handlungsbedarf' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Überfällige Aufgaben' })).toHaveCount(0)

    const createdTask = await page.request.post('/api/tasks', {
      data: { title: 'Überfällige Aufgabe', status: 'Open', dueAt: '2020-01-01' },
    })
    expect(createdTask.ok()).toBeTruthy()
    const eventStart = new Date(Date.now() + 2 * 24 * 60 * 60 * 1000)
    const createdEvent = await page.request.post('/api/events', {
      data: {
        title: 'Sommerfest',
        startsAt: eventStart.toISOString(),
        endsAt: new Date(eventStart.getTime() + 2 * 60 * 60 * 1000).toISOString(),
      },
    })
    expect(createdEvent.ok()).toBeTruthy()
    await page.getByRole('button', { name: 'Aktualisieren' }).click()
    await expect(page.getByRole('button', { name: 'Aktualisieren' })).toBeEnabled()

    await page.getByRole('button', { name: 'Dashboard anpassen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('checkbox', { name: 'Überfällige Aufgaben' }).check()
    await dialog.getByRole('checkbox', { name: 'Anstehende Termine' }).check()
    await dialog.getByRole('checkbox', { name: 'Abteilungen' }).uncheck()
    await dialog.getByRole('button', { name: 'Speichern', exact: true }).click()
    await expect(dialog).toBeHidden()
    const taskCard = page.locator('.dashboard-agenda-card').filter({
      has: page.getByRole('heading', { name: 'Überfällige Aufgaben' }),
    })
    const eventCard = page.locator('.dashboard-agenda-card').filter({
      has: page.getByRole('heading', { name: 'Anstehende Termine' }),
    })
    await expect(taskCard).toContainText('Überfällige Aufgabe')
    await expect(taskCard).toContainText('01.01.2020')
    await expect(eventCard).toContainText('Sommerfest')
    await expect(page.getByRole('button', { name: 'Aufgaben öffnen' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Termine öffnen' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Abteilungen' })).toHaveCount(0)

    await taskCard.getByRole('button', { name: /Überfällige Aufgabe/ }).click()
    await expect(page.getByRole('heading', { name: 'Aufgaben.' })).toBeVisible()
    await expect(page.getByRole('dialog').getByRole('heading', { name: /Überfällige Aufgabe/ })).toBeVisible()
    expect(page.url()).toContain('bereich=aufgaben')
    expect(page.url()).toContain('aufgabe=')
    await page.goBack()
    await expect(page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' })).toBeVisible()
    await expect(page.locator('.dashboard-agenda-card').filter({
      has: page.getByRole('heading', { name: 'Anstehende Termine' }),
    })).toContainText('Sommerfest')

    await page.locator('.dashboard-agenda-card').filter({
      has: page.getByRole('heading', { name: 'Anstehende Termine' }),
    }).getByRole('button', { name: /Sommerfest/ }).click()
    await expect(page.getByRole('heading', { name: 'Termine.' })).toBeVisible()
    const eventDialog = page.getByRole('dialog')
    await expect(eventDialog.getByRole('heading', { name: /Termin bearbeiten/ })).toBeVisible()
    await expect(eventDialog.getByLabel('Titel')).toHaveValue('Sommerfest')
    expect(page.url()).toContain('bereich=termine')
    expect(page.url()).toContain('termin=')
    await eventDialog.getByRole('button', { name: 'Abbrechen' }).click()
    await page.goBack()
    await expect(page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' })).toBeVisible()

    await page.getByRole('button', { name: 'Abmelden' }).click()
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await expect(page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' })).toBeVisible()
    const persistedTaskCard = page.locator('.dashboard-agenda-card').filter({
      has: page.getByRole('heading', { name: 'Überfällige Aufgaben' }),
    })
    const persistedEventCard = page.locator('.dashboard-agenda-card').filter({
      has: page.getByRole('heading', { name: 'Anstehende Termine' }),
    })
    await expect(persistedTaskCard).toContainText('Überfällige Aufgabe')
    await expect(persistedEventCard).toContainText('Sommerfest')
    await expect(page.getByRole('heading', { name: 'Abteilungen' })).toHaveCount(0)

    await page.getByRole('button', { name: 'Dashboard anpassen' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Standard wiederherstellen' }).click()
    await expect(page.getByRole('dialog')).toBeHidden()
    await expect(page.getByRole('heading', { name: 'Abteilungen' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Überfällige Aufgaben' })).toHaveCount(0)
    await expect(page.getByRole('heading', { name: 'Anstehende Termine' })).toHaveCount(0)
  })

  test('Dashboard blendet Aktionen und Aufgaben für nicht berechtigte Konten aus', async ({ page }) => {
    await page.goto('/')
    await page.getByLabel('E-Mail-Adresse').fill('reader@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await expect(page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Mitglied anlegen' })).toHaveCount(0)
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const meetings = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await meetings.getAttribute('aria-expanded') !== 'true') await meetings.click()
    await expect(nav.getByRole('button', { name: 'Aufgaben', exact: true })).toHaveCount(0)
    await expect(page.getByRole('heading', { name: 'Mitgliederentwicklung' })).toBeVisible()
  })
})
