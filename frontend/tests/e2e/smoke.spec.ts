import { expect, type Page } from '@playwright/test'
import {
  adminLogin,
  api,
  apps,
  type App,
  capture,
  customerLogin,
  mobileNumber,
  test,
  url,
  viewport,
  widths,
} from './browser'
import { openMerchantSmoke } from './merchants'

async function open(page: Page, app: App) {
  if (app === 'backoffice') await adminLogin(page)
  else if (app === 'customer') await customerLogin(page, mobileNumber())
  else if (app === 'merchant') await openMerchantSmoke(page)
  else await page.goto(url(app))
}

for (const app of Object.keys(apps) as App[]) {
  for (const width of widths) {
    test(`${app} Persian layout at ${width}px`, async ({ page }) => {
      await page.setViewportSize(viewport(width))
      await open(page, app)
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
      if (app === 'gateway') await expect(page.getByText('نشست پرداخت معتبر نیست')).toBeVisible()
      else await expect(page.getByText('متصل', { exact: true })).toBeVisible()
      if (app === 'merchant' || app === 'backoffice')
        await expect(
          page.getByRole('button', { name: width < 960 ? 'باز کردن منو' : 'جمع کردن منو' }),
        ).toBeVisible()
      await capture(page, app, [width])
      if (app === 'backoffice') {
        await page.goto(`${url(app)}/health`)
        await expect(page.getByText('RY BNPL', { exact: true })).toBeVisible()
        await expect(page.getByText('سالم', { exact: true })).toHaveCount(2)
      }
    })
  }
}
for (const [app, name, path] of [
  ['customer', 'اعتبار', 'credit'],
  ['merchant', 'سفارش‌ها', 'orders'],
  ['backoffice', 'مشتریان', 'customers'],
] as const) {
  test(`${app} responsive navigation`, async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 })
    await open(page, app)
    if (app !== 'customer') await page.getByRole('button', { name: 'باز کردن منو' }).click()
    const nav = page.getByRole('navigation', { name: 'منوی اصلی' })
    if (app === 'backoffice') await nav.getByRole('button', { name: 'مشتریان و اعتبار' }).click()
    await nav.getByRole('link', { name, exact: true }).click()
    await expect(page).toHaveURL(`${url(app)}/${path}`)
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
    if (app === 'backoffice') await expect(page.locator('[name=search]')).toBeVisible()
    else if (app === 'customer') {
      await expect(page.getByText('هنوز خط اعتباری ندارید')).toBeVisible()
      await expect(page.getByRole('link', { name: 'درخواست اعتبار', exact: true })).toHaveAttribute('href', '/credit/products')
    } else {
      await expect(page.getByRole('link', { name: 'ایجاد سفارش', exact: true })).toHaveAttribute('href', '/links')
      await expect(page.getByRole('button', { name: 'تازه‌سازی', exact: true })).toBeVisible()
    }
    if (app !== 'customer') {
      await expect(page.getByRole('dialog')).not.toBeVisible()
      await page.setViewportSize({ width: 1440, height: 960 })
      await page.getByRole('button', { name: 'جمع کردن منو' }).click()
      await expect(page.getByRole('button', { name: 'باز کردن نوار کناری' })).toHaveAttribute('aria-expanded', 'false')
      await page.getByRole('link', { name: 'داشبورد', exact: true }).click()
      await expect(page).toHaveURL(`${url(app)}/`)
    }
  })
}
test('anonymous credit navigation offers sign-in without showing private data', async ({ page }) => {
  await page.goto(`${url('customer')}/credit`)
  await expect(page.getByText('برای مشاهده اعتبار و درخواست طرح خرید اعتباری وارد شوید.')).toBeVisible()
  await expect(page.getByRole('link', { name: 'ورود یا ثبت‌نام' })).toHaveAttribute('href', '/login')
})

test('checkout rejects invalid links and ignores external return URLs', async ({ page }) => {
  await page.goto(`${url('gateway')}/checkout/invalid?returnUrl=https://example.invalid`)
  await expect(page.getByText('نشست پرداخت معتبر نیست')).toBeVisible()
  await page.getByText('بازگشت به صفحه درگاه').click()
  await expect(page).toHaveURL(`${url('gateway')}/`)
})
test('health page renders live metadata', async ({ page, request }) => {
  const response = await request.get(new URL('/api/v1/system/info', api).href)
  expect(response.ok()).toBe(true)
  const info = await response.json()
  await adminLogin(page)
  await page.goto(`${url('backoffice')}/health`)
  for (const field of ['product', 'version', 'environment'])
    await expect(page.getByText(info[field], { exact: true })).toBeVisible()
})
test('bad API payload reports an error, then recovers on retry', async ({ page }) => {
  await customerLogin(page, mobileNumber())
  await page.route('**/api/v1/system/info', (route) => route.fulfill({ json: {} }), { times: 1 })
  await page.goto(`${url('customer')}/info`)
  await expect(page.getByRole('alert')).toHaveText('دریافت اطلاعات سامانه ممکن نیست.')
  await page.getByRole('button', { name: 'تلاش دوباره' }).click()
  await expect(page.getByText('RY BNPL', { exact: true })).toBeVisible()
})
