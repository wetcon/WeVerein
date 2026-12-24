import type { Page } from '@playwright/test'

/** Kapselt die Navigation und Mitgliederauswahl der Beitragsverwaltung. */
export class ContributionsPage {
  constructor(private readonly page: Page) {}

  /** Öffnet die Beitragsverwaltung und klappt das Administrationsmenü bei Bedarf auf. */
  async open() {
    const nav = this.page.getByRole('navigation', { name: 'Hauptnavigation' })
    const administration = nav.getByRole('button', { name: 'Administration', exact: true })
    if (await administration.getAttribute('aria-expanded') !== 'true') await administration.click()
    await nav.getByRole('button', { name: 'Beiträge', exact: true }).click()
  }

  /** Sucht und wählt ein Mitglied für die Beitragsverwaltung. */
  async selectMember(name: string) {
    await this.page.getByLabel('Mitglied suchen').fill(name.split(' ')[0])
    await this.page.getByRole('button', { name: 'Mitglieder suchen' }).click()
    await this.page.getByRole('combobox', { name: 'Mitglied', exact: true }).selectOption({ label: name })
    await this.page.getByRole('region', { name: 'Zugeordnete Beitragsgruppen' }).waitFor()
  }
}
