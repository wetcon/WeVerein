import type { Page } from '@playwright/test'

/** Kapselt die Dateiauswahl und das Öffnen der DFBNet-Vorschau. */
export class DfbNetPreviewPage {
  /** Verwendet die aktuelle Browserseite für die Vorschau. */
  constructor(private readonly page: Page) {}

  /** Öffnet die Vorschau und lädt eine synthetische CSV-Datei hoch. */
  async preview(csv: string) {
    await this.page.getByRole('button', { name: 'Import', exact: true }).click()
    await this.page.getByLabel('DFBNet-CSV-Datei').setInputFiles({
      name: 'beispiel.csv', mimeType: 'text/csv', buffer: Buffer.from(csv, 'utf8'),
    })
    await this.page.getByRole('button', { name: 'Vorschau erstellen' }).click()
  }
}
