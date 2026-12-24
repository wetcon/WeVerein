import { expect, test as base } from '@playwright/test'

export const test = base.extend<{ seeded: void }>({
  seeded: [async ({ request }, use) => {
    await expect.poll(async () => {
      try {
        return (await request.get('/api/testdata/ready')).status()
      } catch {
        return 0
      }
    }, { timeout: 30_000 }).toBe(200)
    const response = await request.post('/api/testdata/reset')
    const body = response.ok() ? '' : await response.text()
    expect(response.ok(), `Testdaten konnten nicht zurückgesetzt werden: ${body}`).toBeTruthy()
    await use()
  }, { auto: true }],
})

export { expect }
