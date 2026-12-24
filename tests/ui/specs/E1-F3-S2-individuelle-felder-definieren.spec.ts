import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test('Individuelles Pflichtfeld mit Portal-Sichtbarkeit anlegen', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Individuelle Felder', exact: true }).click()

  await page.getByLabel('Bezeichnung').fill('Mitgliedsnummer')
  await page.getByLabel('Pflichtfeld').check()
  await page.getByLabel('Im Mitgliederbereich sichtbar').check()
  await page.getByRole('button', { name: 'Feld anlegen', exact: true }).click()

  const fieldRow = page.getByRole('row', { name: /Mitgliedsnummer/ })
  await expect(fieldRow).toContainText('Ja')
  await expect(fieldRow).toContainText('Sichtbar')
})
