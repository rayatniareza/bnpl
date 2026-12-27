import { defineConfig } from '@playwright/test'
import { fileURLToPath } from 'node:url'
import { apiOrigin, previewPorts, widths } from './tests/visual/settings'

export default defineConfig({
  testDir: './tests/visual',
  outputDir: '../artifacts/playwright-visual-refinements',
  reporter: 'list',
  workers: 2,
  use: {
    browserName: 'chromium',
    channel: 'chrome',
    locale: 'fa-IR',
    timezoneId: 'Asia/Tehran',
    deviceScaleFactor: 1,
    serviceWorkers: 'block',
    colorScheme: 'light',
    contextOptions: { reducedMotion: 'reduce' },
    trace: 'off',
    screenshot: 'off',
    video: 'off',
  },
  projects: widths.map(width => ({
    name: `chrome-${width}`,
    use: { viewport: { width, height: 900 } },
  })),
  webServer: Object.entries(previewPorts).map(([app, port]) => {
    const outDir = `../../../artifacts/visual-build/${app}`
    return {
      name: `visual-${app}`,
      command: `corepack pnpm exec vite build --outDir ${outDir} --emptyOutDir && corepack pnpm exec vite preview --outDir ${outDir} --host 127.0.0.1 --port ${port} --strictPort`,
      cwd: fileURLToPath(new URL(`./apps/${app}/`, import.meta.url)),
      env: { VITE_API_URL: apiOrigin, VITE_BASE_PATH: '/' },
      url: `http://127.0.0.1:${port}/`,
      reuseExistingServer: false,
      timeout: 120_000,
    }
  }),
})
