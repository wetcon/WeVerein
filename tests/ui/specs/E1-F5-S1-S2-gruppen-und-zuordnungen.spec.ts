import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { GroupsAdminPage } from '../pages/GroupsAdminPage'

test('Mitglied einer Gruppe zuordnen und Löschkonflikt bestätigen', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()

  await page.getByLabel('Gruppenname').fill('Vorstand')
  await page.getByLabel('Beschreibung').fill('Gewählte Vereinsleitung')
  await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Zuordnungen: Vorstand' })).toBeVisible()

  await page.getByLabel('Mitglied suchen').fill('Ada')
  await page.getByRole('button', { name: 'Mitglieder suchen' }).click()
  await page.getByLabel('Zuordnungsperson').selectOption({ label: 'Ada Lovelace' })
  await page.getByRole('button', { name: 'Zuordnen' }).click()
  await expect(page.getByRole('row', { name: /Ada Lovelace/ })).toBeVisible()
  await expect(page.getByRole('row', { name: /Ada Lovelace/ }).getByRole('button', { name: 'Ada Lovelace' })).toBeVisible()
  await expect(page.getByRole('row', { name: /Ada Lovelace/ })).toContainText('gültig ab')

  const groups = new GroupsAdminPage(page)
  const groupCard = await groups.openActions('Vorstand')
  await groupCard.getByRole('button', { name: 'Löschen' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: 'Gruppe löschen' }).click()
  await expect(page.getByRole('alert')).toContainText('Diese Gruppe hat Zuordnungen.')
  await dialog.getByRole('button', { name: 'Gruppe und Zuordnungen verschieben' }).click()

  await expect(page.getByRole('status')).toContainText('Die Gruppe wurde in den Papierkorb verschoben.')
  await expect(groups.card('Vorstand')).toHaveCount(0)
})

test('Gruppe mit zugewiesenen Beiträgen nicht löschen', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  const contributionResponse = await page.request.post('/api/contributions/groups', {
    data: { name: 'Jugendbeitrag', annualAmount: 60, currency: 'EUR', entryRule: 'FullYear', isActive: true, scope: 'Group' },
  })
  expect(contributionResponse.ok()).toBeTruthy()
  const contribution = await contributionResponse.json() as { contributionGroupId: string }
  const groupResponse = await page.request.post('/api/groups', {
    data: { name: 'Jugend', description: 'Jugendabteilung', isActive: true, contributionGroupIds: [contribution.contributionGroupId] },
  })
  expect(groupResponse.ok()).toBeTruthy()

  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  const groups = new GroupsAdminPage(page)
  const groupCard = groups.card('Jugend')
  await expect(groupCard).toContainText('Jugendbeitrag')
  await groups.openActions('Jugend')
  await groupCard.getByRole('button', { name: 'Löschen' }).click()
  const dialog = page.getByRole('dialog', { name: 'Gruppe löschen' })
  await dialog.getByRole('button', { name: 'Gruppe löschen' }).click()
  await expect(page.getByRole('alert')).toContainText('Die Gruppe hat zugewiesene Beiträge und kann nicht gelöscht werden.')
  await dialog.getByRole('button', { name: 'Abbrechen' }).click()
  await expect(groups.card('Jugend')).toBeVisible()
})

test('Mehrere Gruppenbeiträge einer Gruppe zuordnen', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  for (const name of ['Beitrag A', 'Beitrag B']) {
    const response = await page.request.post('/api/contributions/groups', {
      data: { name, annualAmount: 60, currency: 'EUR', entryRule: 'FullYear', isActive: true, scope: 'Group' },
    })
    expect(response.ok()).toBeTruthy()
  }
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  await page.getByLabel('Gruppenname').fill('Fußball')
  await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
  const groups = new GroupsAdminPage(page)
  const footballCard = groups.card('Fußball')
  await expect(footballCard).toBeVisible()
  await groups.openActions('Fußball')
  await footballCard.getByRole('button', { name: 'Bearbeiten' }).click()
  await page.getByRole('checkbox', { name: 'Beitrag A' }).check()
  await page.getByRole('checkbox', { name: 'Beitrag B' }).check()
  await page.getByRole('button', { name: 'Gruppe speichern' }).click()
  await expect(groups.card('Fußball')).toContainText('Beitrag A')
  await expect(groups.card('Fußball')).toContainText('Beitrag B')

  await page.getByLabel('Gruppenname').fill('Tennis')
  await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
  const tennisCard = groups.card('Tennis')
  await expect(tennisCard).toBeVisible()
  await groups.openActions('Tennis')
  await tennisCard.getByRole('button', { name: 'Bearbeiten' }).click()
  await page.getByRole('checkbox', { name: 'Beitrag B' }).check()
  await page.getByRole('button', { name: 'Gruppe speichern' }).click()
  await expect(groups.card('Tennis')).toContainText('Beitrag B')
  await expect(groups.card('Fußball')).toContainText('Beitrag A')
  await expect(groups.card('Fußball')).not.toContainText('Beitrag B')
})

