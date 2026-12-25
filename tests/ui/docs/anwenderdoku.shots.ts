import { expect, test, type Page } from '@playwright/test'
import path from 'node:path'

/**
 * Erzeugt die Screenshots der Anwenderdokumentation gegen den laufenden Entwicklungs-Stack
 * mit einer Kopie der Beispieldatenbank fc-musterstadt.db. Es werden nur Ansichten geöffnet;
 * Formulare werden nicht gespeichert.
 */
const docsRoot = path.resolve(process.cwd(), '../../docs')
const adminEmail = 'admin@example.invalid'
const adminPassword = 'TestPassword123!'
const memberEmail = 'anna.becker@fc-musterstadt.example'
const memberPassword = 'Musterstadt2026!'

/** Speichert einen Screenshot der aktuellen Ansicht in die Anwenderdokumentation. */
async function shot(page: Page, relativePath: string) {
  await page.waitForTimeout(800)
  await page.waitForLoadState('networkidle').catch(() => {})
  await page.screenshot({ path: path.join(docsRoot, relativePath), animations: 'disabled' })
}

/** Meldet ein Administrationskonto über die Anmeldeseite an. */
async function loginAdmin(page: Page) {
  await page.goto('/', { waitUntil: 'networkidle' })
  await page.getByLabel('E-Mail-Adresse').fill(adminEmail)
  await page.getByLabel('Passwort', { exact: true }).fill(adminPassword)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.waitForURL('/?*', { timeout: 15_000 }).catch(() => {})
  await page.waitForTimeout(1800)
}

/** Wechselt in der Vereinsverwaltung zu einem Bereich und wartet auf die geladenen Daten. */
async function openAdmin(page: Page, route: string) {
  await page.goto(route, { waitUntil: 'networkidle' })
  await page.waitForTimeout(1200)
}

/** Öffnet einen Menüpunkt der Administration über die Seitenleiste. */
async function openAdminSection(page: Page, label: string) {
  await openAdmin(page, '/?bereich=administration')
  const nav = page.locator('#administration-subnav')
  if ((await nav.count()) === 0) {
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
  }
  await page.locator('#administration-subnav').getByRole('button', { name: label, exact: true }).click()
  await page.waitForTimeout(1000)
}

/** Meldet die Mitglieder-App mit einem Mitgliedszugang an. */
async function loginMember(page: Page) {
  await page.goto('/?mitgliederbereich=1', { waitUntil: 'networkidle' })
  await page.locator('input[type=email]').fill(memberEmail)
  await page.locator('input[type=password]').fill(memberPassword)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.waitForTimeout(2500)
}

test.describe('Allgemeine Ansichten', () => {
  test('Anmeldeseiten', async ({ page }) => {
    await page.goto('/', { waitUntil: 'networkidle' })
    await shot(page, 'bilder/anmeldung-01-verwaltung.png')
    await page.goto('/?mitgliederbereich=1', { waitUntil: 'networkidle' })
    await shot(page, 'bilder/anmeldung-02-mitglieder-app.png')
  })
})

