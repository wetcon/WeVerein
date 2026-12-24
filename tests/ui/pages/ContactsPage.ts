import type { Page } from '@playwright/test'

/** Kapselt die Navigation und Filter des Adressbuchs. */
export class ContactsPage {
  constructor(private readonly page: Page) {}

  /** Öffnet das Adressbuch über den Modulpunkt Adressen und Kommunikation in der Hauptnavigation. */
  async open() {
    const nav = this.page.getByRole('navigation', { name: 'Hauptnavigation' })
    const communication = nav.getByRole('button', { name: 'Adressen und Kommunikation', exact: true })
    if (await communication.getAttribute('aria-expanded') !== 'true') await communication.click()
    await nav.getByRole('button', { name: 'Adressen', exact: true }).click()
  }

  /** Wendet die ausgewählten Kontaktfilter an. */
  async filter(name: string, type: string, email: string) {
    const filters = this.page.getByRole('region', { name: 'Kontakte filtern' })
    await filters.getByLabel('Name', { exact: true }).fill(name)
    await filters.getByLabel('Kontaktart').selectOption(type)
    await filters.getByLabel('E-Mail').fill(email)
    await filters.getByRole('button', { name: 'Filtern' }).click()
  }
}
