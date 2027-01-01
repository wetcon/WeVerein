// Story: E13 Kursverwaltung / Kursprogramm, öffentliche Buchung, Mitglieder-App und Kursläufe
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal, selectMemberCalendarDay } from '../pages/MemberPortalPage'

const organizationId = '10000000-0000-0000-0000-000000000001'

/** Legt einen veröffentlichten Kurs über die API an und liefert die Kennung. */
async function createPublishedCourse(request: import('@playwright/test').APIRequestContext,
  title: string, maxParticipants = 1) {
  const start = new Date(Date.now() + 10 * 86_400_000)
  const response = await request.post('/api/courses', {
    data: {
      title, description: 'Beschreibung für den Kurs', category: 'Sport', memberPrice: 25, externalPrice: 40,
      currency: 'EUR', minParticipants: 1, maxParticipants, registrationDeadline: new Date(Date.now() + 5 * 86_400_000).toISOString(),
      cancellationFee: 5, requiresParticipationProof: true, isPublished: true,
      sessions: [{ title: 'Einheit 1', startsAt: start.toISOString(), endsAt: new Date(start.getTime() + 3_600_000).toISOString() }],
      leaderAdministratorIds: [], formFields: [{ key: 'q1', label: 'T-Shirt-Größe', type: 'Text', required: false }],
    },
  })
  expect(response.ok()).toBeTruthy()
  const body = await response.json() as { courseId: string }
  return body.courseId
}

