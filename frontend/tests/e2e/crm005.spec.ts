import { expect, test, type BrowserContext } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { realpathSync } from 'node:fs'
import { isAbsolute, relative, resolve } from 'node:path'
import { api, url } from './browser'
import { endpoint } from './onboarding'

// Only pre-provisioned, approved synthetic identities and a resettable local database.
// Storage states are credentials: keep them outside the repository and artifacts.
const enabled = process.env.RY_CRM005_E2E === 'isolated-local-synthetic'
const value = (name: string) => {
  const result = process.env[name]
  if (!result) throw new Error(`CRM005 fixture prerequisite missing: ${name}`)
  return result
}
const state = (name: string) => {
  const path = value(name)
  if (!isAbsolute(path)) throw new Error(`CRM005 fixture ${name} must be an absolute storage-state path`)
  const real = realpathSync(path)
  const fromRoot = relative(realpathSync(resolve('.')), real)
  if (!fromRoot.startsWith('..') && !isAbsolute(fromRoot)) throw new Error(`CRM005 fixture ${name} must be outside the repository`)
  return real
}
function localOnly() {
  if (process.env.RY_E2E_HTTP_ORIGIN) throw new Error('CRM005 requires the isolated loopback topology')
  for (const address of [api, url('customer'), url('backoffice')]) {
    const parsed = new URL(address)
    if (!['localhost', '127.0.0.1', '[::1]'].includes(parsed.hostname) || !['http:', 'https:'].includes(parsed.protocol))
      throw new Error('CRM005 requires loopback-only API, Customer and Backoffice URLs')
  }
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
async function read(context: BrowserContext, path: string, app: 'customer' | 'backoffice') {
  return context.request.get(endpoint(path), { headers: { Origin: new URL(url(app)).origin }, maxRedirects: 0 })
}

test.describe('CRM005 isolated customer support', () => {
  test.skip(!enabled, 'Set RY_CRM005_E2E=isolated-local-synthetic after provisioning isolated fixtures')

  test('customer and agent exchange public messages while notes stay private', async ({ browser }) => {
    localOnly()
    const customerState = state('RY_CRM005_CUSTOMER_STATE')
    const foreignState = state('RY_CRM005_FOREIGN_CUSTOMER_STATE')
    const agentState = state('RY_CRM005_AGENT_STATE')
    expect(new Set([customerState, foreignState, agentState]).size).toBe(3)
    const customer = await browser.newContext({ storageState: customerState, locale: 'fa-IR', timezoneId: 'Asia/Tehran', serviceWorkers: 'block' })
    const foreign = await browser.newContext({ storageState: foreignState, locale: 'fa-IR', timezoneId: 'Asia/Tehran', serviceWorkers: 'block' })
    const agent = await browser.newContext({ storageState: agentState, locale: 'fa-IR', timezoneId: 'Asia/Tehran', serviceWorkers: 'block' })
    try {
      await Promise.all([blockExternalRequests(customer), blockExternalRequests(foreign), blockExternalRequests(agent)])
      const [customerProfile, foreignProfile, agentMe] = await Promise.all([
        read(customer, '/customers/me', 'customer'), read(foreign, '/customers/me', 'customer'), read(agent, '/auth/admin/me', 'backoffice'),
      ])
      expect(customerProfile.status()).toBe(200)
      expect(foreignProfile.status()).toBe(200)
      expect(agentMe.status()).toBe(200)
      const firstProfile = await customerProfile.json() as { id: string; kycStatus: string }
      const secondProfile = await foreignProfile.json() as { id: string; kycStatus: string }
      expect(firstProfile.kycStatus).toBe('Approved')
      expect(secondProfile.kycStatus).toBe('Approved')
      expect(firstProfile.id).not.toBe(secondProfile.id)

      const marker = randomUUID()
      const initial = `پیام اولیه آزمایشی ${marker}`
      const publicReply = `پاسخ عمومی آزمایشی ${marker}`
      const privateNote = `یادداشت داخلی آزمایشی ${marker}`
      const customerReply = `پاسخ مشتری آزمایشی ${marker}`
      const page = await customer.newPage()
      await page.goto(`${url('customer')}/profile`)
      await page.getByRole('link', { name: 'پشتیبانی', exact: true }).click()
      await expect(page).toHaveURL(`${url('customer')}/profile/support`)
      await page.getByRole('link', { name: 'گفت‌وگوی جدید', exact: true }).click()
      await page.getByLabel('پیام شما', { exact: true }).fill(initial)
      const creation = page.waitForResponse(r => r.url().endsWith('/customers/me/support/conversations') && r.request().method() === 'POST')
      await page.getByRole('button', { name: 'ارسال پیام', exact: true }).click()
      const created = await creation
      expect(created.ok()).toBe(true)
      const conversation = await created.json() as { id: string; reference: string }
      expect(conversation.id).toMatch(/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i)
      await expect(page).toHaveURL(`${url('customer')}/profile/support/${conversation.id}`)
      await expect(page.getByText(initial, { exact: true })).toBeVisible()

      // Replay the exact UI operation with its original valid key and body.
      const original = created.request()
      const headers = await original.allHeaders()
      expect(headers['idempotency-key']).toMatch(/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i)
      const { 'x-csrf-token': csrf, 'idempotency-key': operationKey } = headers
      if (!csrf || !operationKey) throw new Error('Customer operation did not include required headers')
      const replay = await customer.request.post(endpoint('/customers/me/support/conversations'), {
        headers: { Origin: new URL(url('customer')).origin, 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': operationKey },
        data: original.postDataJSON(), maxRedirects: 0,
      })
      expect(replay.ok()).toBe(true)
      expect((await replay.json()).id).toBe(conversation.id)
      const base = `/customers/me/support/conversations/${conversation.id}`
      const initialMessages = await read(customer, `${base}/messages`, 'customer')
      expect(initialMessages.status()).toBe(200)
      expect((await initialMessages.json()).items.filter((item: { body: string }) => item.body === initial)).toHaveLength(1)
      expect((await read(foreign, base, 'customer')).status()).toBe(404)
      expect((await read(foreign, `${base}/messages`, 'customer')).status()).toBe(404)

      const office = await agent.newPage()
      await office.goto(`${url('backoffice')}/crm/tickets`)
      await office.getByLabel('شماره درخواست', { exact: true }).fill(conversation.reference)
      await office.getByRole('button', { name: 'اعمال فیلترها', exact: true }).click()
      await office.getByRole('link', { name: conversation.reference, exact: true }).click()
      await expect(office).toHaveURL(`${url('backoffice')}/crm/tickets/${conversation.id}`)
      await expect(office.getByText(initial, { exact: true })).toBeVisible()
      const claim = office.waitForResponse(r => r.url().endsWith(`/tickets/${conversation.id}/assignment`) && r.request().method() === 'POST')
      await office.getByRole('button', { name: 'برداشتن تیکت', exact: true }).click()
      expect((await claim).ok()).toBe(true)
      await office.getByLabel('پاسخ عمومی', { exact: true }).fill(publicReply)
      const sent = office.waitForResponse(r => r.url().endsWith(`/tickets/${conversation.id}/messages`) && r.request().method() === 'POST')
      await office.getByRole('button', { name: 'ارسال پاسخ عمومی', exact: true }).click()
      expect((await sent).ok()).toBe(true)
      await office.getByLabel('یادداشت داخلی', { exact: true }).fill(privateNote)
      const note = office.waitForResponse(r => r.url().endsWith(`/tickets/${conversation.id}/internal-notes`) && r.request().method() === 'POST')
      await office.getByRole('button', { name: 'ثبت یادداشت داخلی', exact: true }).click()
      expect((await note).ok()).toBe(true)
      await page.reload()
      await expect(page.getByText(publicReply, { exact: true })).toBeVisible()
      await expect(page.getByText(privateNote, { exact: true })).toHaveCount(0)
      const messages = await read(customer, `${base}/messages`, 'customer')
      expect(messages.status()).toBe(200)
      const publicPayload = JSON.stringify(await messages.json())
      expect(publicPayload).toContain(publicReply)
      expect(publicPayload).not.toContain(privateNote)
      await page.getByLabel('پیام شما', { exact: true }).fill(customerReply)
      const reply = page.waitForResponse(r => r.url().endsWith(`/conversations/${conversation.id}/messages`) && r.request().method() === 'POST')
      await page.getByRole('button', { name: 'ارسال پیام', exact: true }).click()
      expect((await reply).ok()).toBe(true)
      await office.reload()
      await expect(office.getByText(customerReply, { exact: true })).toBeVisible()

      const transition = async (label: string, reason?: string, message?: string, code?: string) => {
        await office.getByLabel('اقدام وضعیت', { exact: true }).selectOption({ label })
        if (reason) await office.getByLabel('دلیل تغییر وضعیت', { exact: true }).fill(reason)
        if (message) await office.getByLabel('پیام عمومی تغییر وضعیت', { exact: true }).fill(message)
        if (code) await office.getByLabel('کد نتیجه', { exact: true }).fill(code)
        if (label === 'بستن درخواست') await office.getByRole('checkbox', { name: 'تغییر نهایی وضعیت را تأیید می‌کنم' }).check()
        const result = office.waitForResponse(r => r.url().endsWith(`/tickets/${conversation.id}/transitions`) && r.request().method() === 'POST')
        await office.getByRole('button', { name: 'ثبت تغییر وضعیت', exact: true }).click()
        expect((await result).ok()).toBe(true)
      }
      await transition('پذیرش اولیه')
      await transition('شروع رسیدگی')
      await transition('حل درخواست', undefined, 'پاسخ نهایی آزمایشی', 'test_resolved')
      await transition('بستن درخواست', 'پایان رسیدگی آزمایشی')
      const detail = await read(agent, `/admin/crm/tickets/${conversation.id}`, 'backoffice')
      expect(detail.status()).toBe(200)
      expect(await detail.json()).toMatchObject({ customerId: firstProfile.id, status: 'Closed' })
      await page.reload()
      await expect(page.getByText('این گفت‌وگو پایان یافته است.', { exact: true })).toBeVisible()
      await expect(page.getByText(privateNote, { exact: true })).toHaveCount(0)
    } finally {
      await Promise.all([customer.close(), foreign.close(), agent.close()])
    }
  })
})
