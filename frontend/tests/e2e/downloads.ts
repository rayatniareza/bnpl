import { expect, type Locator, type Page } from '@playwright/test'
import { buffer } from 'node:stream/consumers'

export async function consume(page: Page, trigger: Locator) {
  const [download] = await Promise.all([page.waitForEvent('download'), trigger.click()])
  expect(download.suggestedFilename()).toMatch(/\.xlsx$/)
  const stream = await download.createReadStream()
  try {
    return await buffer(stream)
  } finally {
    await download.delete()
  }
}
