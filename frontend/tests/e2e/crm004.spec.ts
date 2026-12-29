import { expect, test, type BrowserContext } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { isAbsolute } from 'node:path'
import { api, url } from './browser'
import { endpoint } from './onboarding'

// Opt-in only: externally provision an isolated, resettable local database and two
// authenticated storage states outside the repository. Never use real customer data.
const enabled = process.env.RY_CRM004_E2E === 'isolated-local-synthetic'
const value = (name: string) => {
  const result = process.env[name]
  if (!result) throw new Error(`CRM004 fixture prerequisite missing: ${name}`)
  return result
}
const guid = (name: string) => {
  const result = value(name)
  if (!/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(result)) throw new Error(`CRM004 fixture ${name} must be a UUID`)
  return result
}
const state = (name: string) => {
  const result = value(name)
  if (!isAbsolute(result)) throw new Error(`CRM004 fixture ${name} must be an absolute storage-state path`)
  return result
}
function localOnly() {
  if (process.env.RY_E2E_HTTP_ORIGIN) throw new Error('CRM004 requires the isolated loopback topology')
  for (const address of [api, url('backoffice')]) {
    const parsed = new URL(address)
    if (!['localhost', '127.0.0.1', '[::1]'].includes(parsed.hostname) || !['http:', 'https:'].includes(parsed.protocol))
      throw new Error('CRM004 requires loopback-only API and Backoffice URLs')
  }
}
async function read(context: BrowserContext, path: string) {
  return context.request.get(endpoint(path), { headers: { Origin: new URL(url('backoffice')).origin } })
}
async function post(context: BrowserContext, path: string, data: object) {
  const csrf = await read(context, '/auth/admin/csrf')
  expect(csrf.status()).toBe(200)
  const { token } = await csrf.json() as { token: string }
  return context.request.post(endpoint(path), {
    headers: { Origin: new URL(url('backoffice')).origin, 'X-CSRF-TOKEN': token, 'Idempotency-Key': randomUUID() }, data,
  })
}
async function blockExternalRequests(context: BrowserContext) {
  await context.route('**/*', async route => {
    const target = new URL(route.request().url())
    if (!['http:', 'https:'].includes(target.protocol) || !['localhost', '127.0.0.1', '[::1]'].includes(target.hostname)) {
      await route.abort('blockedbyclient')
      return
    }
    await route.continue()
  })
}

