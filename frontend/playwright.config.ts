import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir: './tests/e2e',
  outputDir: '../artifacts/playwright',
  preserveOutput: 'never',
  reporter: 'list',
  use: {
    browserName: 'chromium',
    channel: process.env.PLAYWRIGHT_CHANNEL || undefined,
    locale: 'fa-IR',
    timezoneId: 'Asia/Tehran',
    // Login, CSRF, private documents and employee imports must not become automatic artifacts.
    trace: 'off',
    screenshot: 'off',
    video: 'off',
    actionTimeout: 30000,
  },
  // 002 J and 003 F restart the shared development API.
  workers: 1,
  timeout: 360000,
  expect: { timeout: 30000 },
})
