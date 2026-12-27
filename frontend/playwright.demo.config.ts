import { defineConfig } from '@playwright/test'
import regression from './playwright.config'

export default defineConfig({
  ...regression,
  testDir: './tests/demo',
  outputDir: '../artifacts/playwright-demo',
  workers: 1,
})
