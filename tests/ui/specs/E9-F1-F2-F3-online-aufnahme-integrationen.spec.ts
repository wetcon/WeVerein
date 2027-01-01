import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { GroupsAdminPage } from '../pages/GroupsAdminPage'

test.describe('E9 Online-Aufnahme', () => {
  /** Prüft Veröffentlichung, öffentliche Einreichung, Dashboard-Hinweis, Antragsentscheidung und Email Logs. */
  test('Aufnahmeformular veröffentlichen, Antrag einreichen und annehmen sowie Email Logs öffnen', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const mainContributionResponse = await page.request.post('/api/contributions/groups', {
      data: { name: 'Hauptbeitrag', annualAmount: 120, currency: 'EUR', entryRule: 'FullYear', isActive: false, scope: 'Main' },
    })
    expect(mainContributionResponse.ok()).toBeTruthy()
    const footballContributionResponse = await page.request.post('/api/contributions/groups', {
      data: { name: 'Fußballbeitrag', annualAmount: 60, currency: 'EUR', entryRule: 'FullYear', isActive: true, scope: 'Group', isMandatory: true },
    })
    expect(footballContributionResponse.ok()).toBeTruthy()
    const footballContribution = await footballContributionResponse.json() as { contributionGroupId: string }
    const departmentResponse = await page.request.post('/api/groups', {
      data: {
        name: 'Fußball', description: 'Abteilung', isActive: true, showInAdmissionForm: true,
        contributionGroupIds: [footballContribution.contributionGroupId],
      },
    })
    expect(departmentResponse.ok()).toBeTruthy()
    const department = await departmentResponse.json() as { groupId: string }
    const secondDepartmentResponse = await page.request.post('/api/groups', {
      data: { name: 'Ehrenamt', description: 'Abteilung ohne Beitrag', isActive: true, showInAdmissionForm: true },
    })
    expect(secondDepartmentResponse.ok()).toBeTruthy()
    const secondDepartment = await secondDepartmentResponse.json() as { groupId: string }

    await page.goto('/?bereich=online-aufnahme&abschnitt=admissionForm')
    await expect(page.getByRole('heading', { name: 'Aufnahmeformular.' })).toBeVisible()
    await page.getByRole('button', { name: 'Aufnahmeformular anlegen' }).click()
    const editor = page.getByRole('region', { name: 'Aufnahmeformular bearbeiten' })
    await editor.getByLabel('Name', { exact: true }).fill('Mitglied werden')
    await editor.getByLabel('Freitext (im Formular schreibgeschützt)').fill('Bitte Vereinsordnung beachten.')
    await expect(editor).toContainText('Administration → Gruppen')
    await editor.getByRole('button', { name: 'Formular speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Das Aufnahmeformular wurde gespeichert.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /Mitglied werden/ })).toContainText('Entwurf')
    await page.getByRole('row', { name: /Mitglied werden/ }).getByRole('button', { name: 'Veröffentlichen', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Das Aufnahmeformular wurde veröffentlicht.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /Mitglied werden/ })).toContainText('Veröffentlicht')

    const formsResponse = await page.request.get('/api/admission-forms')
    expect(formsResponse.ok()).toBeTruthy()
    const forms = await formsResponse.json() as { admissionFormId: string }[]
    const form = forms.find((item) => item.admissionFormId)!
    const expectedLink = `${new URL(page.url()).origin}/?aufnahme=${form.admissionFormId}`
    const embedRegion = page.getByRole('region', { name: 'Link und Einbettung' })
    await expect(embedRegion.getByLabel('Direktlink für Mitglied werden')).toHaveValue(expectedLink)
    await expect(embedRegion.getByLabel('iframe-Code für Mitglied werden')).toHaveValue(new RegExp(`<iframe src="${expectedLink.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}"`))
    await expect(embedRegion.getByRole('link', { name: 'Formular testen' })).toHaveAttribute('href', expectedLink)
    await expect(page.getByRole('row', { name: /Mitglied werden/ }).getByRole('link', { name: 'Formular testen' })).toHaveAttribute('href', expectedLink)
    const publicContext = await browser.newContext()
    const publicPage = await publicContext.newPage()
    try {
      await publicPage.goto(new URL(`/?aufnahme=${form.admissionFormId}`, page.url()).toString())
      await expect(publicPage.getByRole('heading', { name: 'Mitglied werden.' })).toBeVisible()
      await expect(publicPage.getByRole('note', { name: 'Hinweis zum Formular' })).toContainText('Bitte Vereinsordnung beachten.')
      await publicPage.getByLabel('Vorname *').fill('Linus')
      await publicPage.getByLabel('Nachname *').fill('Test')
      await publicPage.getByLabel('E-Mail-Adresse *').fill('linus@example.invalid')
      await publicPage.getByLabel('Freitext', { exact: true }).fill('Der Verein ist super.')
      await publicPage.getByLabel('IBAN').fill('DE89 3704 0044 0532 0130 00')
      await publicPage.getByLabel('Kontoinhaber').fill('Linus Test')
      await publicPage.getByLabel('BIC').fill('COBADEFFXXX')
      await publicPage.getByLabel('Zustimmung als SEPA-Mandat').check()
      await publicPage.getByRole('button', { name: 'Mitgliedsantrag absenden' }).click()
      await expect(publicPage.getByRole('heading', { name: 'Mitglied werden.' })).toBeVisible()
      await expect(publicPage.getByRole('alert')).toContainText('Bitte wählen Sie mindestens eine Abteilung.')
      await publicPage.getByRole('checkbox', { name: 'Fußball', exact: true }).check()
      await publicPage.getByRole('checkbox', { name: 'Ehrenamt', exact: true }).check()
      await expect(publicPage.getByText('Fußballbeitrag')).toBeVisible()
      await publicPage.getByRole('button', { name: 'Mitgliedsantrag absenden' }).click()
      await expect(publicPage.getByRole('heading', { name: 'Mitglied werden.' })).toBeVisible()
      await expect(publicPage.getByRole('alert')).toContainText('Bitte bestätigen Sie den Beitrag')
      await publicPage.getByLabel('Ich bin mit den angezeigten Beiträgen einverstanden.').check()
      await publicPage.getByRole('button', { name: 'Mitgliedsantrag absenden' }).click()
      await expect(publicPage.getByRole('heading', { name: 'Antrag eingegangen.' })).toBeVisible()
      await expect(publicPage.getByRole('status')).toContainText('Vielen Dank.')
    } finally {
      await publicContext.close()
    }

    await page.goto('/')
    const admissionsLink = page.getByRole('link', { name: 'Aufnahmen öffnen' })
    await expect(page.getByText('Offene Aufnahmeanträge: 1', { exact: true })).toBeVisible()
    await admissionsLink.click()
    await expect(page.getByRole('heading', { name: 'Aufnahmen.' })).toBeVisible()
    const requestRow = page.getByRole('row', { name: /Linus/ })
    await expect(requestRow).toContainText('Offen')
    await expect(requestRow).toContainText(/Abteilungen: (Ehrenamt, Fußball|Fußball, Ehrenamt)/)
    await expect(requestRow).toContainText('Der Verein ist super.')
    await expect(requestRow).toContainText('Beitrag bestätigt: Ja')
    await expect(requestRow.getByRole('button', { name: 'Antrag annehmen' })).toBeDisabled()
    await requestRow.getByLabel('Beitrag Hauptverein').selectOption({ label: 'Hauptbeitrag (inaktiv)' })
    await requestRow.getByRole('button', { name: 'Antrag annehmen' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Aufnahmeantrag wurde angenommen.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /Linus/ })).toContainText('Angenommen')
    const createdMembers = await page.request.get('/api/members?search=Linus')
    expect(createdMembers.ok()).toBeTruthy()
    const memberList = await createdMembers.json() as { items: { memberId: string; firstName: string | null }[] }
    const newMember = memberList.items.find((item) => item.firstName === 'Linus')
    expect(newMember).toBeTruthy()
    const profileResponse = await page.request.get(`/api/members/${newMember!.memberId}`)
    expect(profileResponse.ok()).toBeTruthy()
    const profile = await profileResponse.json() as {
      mainMembership: { contributionGroupName: string | null } | null
      groups: { groupId: string; name: string; contributionGroupName: string | null }[]
    }
    expect(profile.mainMembership?.contributionGroupName).toBe('Hauptbeitrag')
    expect(profile.groups).toContainEqual(expect.objectContaining({
      groupId: department.groupId, name: 'Fußball', contributionGroupName: 'Fußballbeitrag',
    }))
    expect(profile.groups).toContainEqual(expect.objectContaining({
      groupId: secondDepartment.groupId, name: 'Ehrenamt',
    }))
    const paymentDetailsResponse = await page.request.get(`/api/members/${newMember!.memberId}/payment-details`)
    expect(paymentDetailsResponse.ok()).toBeTruthy()
    const paymentDetails = await paymentDetailsResponse.json() as {
      accounts: { iban: string | null; accountHolder: string | null; bic: string | null }[]
      mandates: { reference: string; status: string; sourceIndicator: string | null; requiresReview: boolean }[]
    }
    expect(paymentDetails.accounts).toContainEqual(expect.objectContaining({
      iban: 'DE89370400440532013000', accountHolder: 'Linus Test', bic: 'COBADEFFXXX',
    }))
    expect(paymentDetails.mandates).toContainEqual(expect.objectContaining({
      status: 'Active', sourceIndicator: 'Online', requiresReview: false,
    }))
    const mandateReference = paymentDetails.mandates[0].reference
    expect(mandateReference).toMatch(/^MP-/)

    await page.goto('/?bereich=online-aufnahme&abschnitt=emailLogs')
    await expect(page.getByRole('heading', { name: 'Email Logs.' })).toBeVisible()
    const logRows = page.getByRole('row', { name: /linus@example\.invalid/ })
    await expect(logRows).toHaveCount(2)
    const approvalLogRow = logRows.filter({ hasText: 'Ihre Aufnahme als Mitglied' })
    await expect(approvalLogRow).toContainText('Gesendet')
    await approvalLogRow.getByRole('button', { name: 'Details' }).click()
    const approvalDetail = page.getByRole('dialog')
    await approvalDetail.getByText('Nachrichtentext anzeigen').click()
    await expect(approvalDetail).toContainText('Name: Test')
    await expect(approvalDetail).toContainText('Vorname: Linus')
    await expect(approvalDetail).toContainText(/Mitgliedsnummer: \d+/)
    await expect(approvalDetail).toContainText('Beitrag: Hauptbeitrag')
    await expect(approvalDetail).toContainText(/Abteilungen: (Ehrenamt, Fußball|Fußball, Ehrenamt)/)
    await expect(approvalDetail).toContainText(`Mandatsreferenz: ${mandateReference}`)
    await expect(approvalDetail).not.toContainText('DE89370400440532013000')
    await approvalDetail.getByRole('button', { name: 'Dialog schließen' }).click()
    await expect(page.getByRole('dialog')).toHaveCount(0)
    const logRow = logRows.filter({ hasText: 'Bestätigung Ihres Mitgliedsantrags' })
    await logRow.getByRole('button', { name: 'Details' }).click()
    const detail = page.getByRole('dialog')
    await expect(detail).toContainText('AdmissionRequest')
    await detail.getByRole('button', { name: 'Öffnen' }).click()
    await expect(page.getByRole('heading', { name: 'Aufnahmen.' })).toBeVisible()

    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Handlungsbedarf' })).toBeVisible()
    await expect(admissionsLink).toHaveCount(0)
  })

  /** Prüft, dass eine Gruppe für die Abteilungsauswahl im Aufnahmeformular freigegeben und ausgeblendet wird. */
  test('Gruppe für das Aufnahmeformular freigeben', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
    await page.getByLabel('Gruppenname').fill('Handball')
    await page.getByRole('checkbox', { name: 'Im Aufnahmeformular anbieten' }).check()
    await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
    const groups = new GroupsAdminPage(page)
    await expect(groups.card('Handball')).toContainText('Ja')
    await groups.openActions('Handball')
    await groups.card('Handball').getByRole('button', { name: 'Bearbeiten' }).click()
    await page.getByRole('checkbox', { name: 'Im Aufnahmeformular anbieten' }).uncheck()
    await page.getByRole('button', { name: 'Gruppe speichern' }).click()
    await expect(groups.card('Handball')).toContainText('Nein')
  })
})
