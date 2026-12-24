import type { Page } from '@playwright/test'

/** Kapselt die Navigation zu Terminen und Sitzungen im Administrationsbereich. */
export class MeetingsAdminPage {
  constructor(private readonly page: Page) {}

  /** Öffnet die Terminliste über den Modulbereich in der Hauptnavigation. */
  async openEvents() {
    const nav = this.page.getByRole('navigation', { name: 'Hauptnavigation' })
    const module = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await module.getAttribute('aria-expanded') !== 'true') await module.click()
    await nav.getByRole('button', { name: 'Termine', exact: true }).click()
    await this.page.getByRole('heading', { name: 'Termine.' }).waitFor()
  }

  /** Öffnet die Sitzungsliste über den Modulbereich in der Hauptnavigation. */
  async openMeetings() {
    const nav = this.page.getByRole('navigation', { name: 'Hauptnavigation' })
    const module = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await module.getAttribute('aria-expanded') !== 'true') await module.click()
    await nav.getByRole('button', { name: 'Sitzungen & Protokolle', exact: true }).click()
    await this.page.getByRole('heading', { name: 'Sitzungen & Protokolle.' }).waitFor()
  }
}
