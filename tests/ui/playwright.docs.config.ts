import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './docs',
  testMatch: '**/*.shots.ts',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  timeout: 300_000,
  use: {
    baseURL: process.env.UI_TEST_BASE_URL ?? 'http://localhost:5173',
    viewport: { width: 1440, height: 900 },
    deviceScaleFactor: 2,
    locale: 'de-DE',
    timezoneId: 'Europe/Berlin',
    colorScheme: 'light',
    animations: 'disabled',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})
