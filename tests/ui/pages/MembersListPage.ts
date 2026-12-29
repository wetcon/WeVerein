import type { Locator, Page } from '@playwright/test'

export class MembersListPage {
  constructor(private readonly page: Page) {}

  async signIn(email = 'admin@example.invalid', heading = 'Mitglieder.') {
    await this.page.goto('/?bereich=mitglieder')
    await this.page.getByLabel('E-Mail-Adresse').fill(email)
    await this.page.getByLabel('Passwort').fill('TestPassword123!')
    await this.page.getByRole('button', { name: 'Anmelden' }).click()
    await this.page.getByRole('heading', { name: heading }).waitFor()
  }

  async search(searchTerm: string) {
    await this.closeFilters()
    await this.page.getByLabel('Mitglieder durchsuchen').fill(searchTerm)
    await this.page.getByLabel('Mitglieder durchsuchen').press('Enter')
  }

  /** Öffnet den gemeinsamen aufklappbaren Bereich „Filter und Spalten“. */
  async openFilters() {
    const summary = this.page.locator('.member-filter-panel__summary')
    if (await summary.getAttribute('aria-expanded') !== 'true') await summary.click()
  }

  /** Klappt den Bereich „Filter und Spalten“ ein. */
  async closeFilters() {
    const summary = this.page.locator('.member-filter-panel__summary')
    if (await summary.getAttribute('aria-expanded') === 'true') await summary.click()
  }

  memberRow(name: string): Locator {
    return this.page.getByRole('row', { name: new RegExp(name) })
  }

  profileLink(name: string): Locator {
    return this.memberRow(name).getByRole('link', { name: /^Profil öffnen/ })
  }

  async openProfile(name: string) {
    await this.profileLink(name).click()
    await this.page.getByRole('region', { name: 'Mitgliederprofil' }).waitFor()
  }
}
