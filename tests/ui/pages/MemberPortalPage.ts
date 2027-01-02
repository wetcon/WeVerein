import type { Browser, BrowserContext, BrowserContextOptions, Page } from '@playwright/test'
import { expect } from '@playwright/test'

const memberIds: Record<string, string> = {
  'ada@example.invalid': '10000000-0000-0000-0000-000000000003',
  'grace@example.invalid': '10000000-0000-0000-0000-000000000009',
}

const password = 'TestPassword123!'

/** Lädt ein Mitglied über einen Einladungslink ein und öffnet dessen persönlichen Bereich in einem eigenen Browserkontext. */
export async function openMemberPortal(
  browser: Browser,
  adminPage: Page,
  email: string,
  section?: 'Termine' | 'Beiträge' | 'Profil',
  prepareContext?: (context: BrowserContext) => Promise<void>,
  contextOptions?: BrowserContextOptions,
): Promise<{ page: Page; context: BrowserContext }> {
  const memberId = memberIds[email]
  if (!memberId) throw new Error(`Unbekanntes UI-Testmitglied: ${email}`)
  const invite = await adminPage.request.post(`/api/member-access/members/${memberId}/invite`)
  expect(invite.ok(), 'Einladung konnte nicht versendet werden').toBeTruthy()
  const invitationResponse = await adminPage.request.get(`/api/testdata/member-invitation?email=${encodeURIComponent(email)}`)
  expect(invitationResponse.ok(), 'Einladungstoken fehlt').toBeTruthy()
  const invitation = await invitationResponse.json() as { token: string }
  const context = await browser.newContext(contextOptions)
  if (prepareContext) await prepareContext(context)
  const page = await context.newPage()
  await page.goto(new URL(`/#mitgliedseinladung=${invitation.token}`, adminPage.url()).toString())
  await page.getByLabel('Passwort', { exact: true }).fill(password)
  await page.getByLabel('Passwort bestätigen').fill(password)
  await page.getByRole('button', { name: 'Zugang aktivieren' }).click()
  await expect(page.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByRole('region', { name: 'Nächster Termin' })).toBeVisible()
  if (section) await page.getByRole('button', { name: section, exact: true }).click()
  return { page, context }
}

/** Wählt im geöffneten Mitgliederkalender den Tag des angegebenen Zeitpunkts. */
export async function selectMemberCalendarDay(page: Page, instant: Date) {
  await page.clock.setFixedTime(instant)
  await page.getByRole('region', { name: 'Terminkalender' }).getByRole('button', { name: 'Heute', exact: true }).click()
}

/** Stellt über den zweistufigen Dialog einen Antrag aus der geöffneten Antragsliste; Auslagenersatz erhält Betrag und PDF-Beleg. */
export async function submitMemberRequest(
  page: Page,
  label: string,
  note: string,
  mobile?: string,
  expense?: { amount: string; receiptName?: string },
) {
  await page.getByRole('button', { name: 'Neuer Antrag' }).click()
  const sheet = page.getByRole('dialog', { name: 'Neuer Antrag' })
  await sheet.getByRole('radio', { name: label }).check()
  await sheet.getByRole('button', { name: 'Weiter' }).click()
  if (mobile) await sheet.getByLabel('Neue Mobilnummer').fill(mobile)
  await sheet.getByLabel('Anliegen').fill(note)
  if (label === 'Auslagenersatz') {
    await sheet.getByLabel('Betrag in Euro *').fill(expense?.amount ?? '45,50')
    await sheet.getByLabel('Belege auswählen').setInputFiles({
      name: expense?.receiptName ?? 'beleg.pdf',
      mimeType: 'application/pdf',
      buffer: Buffer.from('%PDF-1.7 Testbeleg'),
    })
  }
  await sheet.getByRole('button', { name: 'Antrag einreichen' }).click()
  await expect(sheet).toBeHidden()
}
