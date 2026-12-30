import { expect, test } from '@playwright/test'

test('Navigation markiert den aktiven Bereich und bleibt auf schmalen Bildschirmen bedienbar', async ({ page }) => {
  const responses: Record<string, unknown> = {
    '/api/auth/session': { email: 'admin@example.invalid', organizationName: 'Testverein', permissions: ['members.read', 'administration.read', 'administration.write', 'roles.manage'] },
    '/api/version': { version: '1.2.3' },
    '/api/organization/logo': 204,
    '/api/members/table-preference': { visibleColumns: ['firstName', 'lastName', 'status'], sortField: 'lastName', sortDirection: 'asc', pageSize: 25, frozenColumn: null },
    '/api/members': { items: [], totalCount: 0, page: 1, pageSize: 25 },
    '/api/organization': { organizationId: '1', name: 'Testverein', abbreviation: null, legalName: null, address: null, contactEmail: null, timeZone: 'Europe/Berlin', language: 'de', settings: {} },
    '/api/administrators': [],
    '/api/administrators/invitations': [],
    '/api/roles': [],
    '/api/groups': [],
    '/api/custom-fields': [],
    '/api/contributions/groups': [],
    '/api/contributions/external-payers': [],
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
  await page.goto('/?bereich=mitglieder')
  await expect(page.getByText('Version 1.2.3', { exact: true })).toBeVisible()
  const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
  const members = nav.getByRole('button', { name: 'Mitglieder', exact: true })
  const exits = nav.getByRole('button', { name: 'Austritte', exact: true })
  const administration = nav.getByRole('button', { name: 'Administration', exact: true })
  await expect(nav.getByRole('button')).toHaveCount(9)
  for (const button of await nav.getByRole('button').all()) {
    await expect(button.locator('svg[aria-hidden="true"]')).toHaveCount(1)
  }
  await expect(administration).toHaveAttribute('aria-expanded', 'false')
  await expect(nav.getByRole('button', { name: 'Vereinsdaten', exact: true })).toHaveCount(0)
  await expect(members).toHaveAttribute('aria-current', 'page')
  await expect(members).toHaveAttribute('aria-expanded', 'true')
  await expect(members.locator('.dt-nav__chevron')).toHaveCount(1)
  await members.click()
  await expect(members).toHaveAttribute('aria-expanded', 'false')
  await expect(exits).toHaveCount(0)
  await members.click()
  await expect(members).toHaveAttribute('aria-expanded', 'true')
  await expect(exits).toBeVisible()
  await exits.focus()
  await page.keyboard.press('Enter')
  await expect(exits).toHaveAttribute('aria-current', 'page')
  await expect(members).not.toHaveAttribute('aria-current', 'page')
  await administration.click()
  await expect(administration).toHaveAttribute('aria-expanded', 'true')
  await expect(nav.getByRole('button')).toHaveCount(19)
  for (const button of await nav.getByRole('button').all()) {
    await expect(button.locator('svg[aria-hidden="true"]')).toHaveCount(1)
  }
  await nav.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Vereinsdaten.' })).toBeVisible()
  await expect(nav.getByRole('button')).toHaveCount(14)
  for (const button of await nav.getByRole('button').all()) {
    await expect(button.locator('svg[aria-hidden="true"]')).toHaveCount(1)
  }
  await expect(nav.getByRole('button', { name: 'Vereinsdaten' })).toHaveAttribute('aria-current', 'page')
  const roles = nav.getByRole('button', { name: 'Rollen', exact: true })
  await roles.click()
  await expect(roles).toHaveAttribute('aria-current', 'page')
  await expect(page.getByRole('heading', { name: 'Rollen und Berechtigungen.' })).toBeVisible()

  for (const width of [320, 700, 701, 1280]) {
    await page.setViewportSize({ width, height: 900 })
    if (width < 960) {
      await page.getByRole('button', { name: 'Menü', exact: true }).click()
      await expect(page.getByRole('dialog', { name: 'Menü' })).toBeVisible()
    }
    const layout = await nav.evaluate((element) => ({
      scrollWidth: element.scrollWidth,
      clientWidth: element.clientWidth,
      buttons: Array.from(element.querySelectorAll('button'), (button) => {
        const bounds = button.getBoundingClientRect()
        return { left: bounds.left, right: bounds.right }
      }),
    }))
    expect(layout.scrollWidth, `Navigation bei ${width}px`).toBeLessThanOrEqual(layout.clientWidth)
    for (const button of layout.buttons) {
      expect(button.left).toBeGreaterThanOrEqual(0)
      expect(button.right).toBeLessThanOrEqual(width)
    }
    if (width < 960) await page.keyboard.press('Escape')
  }
  const selectedColor = await roles.evaluate((element) => getComputedStyle(element).backgroundColor)
  const otherColor = await nav.getByRole('button', { name: 'Gruppen', exact: true }).evaluate((element) => getComputedStyle(element).backgroundColor)
  expect(selectedColor).not.toBe(otherColor)
  await administration.click()
  await expect(administration).toHaveAttribute('aria-expanded', 'false')
  await expect(nav.getByRole('button', { name: 'Vereinsdaten', exact: true })).toHaveCount(0)
  await expect(nav.getByRole('button')).toHaveCount(4)
  await administration.click()
  await expect(administration).toHaveAttribute('aria-expanded', 'true')
  await expect(nav.getByRole('button')).toHaveCount(14)
  await nav.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
  await expect(nav.getByRole('button', { name: 'Vereinsdaten' })).toHaveAttribute('aria-current', 'page')
  await nav.getByRole('button', { name: 'Mitglieder', exact: true }).click()
  await expect(page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'Mitglieder', exact: true })).toHaveAttribute('aria-current', 'page')
  await expect(administration).toHaveAttribute('aria-expanded', 'false')
  await expect(nav.getByRole('button')).toHaveCount(9)
  await administration.click()
  await expect(administration).toHaveAttribute('aria-expanded', 'true')
  await expect(nav.getByRole('button')).toHaveCount(19)
  await nav.getByRole('button', { name: 'Beiträge', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Beiträge.' })).toBeVisible()
  await expect(nav.getByRole('button', { name: 'Beiträge', exact: true })).toHaveAttribute('aria-current', 'page')
  for (const label of ['Vereinsdaten', 'Administrierende', 'Rollen', 'Gruppen', 'Individuelle Felder', 'Benachrichtigungen', 'Beiträge', 'Ehrungen', 'Papierkorb', 'Datenqualität']) {
    await expect(nav.getByRole('button', { name: label, exact: true })).toBeVisible()
  }
})

test('Hauptnavigation zeigt Modulbereiche konsistent und die Seitenleiste ist verbreiterbar', async ({ page }) => {
  const responses: Record<string, unknown> = {
    '/api/auth/session': { email: 'admin@example.invalid', organizationName: 'Testverein', permissions: ['members.read', 'contacts.read', 'communications.read', 'finance.read', 'administration.read'] },
    '/api/version': { version: '1.2.3' },
    '/api/organization/logo': 204,
    '/api/members/table-preference': { visibleColumns: ['firstName', 'lastName', 'status'], sortField: 'lastName', sortDirection: 'asc', pageSize: 25, frozenColumn: null },
    '/api/members': { items: [], totalCount: 0, page: 1, pageSize: 25 },
    '/api/contacts': { items: [], totalCount: 0 },
    '/api/organization': { organizationId: '1', name: 'Testverein', abbreviation: null, legalName: null, address: null, contactEmail: null, timeZone: 'Europe/Berlin', language: 'de', settings: {} },
    '/api/administrators': [],
    '/api/administrators/invitations': [],
    '/api/roles': [],
    '/api/groups': [],
    '/api/custom-fields': [],
    '/api/contributions/groups': [],
    '/api/contributions/external-payers': [],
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
  await page.goto('/?bereich=mitglieder')
  const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
  const topLevel = nav.locator(':scope > a, :scope > button')
  await expect(topLevel.first()).toHaveText('Dashboard')
  await expect(topLevel.nth(1)).toHaveText('Mitglieder')
  await expect(topLevel.last()).toHaveText('Administration')
  await expect(nav.getByText('Bereiche', { exact: true })).toBeVisible()
  const communication = nav.getByRole('button', { name: 'Adressen und Kommunikation', exact: true })
  await expect(communication).toHaveAttribute('aria-expanded', 'false')
  await expect(nav.getByRole('button', { name: 'Adressen', exact: true })).toHaveCount(0)

  const resizer = page.getByRole('separator', { name: 'Breite der Seitenleiste ändern' })
  const sidebar = page.locator('.dt-sidebar-shell')
  await expect(resizer).toHaveAttribute('aria-valuenow', '256')
  await resizer.focus()
  await page.keyboard.press('ArrowRight')
  await expect(resizer).toHaveAttribute('aria-valuenow', '272')
  expect((await sidebar.boundingBox())!.width).toBeGreaterThan(256)
  await page.keyboard.press('End')
  await expect(resizer).toHaveAttribute('aria-valuenow', '480')
  await page.keyboard.press('Home')
  await expect(resizer).toHaveAttribute('aria-valuenow', '200')
  await resizer.dblclick()
  await expect(resizer).toHaveAttribute('aria-valuenow', '256')

  await communication.click()
  await expect(communication).toHaveAttribute('aria-expanded', 'true')
  await nav.getByRole('button', { name: 'Adressen', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Adressen.' })).toBeVisible()
  await expect(communication).toHaveAttribute('aria-expanded', 'true')
  await expect(nav.getByRole('button', { name: 'Adressen', exact: true })).toHaveAttribute('aria-current', 'page')
})
test('Menü gruppiert Mitglieder App, Aufgaben und Online-Aufnahme', async ({ page }) => {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
  const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
  await expect(nav.locator(':scope > a, :scope > button')).toHaveText(['Dashboard', 'Mitglieder', 'Adressen und Kommunikation', 'Termine, Sitzungen und Aufgaben', 'Kurse', 'Mitglieder App', 'Gruppen/Abteilungen', 'Buchhaltung und Finanzen', 'Verbände', 'Administration'])
  await expect(nav.getByRole('button', { name: 'Aufgaben und Chat', exact: true })).toHaveCount(0)
  await expect(nav.locator(':scope > button').filter({ hasText: 'Online-Aufnahme' })).toHaveCount(0)

  const meetings = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
  await meetings.click()
  await expect(nav.locator('#meetings-subnav').getByRole('button')).toHaveText(['Termine', 'Sitzungen & Protokolle', 'Aufgaben', 'Videomeeting', 'Email Logs'])
  await nav.locator('#meetings-subnav').getByRole('button', { name: 'Aufgaben', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Aufgaben.' })).toBeVisible()

  await nav.getByRole('button', { name: 'Mitglieder App', exact: true }).click()
  await expect(nav.locator('#files-subnav').getByRole('button')).toHaveText(['Dateiverwaltung', 'Chat', 'Abstimmungen'])
  await nav.locator('#files-subnav').getByRole('button', { name: 'Chat', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Chat.' })).toBeVisible()
  const appModule = nav.getByRole('button', { name: 'Mitglieder App', exact: true })
  if (await appModule.getAttribute('aria-expanded') !== 'true') await appModule.click()
  await nav.locator('#files-subnav').getByRole('button', { name: 'Abstimmungen', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Abstimmungen.' })).toBeVisible()

  const members = nav.getByRole('button', { name: 'Mitglieder', exact: true })
  if (await members.getAttribute('aria-expanded') !== 'true') await members.click()
  await expect(page.getByRole('heading', { name: 'Mitglieder.' })).toBeVisible()
  await expect(members).toHaveAttribute('aria-expanded', 'true')
  const online = nav.locator('#members-subnav').getByRole('button', { name: 'Online-Aufnahme', exact: true })
  await expect(online).toBeVisible()
  await online.click()
  await expect(nav.locator('#integrations-subnav').getByRole('button')).toHaveText(['Aufnahmeformular', 'Email Logs'])
  await nav.locator('#integrations-subnav').getByRole('button', { name: 'Aufnahmeformular', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Aufnahmeformular.' })).toBeVisible()
  await expect(nav.locator('#integrations-subnav').getByRole('button', { name: 'Aufnahmeformular', exact: true })).toHaveAttribute('aria-current', 'page')
})
