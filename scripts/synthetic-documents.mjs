import { chromium } from '@playwright/test'
import { mkdir } from 'node:fs/promises'

const directory = 'artifacts/synthetic'
await mkdir(directory, { recursive: true })
const browser = await chromium.launch({ channel: process.env.PLAYWRIGHT_CHANNEL || undefined })
try {
  const page = await browser.newPage({ viewport: { width: 720, height: 440 } })
  for (const side of ['front', 'back']) {
    await page.setContent(`<body style="background:#0f2942;color:white;display:grid;place-items:center;font:32px sans-serif">
      <strong>RY TEST / ${side.toUpperCase()}</strong><div lang="fa" dir="rtl">تصویر آزمایشی، فاقد اعتبار</div>
      <small>SYNTHETIC DOCUMENT</small></body>`)
    await page.screenshot({ path: `${directory}/${side}.png` })
  }
} finally {
  await browser.close()
}
