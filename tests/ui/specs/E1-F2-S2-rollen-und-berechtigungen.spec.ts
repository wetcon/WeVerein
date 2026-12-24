import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { test as mockTest } from '@playwright/test'

mockTest('Rollenaktionen bleiben bei langen Inhalten ohne horizontales Scrollen sichtbar', async ({ page }) => {
  const permissions = [
    'administration.read', 'administration.write', 'roles.manage', 'audit.read',
    'notifications.read', 'tasks.read', 'meetings.read', 'meetings.write',
    'contacts.read', 'contacts.write', 'finance.read', 'finance.write',
  ]
  const roleName = 'R'.repeat(100)
  const responses: Record<string, unknown> = {
    '/api/auth/session': { email: 'admin@example.invalid', organizationName: 'Testverein', permissions },
    '/api/version': { version: '1.2.3' },
    '/api/organization/logo': 204,
    '/api/organization': { organizationId: '1', name: 'Testverein', abbreviation: null, legalName: null, address: null, contactEmail: null, timeZone: 'Europe/Berlin', language: 'de', settings: {} },
    '/api/administrators': [],
    '/api/administrators/invitations': [],
    '/api/roles': [
      { roleId: '1', name: roleName, permissions, isSystemRole: false },
      { roleId: '2', name: 'Systemrolle', permissions: [], isSystemRole: true },
      { roleId: '3', name: 'Nicht verwaltbar', permissions: ['members.read'], isSystemRole: false },
    ],
    '/api/groups': [],
    '/api/custom-fields': [],
    '/api/locations': [],
  }
  await page.route('**/api/**', async (route) => {
    const response = responses[new URL(route.request().url()).pathname]
    if (response === undefined) {
      await route.fulfill({ status: 500, body: 'Unerwartete API-Anfrage' })
      return
    }
    if (response === 204) {
      await route.fulfill({ status: 204 })
      return
    }
    await route.fulfill({ json: response })
  })
  await page.goto('/?bereich=administration')
  await page.getByRole('button', { name: 'Rollen', exact: true }).click()
  await expect(page.getByLabel('Kurse lesen')).toBeEnabled()
  await expect(page.getByLabel('Kurse bearbeiten')).toBeEnabled()
  const row = page.getByRole('row').filter({ hasText: roleName })
  await expect(row).toContainText('Benachrichtigungsprotokoll lesen')
  await expect(page.getByRole('row', { name: /Systemrolle/ }).getByRole('button')).toHaveCount(0)
  await expect(page.getByRole('row', { name: /Nicht verwaltbar/ }).getByRole('button')).toHaveCount(0)

  for (const width of [320, 700, 701, 1000, 1001, 1280]) {
    await page.setViewportSize({ width, height: 900 })
    await row.scrollIntoViewIfNeeded()
    const layout = await row.evaluate((element) => {
      const scroller = element.closest('.dt-table-scroll')!
      const bounds = scroller.getBoundingClientRect()
      return {
        scrollWidth: scroller.scrollWidth,
        clientWidth: scroller.clientWidth,
        scrollLeft: scroller.scrollLeft,
        left: bounds.left,
        right: bounds.right,
        buttons: Array.from(element.querySelectorAll('button'), (button) => {
          const rect = button.getBoundingClientRect()
          return { left: rect.left, right: rect.right }
        }),
      }
    })
    expect(layout.scrollWidth, `Rollenliste bei ${width}px`).toBeLessThanOrEqual(layout.clientWidth)
    expect(layout.scrollLeft).toBe(0)
    expect(layout.buttons).toHaveLength(2)
    for (const button of layout.buttons) {
      expect(button.left).toBeGreaterThanOrEqual(Math.max(0, layout.left))
      expect(button.right).toBeLessThanOrEqual(Math.min(width, layout.right))
    }
  }
  await row.getByRole('button', { name: 'Bearbeiten' }).click()
  await expect(page.getByLabel('Rollenname')).toHaveValue(roleName)
  await page.getByRole('button', { name: 'Abbrechen' }).click()
  await row.getByRole('button', { name: 'Löschen' }).click()
  await expect(page.getByRole('dialog', { name: 'Rolle löschen' })).toContainText(roleName)
})