test('Mitglied im Profil einer Gruppe zuordnen und Gruppen anzeigen', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  await page.getByLabel('Gruppenname').fill('Jugend')
  await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()

  await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
  await members.search('Ada')
  await members.openProfile('Ada Lovelace')
  const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
  await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()
  await profile.getByLabel('Gruppe auswählen').selectOption({ label: 'Jugend' })
  await profile.getByRole('button', { name: 'Gruppe zuordnen', exact: true }).click()
  await expect(profile).toContainText('Gruppe wurde zugeordnet.')
  await expect(profile.locator('.membership-history li').filter({ hasText: 'Jugend' })).toBeVisible()
})

/** Prüft Vorschlag, ausdrückliche Übernahme und Anzeige des BLSV-Spartenkennzeichens (AK 25, 27, 28, 29). */
test('BLSV-Spartenkennzeichen vorschlagen und speichern', async ({ page }) => {
  await new MembersListPage(page).signIn()
  expect((await page.request.post('/api/groups', { data: { name: 'Fußball Jugend' } })).ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()

  const groups = new GroupsAdminPage(page)
  const card = groups.card('Fußball Jugend')
  await expect(card).toContainText('BLSV-Sparte')
  await expect(card.locator('dd', { hasText: /^09$/ })).toHaveCount(0)
  await groups.openActions('Fußball Jugend')
  await card.getByRole('button', { name: 'Bearbeiten' }).click()
  await page.getByRole('button', { name: 'Vorschlag 09 übernehmen' }).click()
  await expect(page.getByLabel('BLSV-Spartenkennzeichen')).toHaveValue('09')
  await page.getByRole('button', { name: 'Gruppe speichern' }).click()
  await expect(groups.card('Fußball Jugend').locator('dd', { hasText: /^09$/ })).toBeVisible()
})

/** Prüft das Kennzeichen für verbandsmeldungsrelevante Abteilungen (AK 30, 31). */
test('Gruppe als verbandsmeldungsrelevant markieren und wieder entfernen', async ({ page }) => {
  await new MembersListPage(page).signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  const groups = new GroupsAdminPage(page)
  await expect(groups.card('Hauptverein')).toContainText('Verbandsmeldung')
  await page.getByLabel('Gruppenname').fill('Vorstandschaft')
  const relevant = page.getByRole('checkbox', { name: 'Relevant für Verbandsmeldung' })
  await relevant.uncheck()
  await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
  const card = groups.card('Vorstandschaft')
  await expect(card).toBeVisible()
  await groups.openActions('Vorstandschaft')
  await card.getByRole('button', { name: 'Bearbeiten' }).click()
  await expect(relevant).not.toBeChecked()
  await relevant.check()
  await page.getByRole('button', { name: 'Gruppe speichern' }).click()
  await groups.openActions('Vorstandschaft')
  await card.getByRole('button', { name: 'Bearbeiten' }).click()
  await expect(relevant).toBeChecked()
})

/** Prüft die Kartenansicht der Gruppenliste auf schmalen Fenstern ohne horizontales Scrollen der Seite. */
test('Gruppenliste zeigt auf schmalen Fenstern Karten ohne horizontales Scrollen', async ({ page }) => {
  await new MembersListPage(page).signIn()
  expect((await page.request.post('/api/groups', { data: { name: 'Kartenfußball', description: 'Fußballabteilung', sportDivisionCode: '09' } })).ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  await page.setViewportSize({ width: 390, height: 800 })

  const card = page.locator('.admin-group-card').filter({ hasText: 'Kartenfußball' })
  await expect(card).toBeVisible()
  await expect(card).toContainText('Fußballabteilung')
  await expect(card).toContainText('09')
  await expect(card.locator('.admin-group-card__controls').getByRole('button', { name: 'Zuordnungen (anzeigen)' })).toBeVisible()
  await card.getByRole('button', { name: 'Zuordnungen (anzeigen)' }).click()
  await expect(page.getByRole('heading', { name: 'Zuordnungen: Kartenfußball' })).toBeVisible()
  await expect(card.getByRole('button', { name: 'Zuordnungen (0)' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390)
  await card.getByLabel('Weitere Aktionen für Kartenfußball').click()
  await expect(card.locator('.admin-group-menu__list')).toBeVisible()
  await card.getByRole('button', { name: 'Bearbeiten' }).click()
  await expect(page.getByRole('heading', { name: 'Gruppe bearbeiten' })).toBeVisible()
  await page.setViewportSize({ width: 1440, height: 800 })
  await expect(page.locator('.admin-group-card').filter({ hasText: 'Kartenfußball' })).toBeVisible()
})
