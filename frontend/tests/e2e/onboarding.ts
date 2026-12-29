import { expect, type Locator, type Page } from '@playwright/test'
import { randomInt } from 'node:crypto'
import { api, appPath, button, capture, customerLogin, field, httpDemo, mobileNumber, url } from './browser'

export const customer = url('customer')
export const admin = url('backoffice')
export const me = '/customers/me'
export const endpoint = (path: string) => {
  if (!httpDemo) return new URL(`/api/v1${path}`, api).href
  const app = /^\/(?:auth\/)?admin(?:\/|\?|$)/.test(path) ? 'backoffice' : /^\/(?:auth\/)?merchant(?:\/|\?|$)/.test(path) ? 'merchant' : 'customer'
  return `${url(app)}/api/v1${path}`
}

export async function get(page: Page, path: string, status = 200) {
  const response = await page.request.get(endpoint(path), {
    headers: { Origin: new URL(page.url()).origin },
  })
  expect(response.status(), `GET ${path}`).toBe(status)
  return response
}

export async function profile(page: Page) {
  return (await get(page, me)).json() as Promise<{
    id: string
    customerNumber: string
    status: string
    firstName: string
    lastName: string
    birthDate: string
    onboarding: { nextAction: string }
  }>
}

export async function application(page: Page) {
  return (await get(page, `${me}/kyc`)).json() as Promise<{
    id: string
    status: string
    applicationVersion: number
    documents: { id: string; documentType: string }[]
  }>
}

export function nationalId() {
  const prefix = '0' + randomInt(10000000, 100000000)
  const remainder = [...prefix].reduce((n, d, i) => n + Number(d) * (10 - i), 0) % 11
  return prefix + (remainder < 2 ? remainder : 11 - remainder)
}

export async function completeProfile(page: Page, screenshots = false, identifier = nationalId()) {
  await page.goto(`${customer}/profile/edit`)
  await page.getByTestId('firstName').fill('نگار')
  await page.getByTestId('lastName').fill('آزمایشی')
  await page.getByTestId('nationalId').fill(identifier)
  await page.getByTestId('birthDateJalali').fill('1370/01/01')
  if (screenshots) await capture(page, 'customer-personal-information')
  await page.getByTestId('save-profile').click()
  await expect(page.getByTestId('start-kyc')).toBeVisible()
  await page.reload()
  await expect(page.getByTestId('start-kyc')).toBeVisible()
  expect(await profile(page)).toMatchObject({
    firstName: 'نگار',
    lastName: 'آزمایشی',
    birthDate: '1991-03-21',
  })
  if (screenshots) await capture(page, 'customer-onboarding')
}

export async function preview(image: Locator) {
  await expect(image).toBeVisible()
  await expect.poll(() => image.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBe(640)
}

export const sides = ['NationalCardFront', 'NationalCardBack'] as const
export async function upload(page: Page, side: (typeof sides)[number], replacement = false) {
  const png = await page.evaluate(
    ({ side, replacement }) => {
      const canvas = document.createElement('canvas')
      canvas.width = 640
      canvas.height = 400
      const ctx = canvas.getContext('2d')!
      ctx.fillStyle = replacement ? '#504288' : side === 'NationalCardFront' ? '#164875' : '#216458'
      ctx.fillRect(0, 0, canvas.width, canvas.height)
      ctx.fillStyle = '#fff'
      ctx.font = 'bold 32px sans-serif'
      ctx.fillText('SYNTHETIC TEST IMAGE', 48, 170)
      ctx.fillText(`${side} ${replacement ? 'v2' : 'v1'}`, 48, 230)
      return canvas.toDataURL().slice('data:image/png;base64,'.length)
    },
    { side, replacement },
  )
  const result = page.waitForResponse(
    (r) => r.request().method() === 'POST' && r.url() === endpoint(`${me}/documents`),
  )
  await page.getByTestId(side).setInputFiles({
    name: `${side}.png`,
    mimeType: 'image/png',
    buffer: Buffer.from(png, 'base64'),
  })
  expect((await result).ok()).toBe(true)
  await expect(page.getByTestId(`local-${side}`)).toBeHidden()
  await preview(page.getByTestId(`preview-${side}`))
}

export async function submit(page: Page) {
  await page.getByTestId('submit-kyc').click()
  await page.getByTestId('confirm-submit').click()
  await expect(page.getByTestId('kyc-status')).toHaveAttribute('data-status', 'Submitted')
  const kyc = await application(page)
  expect(kyc.status).toBe('Submitted')
  expect(kyc.documents).toHaveLength(2)
  return kyc
}

export async function documents(page: Page, screenshots = false) {
  await page.getByTestId('start-kyc').click()
  for (const side of sides) await upload(page, side)
  await page.reload()
  for (const side of sides) await preview(page.getByTestId(`preview-${side}`))
  if (screenshots) await capture(page, 'customer-documents')
  const kyc = await submit(page)
  if (screenshots) await capture(page, 'customer-pending')
  return kyc
}

export async function newSubmission(page: Page) {
  await customerLogin(page, mobileNumber())
  await completeProfile(page)
  return documents(page)
}

export async function confirm(page: Page, suffix: string, reason?: string) {
  if (reason) await field(page, 'reason').fill(reason)
  const saved = page.waitForResponse(
    (r) => r.request().method() === 'POST' && r.url().endsWith(suffix),
  )
  await button(page, 'تأیید').click()
  expect((await saved).ok(), `POST ${suffix}`).toBe(true)
  await expect(button(page, 'تأیید')).toBeHidden()
}

type Customer = Awaited<ReturnType<typeof profile>>
export async function find(page: Page, user: Customer, kycId?: string, screenshots = false) {
  const list = kycId ? 'kyc' : 'customers'
  const path = `/${list}/${kycId ?? user.id}`
  await page.goto(`${admin}/${list}`)
  await field(page, 'search').fill(String(user.customerNumber))
  const query = page.waitForResponse((r) => {
    const request = r.request()
    const { pathname, searchParams } = new URL(r.url())
    if (kycId)
      return (
        request.method() === 'GET' &&
        pathname === appPath('backoffice', '/api/v1/admin/kyc/applications') &&
        searchParams.get('search') === String(user.customerNumber)
      )
    return (
      request.method() === 'POST' &&
      pathname === appPath('backoffice', '/api/v1/admin/customers/search') &&
      request.postDataJSON().search === String(user.customerNumber)
    )
  })
  await button(page, 'جست‌وجو').click()
  const result = await query
  expect(result.ok()).toBe(true)
  expect((await result.json()).total).toBe(1)
  const details = page.locator(`a[href="${appPath('backoffice', path)}"]`)
  await expect(details).toBeVisible()
  if (screenshots) await capture(page, `backoffice-${list}`)
  await details.click()
  await expect(page).toHaveURL(`${admin}${path}`)
}

export async function assign(page: Page) {
  await button(page, 'شروع بررسی').click()
  await confirm(page, '/assign')
  await expect(button(page, 'درخواست اصلاح اطلاعات')).toBeVisible()
}

export async function review(
  page: Page,
  side: (typeof sides)[number],
  correction?: string,
  screenshot = false,
) {
  const section = page.getByTestId(`doc-${side}`)
  await section.getByRole('button', { name: 'نمایش مدرک' }).click()
  await preview(section.locator('img'))
  if (screenshot) await capture(page, 'backoffice-document')
  await section
    .getByRole('button', { name: correction ? 'درخواست جایگزینی' : 'تأیید مدرک' })
    .click()
  await confirm(page, correction ? '/request-replacement' : '/approve', correction)
}