test.describe('S2 Rollen und Berechtigungen', () => {
  test('Rolle mit ausgewählten Berechtigungen anlegen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Rollen', exact: true }).click()

    await page.getByLabel('Rollenname').fill('Mitgliederpflege')
    await page.getByLabel('Mitglieder lesen').check()
    await page.getByLabel('Mitglieder bearbeiten').check()
    await page.getByLabel('Kurse lesen').check()
    await page.getByLabel('Kurse bearbeiten').check()
    await page.getByRole('button', { name: 'Rolle anlegen', exact: true }).click()

    const roleRow = page.getByRole('row', { name: /Mitgliederpflege/ })
    await expect(roleRow).toContainText('Mitglieder lesen')
    await expect(roleRow).toContainText('Mitglieder bearbeiten')
    await expect(roleRow).toContainText('Kurse lesen')
    await expect(roleRow).toContainText('Kurse bearbeiten')
  })

  test('Schreibaktionen sind ohne Administrationsschreibrecht ausgeblendet', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Rollen', exact: true }).click()

    await expect(page.getByLabel('Rollenname')).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Rolle anlegen', exact: true })).toHaveCount(0)
  })

  test('Rollenvorschau, Einladung zurückziehen und Rolle löschen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Rollen', exact: true }).click()
    await page.getByLabel('Rollenname').fill('Mitgliederpflege')
    await page.getByLabel('Mitglieder lesen').check()
    await page.getByRole('button', { name: 'Rolle anlegen', exact: true }).click()

    await page.getByRole('button', { name: 'Administrierende', exact: true }).click()
    await page.getByRole('row', { name: /reader@example.invalid/ }).getByRole('button', { name: 'Verwalten' }).click()
    const accountDialog = page.getByRole('dialog', { name: 'Administrationskonto verwalten' })
    await accountDialog.getByLabel('Mitgliederpflege').check()
    await accountDialog.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(accountDialog).toBeHidden()
    await page.getByLabel('E-Mail-Adresse', { exact: true }).fill('invite@example.invalid')
    await page.getByRole('main').getByLabel('Mitgliederpflege').check()
    await page.getByRole('button', { name: 'Einladung erstellen' }).click()
    await expect(page.getByRole('row', { name: /invite@example.invalid/ })).toBeVisible()

    await page.getByRole('button', { name: 'Rollen', exact: true }).click()
    await page.getByRole('row', { name: /Mitgliederpflege/ }).getByRole('button', { name: 'Bearbeiten' }).click()
    await page.getByLabel('Mitglieder bearbeiten').check()
    await page.getByRole('button', { name: 'Änderung prüfen' }).click()
    const preview = page.getByRole('dialog', { name: 'Rollenänderung prüfen' })
    await expect(preview).toContainText('Mitglieder bearbeiten')
    await expect(preview).toContainText('reader@example.invalid')
    await expect(preview).toContainText('invite@example.invalid')
    await preview.getByRole('button', { name: 'Änderung bestätigen' }).click()
    await expect(page.getByRole('row', { name: /Mitgliederpflege/ })).toContainText('Mitglieder bearbeiten')

    await page.getByRole('row', { name: /Mitgliederpflege/ }).getByRole('button', { name: 'Löschen' }).click()
    const deletion = page.getByRole('dialog', { name: 'Rolle löschen' })
    await expect(deletion).toContainText('Mitgliederpflege')
    await expect(deletion).toContainText('Mitglieder bearbeiten')
    await deletion.getByRole('button', { name: 'Rolle löschen' }).click()
    await expect(page.getByRole('alert')).toContainText('noch von Konten oder offenen Einladungen verwendet')

    await page.getByRole('button', { name: 'Administrierende', exact: true }).click()
    await page.getByRole('row', { name: /invite@example.invalid/ }).getByRole('button', { name: 'Zurückziehen' }).click()
    await page.getByRole('dialog', { name: 'Einladung zurückziehen' }).getByRole('button', { name: 'Einladung zurückziehen' }).click()
    await expect(page.getByRole('row', { name: /invite@example.invalid/ })).toHaveCount(0)
    await page.getByRole('row', { name: /reader@example.invalid/ }).getByRole('button', { name: 'Verwalten' }).click()
    await accountDialog.getByLabel('Mitgliederpflege').uncheck()
    await accountDialog.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(accountDialog).toBeHidden()
    await page.getByRole('button', { name: 'Rollen', exact: true }).click()
    await page.getByRole('row', { name: /Mitgliederpflege/ }).getByRole('button', { name: 'Löschen' }).click()
    await page.getByRole('dialog', { name: 'Rolle löschen' }).getByRole('button', { name: 'Rolle löschen' }).click()
    await expect(page.getByRole('row', { name: /Mitgliederpflege/ })).toHaveCount(0)
  })

  test('Gleichzeitige Deaktivierungen erhalten einen fähigen Rollenverwalter', async ({ page, playwright, baseURL }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const api = page.request
    const roleResponse = await api.post('/api/roles', {
      data: { name: 'Zweite Verwaltung', permissions: ['administration.read', 'administration.write', 'roles.manage'] },
    })
    expect(roleResponse.status()).toBe(201)
    const role = await roleResponse.json() as { roleId: string }
    const invitationResponse = await api.post('/api/administrators/invitations', {
      data: { email: 'second@example.invalid', roleIds: [role.roleId] },
    })
    expect(invitationResponse.status()).toBe(202)
    const invitation = await invitationResponse.json() as { invitationToken: string }
    expect((await api.post('/api/administrators/invitations/accept', {
      data: { token: invitation.invitationToken, password: 'Strong!Password123' },
    })).status()).toBe(204)
    const accounts = await (await api.get('/api/administrators')).json() as { email: string; administratorId: string }[]
    const first = accounts.find((account) => account.email === 'admin@example.invalid')!
    const second = accounts.find((account) => account.email === 'second@example.invalid')!
    const secondApi = await playwright.request.newContext({ baseURL })
    try {
      expect((await secondApi.post('/api/auth/login', {
        data: { email: second.email, password: 'Strong!Password123', rememberMe: false },
      })).status()).toBe(204)
      const responses = await Promise.all([
        api.patch(`/api/administrators/${first.administratorId}`, { data: { status: 'Inactive' } }),
        secondApi.patch(`/api/administrators/${second.administratorId}`, { data: { status: 'Inactive' } }),
      ])
      expect(responses.map((response) => response.status()).sort()).toEqual([200, 409])
    } finally {
      await secondApi.dispose()
    }
  })
})