test.describe('E1 Vereinsbetrieb und Administration', () => {
  test('Dashboard und Administrationsseiten', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/dashboard-01-uebersicht.png')
    await page.getByRole('button', { name: 'Dashboard anpassen', exact: true }).click()
    await page.waitForTimeout(600)
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/dashboard-02-anpassen.png')
    await page.keyboard.press('Escape')
    await page.getByRole('button', { name: 'Abbrechen', exact: true }).click({ timeout: 1500 }).catch(() => {})

    await openAdminSection(page, 'Administrierende')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-01-administrierende.png')

    await openAdminSection(page, 'Rollen')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-02-rollen.png')
    await page.getByRole('button', { name: 'Rolle anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-03-rolle-anlegen.png')
    await page.keyboard.press('Escape')

    await page.goto('/?bereich=administration', { waitUntil: 'networkidle' })
    await page.waitForTimeout(1000)
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-04-vereinsdaten.png')

    await openAdminSection(page, 'Gruppen')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-05-gruppen.png')
    await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-06-gruppe-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdminSection(page, 'Individuelle Felder')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-07-individuelle-felder.png')
    await page.getByRole('button', { name: 'Feld anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-08-feld-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdminSection(page, 'Änderungsprotokoll')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-09-aenderungsprotokoll.png')
    await openAdminSection(page, 'Anmeldeprotokoll')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-10-anmeldeprotokoll.png')
    await openAdminSection(page, 'Benachrichtigungen')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-11-benachrichtigungen.png')
    await openAdminSection(page, 'Papierkorb')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-12-papierkorb.png')
    await openAdminSection(page, 'Datenqualität')
    await shot(page, 'user-docs/E1-vereinsbetrieb-und-administration/bilder/verwaltung-13-datenqualitaet.png')
  })
})

test.describe('E2 Mitglieder und Mitgliedschaften', () => {
  test('Mitglieder, Aufnahmen, Import und Stammdaten', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=mitglieder')
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-01-liste.png')
    await page.getByRole('button', { name: 'Mitglied anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-02-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=mitglieder')
    await page.locator('tbody tr').first().locator('td').last().locator('button, a').first().click()
    await page.waitForTimeout(1200)
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-03-profil.png')

    await openAdmin(page, '/?bereich=mitglieder&mitgliederabschnitt=exits')
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-04-austritte.png')
    await openAdmin(page, '/?bereich=mitglieder&mitgliederabschnitt=admissions')
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-05-aufnahmen.png')
    await openAdmin(page, '/?bereich=mitglieder&mitgliederabschnitt=import')
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-06-import.png')
    await openAdmin(page, '/?bereich=mitglieder&mitgliederabschnitt=emailLogs')
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-07-email-logs.png')
    await openAdmin(page, '/?bereich=gruppen')
    await shot(page, 'user-docs/E2-mitglieder-und-mitgliedschaften/bilder/mitglieder-08-gruppen.png')
  })
})

test.describe('E3 Adressen und Kommunikation', () => {
  test('Adressen, Vorlagen, Kampagnen, Automatisierungen', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=adressen')
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-01-adressen.png')
    await page.getByRole('button', { name: 'Kontakt anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-02-kontakt-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=kommunikation&abschnitt=templates')
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-03-vorlagen.png')
    await page.getByRole('button', { name: 'Vorlage anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-04-vorlage-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=kommunikation&abschnitt=campaigns')
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-05-serienbriefe.png')
    await page.getByRole('button', { name: 'Kampagne anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-06-kampagne-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=kommunikation&abschnitt=automations')
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-07-automatisierungen.png')
    await page.getByRole('button', { name: 'Regel anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-08-regel-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=kommunikation&abschnitt=emailLogs')
    await shot(page, 'user-docs/E3-adressen-und-kommunikation/bilder/kommunikation-09-email-logs.png')
  })
})

test.describe('E4 Buchhaltung und Finanzen', () => {
  test('Beitragsgruppen und Beitragslauf', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=beitraege')
    await shot(page, 'user-docs/E4-buchhaltung-und-finanzen/bilder/finanzen-01-beitragsgruppen.png')
    await page.getByRole('button', { name: 'Beitragsgruppe anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E4-buchhaltung-und-finanzen/bilder/finanzen-02-beitragsgruppe-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=sepa-laeufe')
    await shot(page, 'user-docs/E4-buchhaltung-und-finanzen/bilder/finanzen-03-beitragslauf.png')
  })
})

test.describe('E5 Termine, Sitzungen und Abstimmungen', () => {
  test('Termine, Sitzungen, Abstimmungen und Videomeeting', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=termine')
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/termine-01-liste.png')
    await page.getByRole('button', { name: 'Termin anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/termine-02-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=termine')
    await page.getByRole('button', { name: 'Teilnahmen', exact: true }).first().click()
    await page.waitForTimeout(700)
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/termine-03-teilnahmen.png')
    await page.keyboard.press('Escape')
    await openAdmin(page, '/?bereich=termine')
    await page.getByRole('button', { name: 'Einladen', exact: true }).first().click()
    await page.waitForTimeout(900)
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/termine-04-einladen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=sitzungen')
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/sitzungen-01-liste.png')
    await page.getByRole('button', { name: 'Sitzung anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/sitzungen-02-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=abstimmungen')
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/abstimmungen-01-liste.png')
    await page.getByRole('button', { name: 'Abstimmung anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/abstimmungen-02-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=videomeeting')
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/videomeeting-01.png')
    await openAdmin(page, '/?bereich=termin-email-logs')
    await shot(page, 'user-docs/E5-termine-sitzungen-und-abstimmungen/bilder/termine-05-email-logs.png')
  })
})

test.describe('E6 Aufgaben und Chat', () => {
  test('Aufgaben und Chatverwaltung', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=aufgaben')
    await shot(page, 'user-docs/E6-aufgaben-und-chat/bilder/aufgaben-01-liste.png')
    await page.getByRole('button', { name: 'Aufgabe anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E6-aufgaben-und-chat/bilder/aufgaben-02-anlegen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=chat')
    await shot(page, 'user-docs/E6-aufgaben-und-chat/bilder/chat-01-verwaltung.png')
    await page.getByRole('button', { name: 'Gruppenchat anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E6-aufgaben-und-chat/bilder/chat-02-gruppenchat-anlegen.png')
    await page.keyboard.press('Escape')
    await openAdmin(page, '/?bereich=chat')
    await page.getByRole('button', { name: 'Bearbeiten', exact: true }).first().click()
    await page.waitForTimeout(700)
    await shot(page, 'user-docs/E6-aufgaben-und-chat/bilder/chat-03-raum-bearbeiten.png')
  })
})

test.describe('E8 Dateien und Mitglieder-App', () => {
  test('Dateiverwaltung in der Vereinsverwaltung', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=dateien')
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/dateien-01-verwaltung.png')
    await page.getByRole('button', { name: 'Ordner anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/dateien-02-ordner-anlegen.png')
    await page.keyboard.press('Escape')
    await openAdmin(page, '/?bereich=dateien')
    await page.getByRole('button', { name: 'Dateien hochladen', exact: true }).first().click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/dateien-03-hochladen.png')
    await page.keyboard.press('Escape')
  })

  test('Mitglieder-App', async ({ page }) => {
    await loginMember(page)
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-01-start.png')
    const nav = (pattern: RegExp) => page.locator('nav.member-app__nav').getByRole('button', { name: pattern }).first()
    const back = async () => {
      const button = page.getByRole('button', { name: 'Zurück', exact: true })
      if ((await button.count()) > 0) {
        await button.first().click({ timeout: 3000 }).catch(() => {})
        await page.waitForTimeout(600)
      }
    }

    await nav(/^Termine/).click()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-02-termine.png')
    await page.locator('nav.member-app__subnav').getByRole('button', { name: 'Kurse', exact: true }).click()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-03-kurse.png')

    await nav(/^Beiträge/).click()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-04-beitraege.png')

    await nav(/^Austausch/).click()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-05-chat.png')
    for (const [tab, name] of [['Forum', '06-forum'], ['Abstimmungen', '07-abstimmungen'], ['Dateien', '08-dateien']]) {
      await page.locator('nav.member-app__subnav').getByRole('button', { name: tab, exact: true }).click()
      await shot(page, `user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-${name}.png`)
    }

    await nav(/^Profil/).click()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-09-profil.png')
    for (const [label, name] of [['Kontaktdaten', '10-kontaktdaten'], ['Anträge', '11-antraege'], ['Mitgliederliste', '13-mitgliederliste'], ['Benachrichtigungen', '14-benachrichtigungen']]) {
      await page.locator('.member-row').filter({ hasText: label }).first().click()
      await shot(page, `user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-${name}.png`)
      if (label === 'Anträge') {
        await page.getByRole('button', { name: 'Neuer Antrag' }).click()
        await page.waitForTimeout(600)
        await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-12-neuer-antrag.png')
        await page.locator('dialog[open]').getByRole('button').first().click({ timeout: 3000 }).catch(() => page.keyboard.press('Escape'))
        await page.waitForTimeout(500)
      }
      await back()
    }
    await expect(page.locator('nav.member-app__nav')).toBeVisible()
  })
})

test.describe('E9 Online-Aufnahme', () => {
  test('Aufnahmeformular und öffentliche Seite', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=online-aufnahme&abschnitt=admissionForm')
    await shot(page, 'user-docs/E9-online-aufnahme/bilder/aufnahme-01-formular.png')
    await page.getByRole('button', { name: 'Aufnahmeformular anlegen', exact: true }).click()
    await page.waitForTimeout(500)
    await shot(page, 'user-docs/E9-online-aufnahme/bilder/aufnahme-02-anlegen.png')
    await page.keyboard.press('Escape')
    await openAdmin(page, '/?bereich=online-aufnahme&abschnitt=admissionForm')
    const values = await page.locator('input,textarea').evaluateAll((elements) => elements.map((element) => (element as HTMLInputElement).value))
    const link = values.find((value) => value.includes('?aufnahme='))
    expect(link).toBeTruthy()
    await page.goto(link!, { waitUntil: 'networkidle' })
    await page.waitForTimeout(1200)
    await shot(page, 'user-docs/E9-online-aufnahme/bilder/aufnahme-03-oeffentlich.png')
    await openAdmin(page, '/?bereich=online-aufnahme&abschnitt=emailLogs')
    await shot(page, 'user-docs/E9-online-aufnahme/bilder/aufnahme-04-email-logs.png')
  })
})

test.describe('E13 Kursverwaltung', () => {
  test('Kursprogramm, Teilnehmer, Läufe und öffentliche Ansicht', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=kurse&kursabschnitt=program')
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-01-programm.png')
    await page.getByRole('button', { name: 'Kurs anlegen', exact: true }).click()
    await page.waitForTimeout(600)
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-02-anlegen.png')
    await page.getByRole('button', { name: 'Abbrechen', exact: true }).click({ timeout: 2000 }).catch(() => page.keyboard.press('Escape'))
    await page.waitForTimeout(400)

    await openAdmin(page, '/?bereich=kurse&kursabschnitt=program')
    await page.getByRole('button', { name: 'Anmeldungen', exact: true }).first().click()
    await page.waitForTimeout(800)
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-03-anmeldungen.png')
    await page.keyboard.press('Escape')

    await openAdmin(page, '/?bereich=kurse&kursabschnitt=participants')
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-04-teilnehmer.png')
    await openAdmin(page, '/?bereich=kurse&kursabschnitt=runs')
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-05-kurslaeufe.png')
    await openAdmin(page, '/?bereich=kurse&kursabschnitt=emailLogs')
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-06-email-logs.png')

    await openAdmin(page, '/?bereich=kurse&kursabschnitt=program')
    const inputs = await page.locator('input').evaluateAll((elements) => elements.map((element) => (element as HTMLInputElement).value))
    const publicLink = inputs.find((value) => value.includes('kurse='))
    expect(publicLink).toBeTruthy()
    await page.goto(publicLink!)
    await page.waitForTimeout(1500)
    await shot(page, 'user-docs/E13-kursverwaltung/bilder/kurse-07-oeffentlich.png')
  })
})

test.describe('E14 Verbände', () => {
  test('BLSV-Zuordnung und Mitgliederstatistiken', async ({ page }) => {
    await loginAdmin(page)
    await openAdmin(page, '/?bereich=verbaende')
    await shot(page, 'user-docs/E14-verbaende/bilder/verbaende-01-blsv-zuordnung.png')
    const subnav = page.locator('.admin-subnav').filter({ hasText: 'BLSV' })
    await subnav.getByRole('button', { name: 'Export', exact: true }).click()
    await page.waitForTimeout(900)
    await shot(page, 'user-docs/E14-verbaende/bilder/verbaende-02-blsv-export.png')

    await openAdmin(page, '/?bereich=mitgliederstatistiken')
    await shot(page, 'user-docs/E14-verbaende/bilder/verbaende-03-mitgliederstatistiken.png')
    await page.getByRole('button', { name: 'Anzeigen', exact: true }).first().click()
    await page.waitForTimeout(900)
    await shot(page, 'user-docs/E14-verbaende/bilder/verbaende-04-statistik-anzeigen.png')
  })
})