test.describe('Kursverwaltung', () => {
  test('Kurs anlegen, veröffentlichen, öffentlich buchen und Email Logs prüfen', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.goto(new URL('/?bereich=kurse&kursabschnitt=program', page.url()).toString())
    await expect(page.getByRole('heading', { name: 'Kursprogramm.' })).toBeVisible()
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    await expect(nav.getByRole('button', { name: 'Kurse', exact: true })).toBeVisible()

    await page.getByRole('button', { name: 'Kurs anlegen', exact: true }).first().click()
    const editor = page.getByRole('region', { name: 'Kurs bearbeiten' })
    await editor.getByLabel('Titel *').fill('Sommerkurs')
    await editor.getByLabel('Kategorie').fill('Sport')
    await editor.getByLabel('Kursleitung', { exact: true }).fill('Trainerteam Nord')
    const startInput = editor.getByLabel('Beginn', { exact: true })
    const endInput = editor.getByLabel('Ende', { exact: true })
    await endInput.fill('')
    await startInput.fill('2030-06-01T10:00')
    await expect(endInput).toHaveValue('2030-06-01T11:00')
    await startInput.fill('2030-05-31T22:30')
    await expect(endInput).toHaveValue('2030-05-31T23:30')
    await endInput.fill('2030-06-01T12:30')
    await startInput.fill('2030-06-01T11:30')
    await expect(endInput).toHaveValue('2030-06-01T12:30')
    await editor.getByRole('button', { name: 'Frage hinzufügen' }).click()
    await editor.getByLabel('Bezeichnung').fill('T-Shirt-Größe')
    await editor.getByLabel('Kurs veröffentlichen').check()
    await editor.getByRole('button', { name: 'Kurs anlegen', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Kurs wurde angelegt.' })).toBeVisible()
    const row = page.getByRole('row', { name: /Sommerkurs/ })
    await expect(row).toContainText('Veröffentlicht')
    await expect(row).toContainText('Leitung: Trainerteam Nord')
    await expect(row).toContainText(/60,00/)
    await expect(row).toContainText(/80,00/)

    const embed = page.locator('.course-embed')
    const baseEmbed = await embed.getByLabel('iframe-Einbettungscode').inputValue()
    expect(baseEmbed).toContain(`?kurse=${organizationId}`)
    await embed.getByRole('combobox', { name: 'Filter der Einbettung', exact: true }).selectOption('category')
    await embed.getByRole('combobox', { name: 'Kategorie', exact: true }).selectOption('Sport')
    expect(await embed.getByLabel('iframe-Einbettungscode').inputValue()).toContain('kategorie=Sport')
    await embed.getByRole('combobox', { name: 'Filter der Einbettung', exact: true }).selectOption('course')
    const courseOption = await embed.getByRole('combobox', { name: 'Kurs', exact: true }).locator('option').nth(1).getAttribute('value')
    await embed.getByRole('combobox', { name: 'Kurs', exact: true }).selectOption(courseOption!)
    expect(await embed.getByLabel('iframe-Einbettungscode').inputValue()).toContain('kurs=')

    await row.getByRole('button', { name: 'Anmeldungen' }).click()
    await expect(page.getByRole('region', { name: 'Anmeldungen für Sommerkurs' })).toBeVisible()

    const publicPage = await browser.newPage()
    try {
      await publicPage.goto(new URL(`/?kurse=${organizationId}`, page.url()).toString())
      await expect(publicPage.getByRole('heading', { name: 'Sommerkurs' })).toBeVisible()
      const course = publicPage.locator('.public-course').filter({ hasText: 'Sommerkurs' })
      const sessionTable = course.getByRole('table')
      await expect(sessionTable.getByRole('columnheader')).toHaveText(['Termin', 'Beginn', 'Ende'])
      await expect(sessionTable.locator('tbody tr')).toHaveCount(1)
      await expect(course).toContainText('Mitgliederpreis')
      await expect(course).toContainText('Externenpreis')
      await expect(course).toContainText(/60,00/)
      await expect(course).toContainText(/80,00/)
      await expect(course).toContainText('Mitglieder-App')
      await course.getByRole('button', { name: 'Anmelden' }).click()
      await course.getByLabel('Vorname *').fill('Eva')
      await course.getByLabel('Nachname *').fill('Extern')
      await course.getByLabel('E-Mail-Adresse *').fill('eva@example.invalid')
      await course.getByLabel('IBAN *').fill('DE89370400440532013000')
      await course.getByLabel('Kontoinhaber *').fill('Eva Extern')
      await course.getByLabel('T-Shirt-Größe').fill('M')
      await course.getByLabel(/SEPA-Lastschriftmandat/).check()
      await course.getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(publicPage.getByRole('status').filter({ hasText: 'Bitte bestätigen Sie Ihre Anmeldung' })).toBeVisible()
    } finally {
      await publicPage.close()
    }

    const enrollmentPanel = page.getByRole('region', { name: 'Anmeldungen für Sommerkurs' })
    await enrollmentPanel.getByRole('button', { name: 'Neu laden' }).click()
    const enrollmentRow = enrollmentPanel.getByRole('row', { name: /Eva Extern/ })
    await expect(enrollmentRow).toContainText('eva@example.invalid')
    await expect(enrollmentRow).toContainText('E-Mail-Bestätigung offen')

    await page.goto(new URL('/?bereich=kurse&kursabschnitt=emailLogs', page.url()).toString())
    await expect(page.getByRole('heading', { name: 'Email Logs.' })).toBeVisible()
    const logRow = page.getByRole('row', { name: /eva@example.invalid/ })
    await expect(logRow).toContainText('Bitte bestätigen Sie Ihre Kursanmeldung')
    await logRow.getByRole('button', { name: 'Details' }).click()
    await expect(page.getByRole('dialog')).toContainText('kursbestaetigung=')
  })

  test('Terminwiederholung erzeugt bearbeitbare Termine und speichert die Terminliste', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.goto(new URL('/?bereich=kurse&kursabschnitt=program', page.url()).toString())
    await page.getByRole('button', { name: 'Kurs anlegen', exact: true }).first().click()
    const editor = page.getByRole('region', { name: 'Kurs bearbeiten' })
    const sessionRows = editor.locator('.course-session-row')
    await editor.getByLabel('Titel *').fill('Wiederholungskurs')
    await editor.getByLabel('Termin 1 Titel').fill('Einheit')
    await expect(editor.getByLabel('Ende', { exact: true })).not.toHaveValue('')
    await editor.getByLabel('Beginn', { exact: true }).fill('2030-01-31T10:00')
    await expect(editor.getByLabel('Ende', { exact: true })).toHaveValue('2030-01-31T11:00')
    await editor.getByLabel('Ende', { exact: true }).fill('2030-01-31T12:00')
    const repeatInput = editor.getByLabel('Anzahl der Terminwiederholungen')
    await repeatInput.fill('-1')
    await expect(editor.getByRole('alert')).toContainText('ganze Zahl von 0 bis 100')
    await expect(sessionRows).toHaveCount(1)
    await repeatInput.fill('101')
    await expect(editor.getByRole('alert')).toContainText('ganze Zahl von 0 bis 100')
    await repeatInput.fill('1.5')
    await expect(editor.getByRole('alert')).toContainText('ganze Zahl von 0 bis 100')
    await expect(sessionRows).toHaveCount(1)
    await repeatInput.fill('0')
    await expect(editor.getByRole('alert')).toHaveCount(0)
    await expect(sessionRows).toHaveCount(1)
    await repeatInput.fill('3')
    await editor.getByLabel('Abstand').selectOption('monatlich')

    await expect(sessionRows.nth(1).getByLabel('Beginn', { exact: true })).toHaveValue('2030-02-28T10:00')
    await expect(sessionRows.nth(1).getByLabel('Ende', { exact: true })).toHaveValue('2030-02-28T12:00')
    await expect(sessionRows.nth(2).getByLabel('Beginn', { exact: true })).toHaveValue('2030-03-31T10:00')
    await expect(sessionRows.nth(3).getByLabel('Beginn', { exact: true })).toHaveValue('2030-04-30T10:00')
    await expect(sessionRows.nth(3).getByLabel('Termin 4 Titel')).toHaveValue('Einheit')
    await expect(sessionRows.nth(3).getByLabel('Ende', { exact: true })).toHaveValue('2030-04-30T12:00')

    await editor.getByLabel('Termin 2 Titel').fill('Sondertermin')
    await editor.getByRole('button', { name: 'Termin entfernen' }).nth(2).click()
    await expect(editor.getByLabel('Termin 4 Titel')).toHaveCount(0)
    await editor.getByRole('button', { name: 'Termin hinzufügen' }).click()
    await editor.getByLabel('Termin 4 Titel').fill('Zusatztermin')
    await sessionRows.nth(3).getByLabel('Beginn', { exact: true }).fill('2030-05-15T10:00')
    await sessionRows.nth(3).getByLabel('Ende', { exact: true }).fill('2030-05-15T11:00')
    await expect(page.getByRole('button', { name: 'Termin entfernen' })).toHaveCount(4)
    await editor.getByRole('button', { name: 'Kurs anlegen', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Kurs wurde angelegt.' })).toBeVisible()
    const row = page.getByRole('row', { name: /Wiederholungskurs/ })
    await expect(row).toContainText('4 Termine')
    const courses = await (await page.request.get('/api/courses')).json() as
      { courseId: string; title: string; sessions: { title: string | null; startsAt: string }[] }[]
    const created = courses.find((course) => course.title === 'Wiederholungskurs')!
    expect(created.sessions).toHaveLength(4)
    expect(created.sessions.map((session) => session.title)).toEqual(['Einheit', 'Sondertermin', 'Einheit', 'Zusatztermin'])
    expect(new Date(created.sessions[0].startsAt).toISOString()).toBe(new Date('2030-01-31T10:00:00+01:00').toISOString())
  })

  test('Mitglied bucht in der App, Kurslauf erzeugt Zahlungshistorie und Startseite bleibt unberührt', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    expect((await page.request.post('/api/testdata/sepa-run')).ok()).toBeTruthy()
    const courseId = await createPublishedCourse(page.request, 'Sommerkurs')
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      const available = ada.page.getByRole('region', { name: 'Verfügbare Kurse' })
      await expect(available).toContainText('Sommerkurs')
      await expect(available).toContainText(/25,00/)
      await expect(available).toContainText(/40,00/)
      await expect(ada.page.getByRole('region', { name: 'Meine Kurse' })).toBeVisible()
      await expect(ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button')).toHaveCount(5)

      await ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      const eventRegion = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' })
      await expect(eventRegion.getByText('Termine werden geladen.')).toBeHidden()
      await expect(eventRegion).not.toContainText('Sommerkurs')
      const subnav = ada.page.getByRole('navigation', { name: 'Termine und Kurse' })
      await expect(subnav.getByRole('button')).toHaveText(['Übersicht', 'Kurse'])
      await subnav.getByRole('button', { name: 'Kurse' }).click()
      const courseItem = ada.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Sommerkurs' })
      await courseItem.getByRole('button', { name: 'Anmelden' }).click()
      const sheet = ada.page.getByRole('dialog', { name: 'Sommerkurs' })
      await sheet.getByLabel('T-Shirt-Größe').fill('L')
      await sheet.getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(ada.page.getByRole('status').filter({ hasText: 'Die Kursanmeldung wurde bestätigt.' })).toBeVisible()
      await expect(courseItem).toContainText('Bestätigt')
      await expect(courseItem).toContainText('Offene Kursgebühr')
      await subnav.getByRole('button', { name: 'Übersicht' }).click()
      await selectMemberCalendarDay(ada.page, new Date(Date.now() + 10 * 86_400_000))
      const courseTerm = eventRegion.getByRole('listitem').filter({ hasText: 'Sommerkurs' })
      await expect(courseTerm).toContainText('Kursbuchung')
      await expect(courseTerm).not.toContainText('Zusagen')

      await ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Start', exact: true }).click()
      const myCourses = ada.page.getByRole('region', { name: 'Meine Kurse' })
      await expect(myCourses).toContainText('Sommerkurs')
      await expect(myCourses).toContainText('Bestätigt')
      await expect(myCourses).toContainText('Offene Kursgebühr')

      const planned = new Date(Date.now() + 5 * 86_400_000).toISOString().slice(0, 10)
      const runResponse = await page.request.post('/api/course-payment-runs', { data: { plannedCollectionDate: planned } })
      expect(runResponse.ok()).toBeTruthy()
      const run = await runResponse.json() as { coursePaymentRunId: string }
      expect((await page.request.post(`/api/course-payment-runs/${run.coursePaymentRunId}/export`, {
        data: { confirmed: true },
      })).ok()).toBeTruthy()
      expect((await page.request.post(`/api/course-payment-runs/${run.coursePaymentRunId}/confirm-collection`, {
        data: { confirmed: true },
      })).ok()).toBeTruthy()

      await ada.page.reload()
      await ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Beiträge', exact: true }).click()
      const history = ada.page.getByRole('region', { name: 'Zahlungen/Forderungen' })
      const coursePayment = history.getByRole('row').filter({ hasText: 'Sommerkurs' })
      await expect(coursePayment).toContainText('Kurs')
      await expect(coursePayment).toContainText('Abbuchung')
      await expect(coursePayment).toContainText(/25,00/)
      await ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Start', exact: true }).click()
      await expect(ada.page.getByRole('region', { name: 'Für Sie' })).not.toContainText('Sommerkurs')

      await ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      await ada.page.getByRole('navigation', { name: 'Termine und Kurse' }).getByRole('button', { name: 'Kurse' }).click()
      const paidCourseItem = ada.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Sommerkurs' })
      await paidCourseItem.getByRole('button', { name: 'Stornieren' }).click()
      const cancelSheet = ada.page.getByRole('dialog', { name: 'Kursbuchung stornieren' })
      await cancelSheet.getByRole('button', { name: 'Stornierung bestätigen' }).click()
      await expect(ada.page.getByRole('status').filter({ hasText: 'Die Kursbuchung wurde storniert.' })).toBeVisible()
      await expect(paidCourseItem).toContainText('Anmelden')
      await subnav.getByRole('button', { name: 'Übersicht' }).click()
      await expect(courseTerm).toHaveCount(0)
      expect(courseId).toBeTruthy()
    } finally {
      await ada.context.close()
    }
  })

  test('Nur für Mitglieder: Kurs bleibt öffentlich sichtbar, externe Buchung fehlt, Mitglied kann buchen', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.goto(new URL('/?bereich=kurse&kursabschnitt=program', page.url()).toString())
    await page.getByRole('button', { name: 'Kurs anlegen', exact: true }).first().click()
    const editor = page.getByRole('region', { name: 'Kurs bearbeiten' })
    await editor.getByLabel('Titel *').fill('Mitgliederkurs')
    await editor.getByLabel('Nur für Mitglieder buchbar').check()
    await editor.getByLabel('Kurs veröffentlichen').check()
    await editor.getByRole('button', { name: 'Kurs anlegen', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Kurs wurde angelegt.' })).toBeVisible()
    const row = page.getByRole('row', { name: /Mitgliederkurs/ })
    await expect(row).toContainText('Nur für Mitglieder')

    const courses = await (await page.request.get('/api/courses')).json() as { courseId: string; title: string; isMembersOnly: boolean }[]
    const created = courses.find((course) => course.title === 'Mitgliederkurs')!
    expect(created.isMembersOnly).toBe(true)

    const publicPage = await browser.newPage()
    try {
      await publicPage.goto(new URL(`/?kurse=${organizationId}`, page.url()).toString())
      const course = publicPage.locator('.public-course').filter({ hasText: 'Mitgliederkurs' })
      await expect(course).toBeVisible()
      await expect(course).toContainText('Nur für Mitglieder')
      await expect(course).toContainText('nur für Mitglieder buchbar')
      await expect(course.getByRole('link', { name: 'Mitglieder-App' })).toBeVisible()
      await expect(course.getByRole('button', { name: 'Anmelden' })).toHaveCount(0)
    } finally {
      await publicPage.close()
    }

    const rejected = await page.request.post(`/api/public/courses/${organizationId}/enrollments`, {
      data: { courseId: created.courseId },
    })
    expect(rejected.status()).toBe(400)
    expect(await rejected.text()).toContain('nur für Mitglieder')

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      await ada.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      await ada.page.getByRole('navigation', { name: 'Termine und Kurse' }).getByRole('button', { name: 'Kurse' }).click()
      const item = ada.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Mitgliederkurs' })
      await item.getByRole('button', { name: 'Anmelden' }).click()
      await ada.page.getByRole('dialog', { name: 'Mitgliederkurs' }).getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(ada.page.getByRole('status').filter({ hasText: 'Die Kursanmeldung wurde bestätigt.' })).toBeVisible()
    } finally {
      await ada.context.close()
    }
  })

  test('Warteliste und Platzbestätigung auf der Startseite', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const courseId = await createPublishedCourse(page.request, 'Wartekurs', 1)
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid')
    const grace = await openMemberPortal(browser, page, 'grace@example.invalid')
    try {
      for (const member of [ada, grace]) {
        await member.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
        await member.page.getByRole('navigation', { name: 'Termine und Kurse' }).getByRole('button', { name: 'Kurse' }).click()
      }
      const adaItem = ada.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Wartekurs' })
      await adaItem.getByRole('button', { name: 'Anmelden' }).click()
      await ada.page.getByRole('dialog', { name: 'Wartekurs' }).getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(ada.page.getByRole('status').filter({ hasText: 'Die Kursanmeldung wurde bestätigt.' })).toBeVisible()

      await grace.page.reload()
      await grace.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Start', exact: true }).click()
      await grace.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      await grace.page.getByRole('navigation', { name: 'Termine und Kurse' }).getByRole('button', { name: 'Kurse' }).click()
      const graceItem = grace.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Wartekurs' })
      await expect(graceItem).toContainText('Ausgebucht')
      await graceItem.getByRole('button', { name: 'Anmelden' }).click()
      await grace.page.getByRole('dialog', { name: 'Wartekurs' }).getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(grace.page.getByRole('status').filter({ hasText: 'Die Anmeldung wurde auf die Warteliste aufgenommen.' })).toBeVisible()
      await expect(graceItem).toContainText('Warteliste')

      // Ada storniert ihren Platz über die API; Grace wird dadurch nachgerückt.
      const enrollments = await (await page.request.get(`/api/courses/${courseId}/enrollments`)).json() as
        { courseEnrollmentId: string; participantName: string; status: string }[]
      const adaEnrollment = enrollments.find((item) => item.participantName === 'Ada Lovelace')!
      expect((await page.request.post(`/api/courses/${courseId}/enrollments/${adaEnrollment.courseEnrollmentId}/cancel`)).ok()).toBeTruthy()

      await grace.page.reload()
      await grace.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Start', exact: true }).click()
      const graceCourses = grace.page.getByRole('region', { name: 'Meine Kurse' })
      await expect(graceCourses).toContainText('Wartekurs')
      await expect(graceCourses).toContainText('Platz zu bestätigen')
      await grace.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      const graceEvents = grace.page.getByRole('region', { name: 'Termine im Mitgliederbereich' })
      await expect(graceEvents.getByText('Termine werden geladen.')).toBeHidden()
      await expect(graceEvents).not.toContainText('Wartekurs')
      await grace.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Start', exact: true }).click()
      await graceCourses.getByRole('button', { name: 'Platz bestätigen' }).click()
      await expect(grace.page.getByRole('status').filter({ hasText: 'Der Platz wurde bestätigt.' })).toBeVisible()
      await expect(graceCourses).toContainText('Bestätigt')
      await grace.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      await selectMemberCalendarDay(grace.page, new Date(Date.now() + 10 * 86_400_000))
      await expect(graceEvents.getByRole('listitem').filter({ hasText: 'Wartekurs' })).toContainText('Kursbuchung')
    } finally {
      await ada.context.close()
      await grace.context.close()
    }
  })

  test('Mitglied bucht eine Person der Zahlergemeinschaft mit', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const memberSearch = await page.request.get('/api/members?search=Ada&pageSize=10')
    expect(memberSearch.ok()).toBeTruthy()
    const ada = (await memberSearch.json() as { items: { memberId: string; firstName: string }[] }).items
      .find((item) => item.firstName === 'Ada')!
    const graceSearch = await page.request.get('/api/members?search=Grace&pageSize=10')
    expect(graceSearch.ok()).toBeTruthy()
    const grace = (await graceSearch.json() as { items: { memberId: string; firstName: string }[] }).items
      .find((item) => item.firstName === 'Grace')!
    const payerResponse = await page.request.put(`/api/contributions/members/${grace.memberId}/payer`, {
      data: { payerMemberId: ada.memberId, externalPayerId: null },
    })
    expect(payerResponse.ok()).toBeTruthy()
    const courseId = await createPublishedCourse(page.request, 'Zahlergemeinschaftskurs', 3)

    const adaPortal = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      await adaPortal.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      await adaPortal.page.getByRole('navigation', { name: 'Termine und Kurse' }).getByRole('button', { name: 'Kurse' }).click()
      const item = adaPortal.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Zahlergemeinschaftskurs' })
      await item.getByRole('button', { name: 'Anmelden' }).click()
      const sheet = adaPortal.page.getByRole('dialog', { name: 'Zahlergemeinschaftskurs' })
      await expect(sheet).toContainText('Weitere Personen der Zahlergemeinschaft mitbuchen')
      await sheet.getByLabel(/Grace Hopper/).check()
      await sheet.getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(adaPortal.page.getByRole('status').filter({ hasText: 'Die Kursanmeldung wurde bestätigt.' })).toBeVisible()
      await expect(item).toContainText('Grace Hopper')
      await expect(item).toContainText('Bestätigt')

      const enrollments = await (await page.request.get(`/api/courses/${courseId}/enrollments`)).json() as
        { participantName: string; status: string }[]
      expect(enrollments.some((entry) => entry.participantName === 'Ada Lovelace' && entry.status === 'Confirmed')).toBeTruthy()
      expect(enrollments.some((entry) => entry.participantName === 'Grace Hopper' && entry.status === 'Confirmed')).toBeTruthy()

      // Bereits angemeldet: eine weitere Person der Zahlergemeinschaft nachträglich mitbuchen.
      const createMember = await page.request.post('/api/members', {
        data: {
          memberType: 'Person', firstName: 'Karl', lastName: 'Kind', birthDate: '2015-05-05',
          address: { street: '1 Teststraße', city: 'Testort', postalCode: '12345' },
          primaryEmail: 'karl@example.invalid', entryDate: '2020-01-01', status: 'Active',
        },
      })
      expect(createMember.ok()).toBeTruthy()
      const karl = await createMember.json() as { memberId: string }
      const karlPayer = await page.request.put(`/api/contributions/members/${karl.memberId}/payer`, {
        data: { payerMemberId: ada.memberId, externalPayerId: null },
      })
      expect(karlPayer.ok()).toBeTruthy()
      await adaPortal.page.reload()
      await adaPortal.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      await adaPortal.page.getByRole('navigation', { name: 'Termine und Kurse' }).getByRole('button', { name: 'Kurse' }).click()
      const laterItem = adaPortal.page.getByRole('region', { name: 'Kurse im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Zahlergemeinschaftskurs' })
      await laterItem.getByRole('button', { name: 'Personen mitbuchen' }).click()
      const laterSheet = adaPortal.page.getByRole('dialog', { name: 'Zahlergemeinschaftskurs' })
      await expect(laterSheet).toContainText('bereits angemeldet')
      await laterSheet.getByLabel(/Karl Kind/).check()
      await laterSheet.getByRole('button', { name: 'Kursanmeldung absenden' }).click()
      await expect(adaPortal.page.getByRole('status').filter({ hasText: 'Die Kursanmeldung wurde bestätigt.' })).toBeVisible()
      await expect(laterItem).toContainText('Karl Kind')
    } finally {
      await adaPortal.context.close()
    }
  })

  test('Beendete Kurse lassen sich im Kursprogramm ausblenden', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const endedStart = new Date(Date.now() - 10 * 86_400_000)
    const endedResponse = await page.request.post('/api/courses', {
      data: {
        title: 'Beendeter Kurs', description: 'Bereits vorbei', category: 'Sport', memberPrice: 25, externalPrice: 40,
        currency: 'EUR', minParticipants: 1, maxParticipants: 5,
        registrationDeadline: new Date(Date.now() - 15 * 86_400_000).toISOString(),
        cancellationFee: 0, requiresParticipationProof: false, isPublished: true,
        sessions: [{ title: 'Einheit 1', startsAt: endedStart.toISOString(), endsAt: new Date(endedStart.getTime() + 3_600_000).toISOString() }],
        leaderAdministratorIds: [], formFields: [],
      },
    })
    expect(endedResponse.ok()).toBeTruthy()
    await createPublishedCourse(page.request, 'Zukunftskurs', 5)

    await page.goto(new URL('/?bereich=kurse&kursabschnitt=program', page.url()).toString())
    await expect(page.getByRole('heading', { name: 'Kursprogramm.' })).toBeVisible()
    const filter = page.getByLabel('Beendete Kurse ausblenden')
    await expect(filter).toBeChecked()
    const table = page.getByRole('region', { name: 'Kursprogramm' })
    await expect(table.getByRole('row', { name: /Zukunftskurs/ })).toBeVisible()
    await expect(table.getByRole('row', { name: /Beendeter Kurs/ })).toHaveCount(0)

    await filter.uncheck()
    await expect(table.getByRole('row', { name: /Beendeter Kurs/ })).toBeVisible()

    await filter.check()
    await expect(table.getByRole('row', { name: /Beendeter Kurs/ })).toHaveCount(0)
  })
})
