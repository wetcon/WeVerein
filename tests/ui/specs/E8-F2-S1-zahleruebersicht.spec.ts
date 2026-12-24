import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

const adaMemberId = '10000000-0000-0000-0000-000000000003'
const graceMemberId = '10000000-0000-0000-0000-000000000009'

test.describe('S1 Zahler und zu Zahlende in der Mitgliedersicht', () => {
  /** Prüft, dass ein selbstzahlendes Mitglied keine abweichende Zahlendenbeziehung sieht. */
  test('Selbstzahlung wird ohne fremde Zahlendenbeziehung angezeigt', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const portal = await openMemberPortal(browser, page, 'ada@example.invalid', 'Beiträge')

    await expect(portal.page.getByText('Zahlendes Mitglied: Selbstzahlung')).toBeVisible()
    await expect(portal.page.getByText('Zahlt für andere Mitglieder:')).toBeVisible()
    await expect(portal.page.getByText('Es sind keine weiteren Mitglieder zugeordnet.')).toBeVisible()
    await expect(portal.page.getByRole('heading', { name: 'Beitragsgruppen' })).toBeVisible()

    await portal.context.close()
  })

  /** Prüft die abweichende Zahlendenzuordnung in beiden Richtungen: wer zahlt und für wen. */
  test('Abweichendes zahlendes Mitglied erscheint bei Zahler und Zu-Zahlendem', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const assignment = await page.request.put(`/api/contributions/members/${adaMemberId}/payer`, {
      data: { payerMemberId: graceMemberId, externalPayerId: null },
    })
    expect(assignment.ok(), 'Zahlendenzuordnung konnte nicht gespeichert werden').toBeTruthy()

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Beiträge')
    await expect(ada.page.getByText('Zahlendes Mitglied: Grace Hopper')).toBeVisible()
    await expect(ada.page.getByText('Zahlt für andere Mitglieder:')).toBeVisible()
    await expect(ada.page.getByText('Es sind keine weiteren Mitglieder zugeordnet.')).toBeVisible()
    await expect(ada.page.getByText('(bestehender externer Zahler; Klärung erforderlich)')).toHaveCount(0)

    const grace = await openMemberPortal(browser, page, 'grace@example.invalid', 'Beiträge')
    await expect(grace.page.getByText('Zahlendes Mitglied: Selbstzahlung')).toBeVisible()
    await expect(grace.page.getByRole('list', { name: 'Mitglieder, für die gezahlt wird' }).getByText('Ada Lovelace', { exact: true })).toBeVisible()
    await expect(grace.page.getByText('Es sind keine weiteren Mitglieder zugeordnet.')).toHaveCount(0)

    await ada.context.close()
    await grace.context.close()
  })

  /** Prüft, dass ein externer Zahler benannt und als klärungsbedürftig gekennzeichnet wird. */
  test('Externer Zahler wird benannt und als klärungsbedürftig markiert', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const created = await page.request.post('/api/contributions/external-payers', {
      data: { name: 'Erbtante Stiftung', email: 'stiftung@example.invalid' },
    })
    expect(created.ok(), 'Externer Zahler konnte nicht angelegt werden').toBeTruthy()
    const externalPayer = await created.json() as { externalPayerId: string }
    const assignment = await page.request.put(`/api/contributions/members/${adaMemberId}/payer`, {
      data: { payerMemberId: null, externalPayerId: externalPayer.externalPayerId },
    })
    expect(assignment.ok(), 'Zahlendenzuordnung konnte nicht gespeichert werden').toBeTruthy()

    const portal = await openMemberPortal(browser, page, 'ada@example.invalid', 'Beiträge')

    await expect(portal.page.getByText(
      'Zahlendes Mitglied: Erbtante Stiftung (bestehender externer Zahler; Klärung erforderlich)')).toBeVisible()
    await expect(portal.page.getByText('Zahlt für andere Mitglieder:')).toBeVisible()
    await expect(portal.page.getByText('Es sind keine weiteren Mitglieder zugeordnet.')).toBeVisible()
    await expect(portal.page.getByText('stiftung@example.invalid')).toHaveCount(0)

    await portal.context.close()
  })
})