test.describe('CRM004 isolated support workspace', () => {
  test.skip(!enabled, 'Set RY_CRM004_E2E=isolated-local-synthetic after provisioning the isolated fixtures')

  test('agent creates, claims and replies with separate public and internal content', async ({ browser }) => {
    localOnly()
    const customer = guid('RY_CRM004_CUSTOMER_ID')
    const category = value('RY_CRM004_CATEGORY_CODE')
    const context = await browser.newContext({ storageState: state('RY_CRM004_AGENT_STATE'), locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
    try {
      await blockExternalRequests(context)
      const me = await read(context, '/auth/admin/me')
      expect(me.status()).toBe(200)
      const actor = (await me.json()).id as string
      const page = await context.newPage()
      await page.goto(`${url('backoffice')}/crm`)
      await expect(page.locator('main')).toBeVisible()
      for (const [path, heading] of [
        ['/crm/tickets', 'همه درخواست‌ها'],
        ['/crm/tickets/mine', 'درخواست‌های من'],
        ['/crm/tickets/unassigned', 'درخواست‌های بدون مسئول'],
      ]) {
        await page.goto(`${url('backoffice')}${path}`)
        await expect(page.getByRole('heading', { name: heading, exact: true })).toBeVisible()
      }
      await page.goto(`${url('backoffice')}/crm/tickets/new`)
      await page.getByLabel('شناسه مشتری', { exact: true }).fill(customer)
      await page.getByRole('button', { name: 'بررسی مشتری', exact: true }).click()
      await expect(page.getByText('شماره مشتری', { exact: false }).first()).toBeVisible()
      const marker = randomUUID()
      const subject = `درخواست آزمایشی ${marker}`
      const publicText = `پاسخ عمومی آزمایشی ${marker}`
      const privateText = `یادداشت داخلی آزمایشی ${marker}`
      await page.getByLabel('موضوع', { exact: true }).fill(subject)
      await page.getByLabel('دسته‌بندی', { exact: true }).selectOption(category)
      await page.getByLabel('متن درخواست', { exact: true }).fill('متن اولیه آزمایشی')
      const createdResponse = page.waitForResponse(r => r.url().endsWith('/admin/crm/tickets') && r.request().method() === 'POST')
      await page.getByRole('button', { name: 'ثبت درخواست', exact: true }).click()
      const created = await createdResponse
      expect(created.ok()).toBe(true)
      const receipt = await created.json() as { id: string; reference: string }
      await expect(page).toHaveURL(new RegExp(`/crm/tickets/${receipt.id}$`))
      await expect(page.getByText(receipt.reference, { exact: true }).first()).toBeVisible()
      const claimResponse = page.waitForResponse(r => r.url().endsWith(`/tickets/${receipt.id}/assignment`) && r.request().method() === 'POST')
      await page.getByRole('button', { name: 'برداشتن تیکت', exact: true }).click()
      expect((await claimResponse).ok()).toBe(true)
      await page.getByLabel('پاسخ عمومی', { exact: true }).fill(publicText)
      const replyResponse = page.waitForResponse(r => r.url().endsWith(`/tickets/${receipt.id}/messages`) && r.request().method() === 'POST')
      await page.getByRole('button', { name: 'ارسال پاسخ عمومی', exact: true }).click()
      expect((await replyResponse).ok()).toBe(true)
      await page.getByLabel('یادداشت داخلی', { exact: true }).fill(privateText)
      const noteResponse = page.waitForResponse(r => r.url().endsWith(`/tickets/${receipt.id}/internal-notes`) && r.request().method() === 'POST')
      await page.getByRole('button', { name: 'ثبت یادداشت داخلی', exact: true }).click()
      expect((await noteResponse).ok()).toBe(true)
      const transition = async (label: string, reason?: string, message?: string, code?: string) => {
        await page.getByLabel('اقدام وضعیت', { exact: true }).selectOption({ label })
        if (reason) await page.getByLabel('دلیل تغییر وضعیت', { exact: true }).fill(reason)
        if (message) await page.getByLabel('پیام عمومی تغییر وضعیت', { exact: true }).fill(message)
        if (code) await page.getByLabel('کد نتیجه', { exact: true }).fill(code)
        if (label === 'بستن درخواست') await page.getByRole('checkbox', { name: 'تغییر نهایی وضعیت را تأیید می‌کنم' }).check()
        const response = page.waitForResponse(r => r.url().endsWith(`/tickets/${receipt.id}/transitions`) && r.request().method() === 'POST')
        await page.getByRole('button', { name: 'ثبت تغییر وضعیت', exact: true }).click()
        expect((await response).ok()).toBe(true)
      }
      await transition('پذیرش اولیه')
      await transition('شروع رسیدگی')
      await transition('حل درخواست', undefined, 'پاسخ نهایی آزمایشی', 'test_resolved')
      await transition('بستن درخواست', 'پایان رسیدگی آزمایشی')
      await page.reload()
      await expect(page.getByText(publicText, { exact: true })).toBeVisible()
      await expect(page.getByText(privateText, { exact: true })).toBeVisible()
      const base = `/admin/crm/tickets/${receipt.id}`
      const detail = await read(context, base)
      expect(detail.status()).toBe(200)
      expect(await detail.json()).toMatchObject({ customerId: customer, subject, assigneeId: actor, status: 'Closed' })
      const messages = await read(context, `${base}/messages`)
      const notes = await read(context, `${base}/internal-notes`)
      expect(messages.status()).toBe(200)
      expect(notes.status()).toBe(200)
      const publicBody = JSON.stringify(await messages.json())
      const privateBody = JSON.stringify(await notes.json())
      expect(publicBody).toContain(publicText)
      expect(publicBody).not.toContain(privateText)
      expect(privateBody).toContain(privateText)
      expect(privateBody).not.toContain(publicText)
      await page.goto(`${url('backoffice')}/crm/tickets/mine`)
      await expect(page.getByText(receipt.reference, { exact: true }).first()).toBeVisible()
    } finally {
      await context.close()
    }
  })

  test('cross-scope access and public/internal note isolation', async ({ browser }) => {
    localOnly()
    const ticket = guid('RY_CRM004_TICKET_ID')
    const foreign = guid('RY_CRM004_FOREIGN_TICKET_ID')
    expect(ticket).not.toBe(foreign)
    const marker = value('RY_CRM004_NOTE_MARKER')
    const privileged = await browser.newContext({ storageState: state('RY_CRM004_AGENT_STATE') })
    const limited = await browser.newContext({ storageState: state('RY_CRM004_LIMITED_STATE') })
    try {
      await Promise.all([blockExternalRequests(privileged), blockExternalRequests(limited)])
      const [agentMe, limitedMe] = await Promise.all([read(privileged, '/auth/admin/me'), read(limited, '/auth/admin/me')])
      expect(agentMe.status()).toBe(200)
      expect(limitedMe.status()).toBe(200)
      expect((await agentMe.json()).id).not.toBe((await limitedMe.json()).id)
      const base = `/admin/crm/tickets/${ticket}`
      const detail = await read(privileged, base)
      expect(detail.status()).toBe(200)
      const { reference, version } = await detail.json() as { reference: string; version: number }
      expect(reference).toMatch(/^TKT-/)
      expect((await read(limited, base)).status()).toBe(200)
      const notes = await read(privileged, `${base}/internal-notes`)
      expect(notes.status()).toBe(200)
      expect((await notes.json()).items.some((item: { body: string }) => item.body === marker)).toBe(true)
      const publicMessages = await read(limited, `${base}/messages`)
      expect(publicMessages.status()).toBe(200)
      expect(JSON.stringify(await publicMessages.json())).not.toContain(marker)
      expect((await read(limited, `${base}/internal-notes`)).status()).toBe(403)
      expect((await post(limited, `${base}/internal-notes`, { body: 'یادداشت آزمایشی ممنوع', version })).status()).toBe(403)
      expect((await read(privileged, `/admin/crm/tickets/${foreign}`)).status()).toBe(404)
      expect((await read(privileged, `/admin/crm/tickets/${foreign}/messages`)).status()).toBe(404)
      expect((await post(privileged, `/admin/crm/tickets/${foreign}/messages`, { body: 'پاسخ آزمایشی ممنوع', version: 1 })).status()).toBe(404)
      const page = await limited.newPage()
      await page.goto(`${url('backoffice')}/crm/tickets/${ticket}`)
      await expect(page.getByText(reference, { exact: true }).first()).toBeVisible()
      await expect(page.getByText(marker, { exact: true })).toHaveCount(0)
      await expect(page.getByLabel('یادداشت داخلی', { exact: true })).toHaveCount(0)
      const agentPage = await privileged.newPage()
      const foreignRead = agentPage.waitForResponse(r => r.url().endsWith(`/admin/crm/tickets/${foreign}`) && r.request().method() === 'GET')
      await agentPage.goto(`${url('backoffice')}/crm/tickets/${foreign}`)
      expect((await foreignRead).status()).toBe(404)
    } finally {
      await Promise.all([privileged.close(), limited.close()])
    }
  })
})
