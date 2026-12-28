import { expect, type Locator, type Page } from '@playwright/test'
import { test } from './browser-fixtures'
import { back, followUpPath, followUpReference, front, kycFixture, replacement } from './kyc-fixtures'
import {
  approvedHome, backoffice, backofficeLogin, checkoutToken, corporateFacilityId, creditApplication, creditFacilities,
  customer, draftId, eligibleAmount, gateway, id, me, merchant, personalFacilityId, selectedPlanId,
} from './responses'

const menu = 'منوی اصلی'
const openMenu = 'باز کردن منو'
const collapseSidebar = 'جمع کردن منو'
const expandSidebar = 'باز کردن نوار کناری'
const mobileWidth = (page: Page) => page.viewportSize()!.width < 960

test('signed-in customer home awaiting KYC', async ({ page, open, capture }) => {
  await open('customer', customer(false))
  await expect(page.getByText('متصل', { exact: true })).toBeVisible()
  await expect(page.getByTestId('kyc-status')).toHaveAttribute('data-status', 'NotStarted')
  await expect(page.getByTestId('home-kyc-banner')).toHaveAttribute('href', '/profile')
  await expect(page.getByRole('progressbar', { name: 'تکمیل اطلاعات پروفایل' })).toBeVisible()
  await expect(page.getByRole('region', { name: 'خلاصه مالی' })).toHaveCount(0)
  await expect(page.getByTestId('home-credit-offers')).toHaveCount(0)
  await capture('customer-home-kyc-not-started')

  if (mobileWidth(page)) {
    const dock = page.getByRole('navigation', { name: menu })
    await page.getByTestId('home-kyc-banner').click()
    await expect(page.getByRole('heading', { name: 'پروفایل', exact: true })).toBeVisible()
    await expect(page.getByTestId('next-action')).toHaveAttribute('href', '/kyc')
    await dock.getByRole('link', { name: 'خانه' }).click()
    await expect(page.getByTestId('home-kyc-banner')).toBeVisible()
  }
})

test('signed-in customer home with approved KYC and financial summary', async ({ page, open, capture }) => {
  await open('customer', approvedHome)
  await expect(page.getByText('متصل', { exact: true })).toBeVisible()
  await expect(page.getByTestId('home-kyc-banner')).toHaveCount(0)
  await expect(page.getByTestId('kyc-status')).toHaveCount(0)
  const overview = page.getByRole('region', { name: 'خلاصه مالی' })
  await expect(overview.getByRole('link', { name: 'استفاده از اعتبار' })).toBeVisible()
  await expect(overview.getByText(/نزدیک‌ترین سررسید/)).toBeVisible()
  await expect(overview.getByRole('link', { name: /RY-1405-00042/ })).toBeVisible()
  await expect(overview.getByRole('link', { name: 'خرید اعتباری تأیید شد' })).toBeVisible()
  await expect(overview.getByText('خانه و زندگی سپید')).toBeVisible()
  const offers = page.getByTestId('home-credit-offers')
  const selected = offers.getByTestId(`home-credit-offer-${selectedPlanId}`)
  const selectedPath = `/credit/products/${selectedPlanId}`
  await expect(selected).toHaveAttribute('href', selectedPath)
  await expect(offers.getByRole('link')).toHaveCount(5)
  await expect(offers.getByTestId(`credit-facility-${personalFacilityId}`).getByTestId('credit-available')).toHaveAttribute('data-rial', '300000000')
  await expect(offers.getByText('طرح آزمایشی غیرفعال')).toHaveCount(0)
  const quick = page.getByRole('region', { name: 'خدمات سریع' })
  await expect(quick.getByRole('link')).toHaveCount(2)
  await expect(quick.getByRole('link', { name: 'خریدهای من' })).toHaveAttribute('href', '/purchases')
  await expect(quick.getByRole('link', { name: 'اعلان‌ها' })).toHaveAttribute('href', '/notifications')
  await expect(page.getByRole('link', { name: 'درباره برنامه' })).toHaveCount(0)
  await capture('customer-home-kyc-approved')
  await capture('customer-home-quick-services', quick)

  const dock = page.getByRole('navigation', { name: menu })
  await quick.getByRole('link', { name: 'خریدهای من' }).click()
  await expect(page.getByRole('heading', { name: 'خریدهای من' })).toBeVisible()
  await expect(page.getByRole('link', { name: /جزئیات خرید RY-1405-00042/ })).toBeVisible()
  await dock.getByRole('link', { name: 'خانه' }).click()
  await quick.getByRole('link', { name: 'اعلان‌ها' }).click()
  await expect(page.getByRole('list', { name: 'صندوق اعلان‌ها' })).toBeVisible()
  await dock.getByRole('link', { name: 'خانه' }).click()
  await selected.click()
  await expect(page).toHaveURL(url => url.pathname === selectedPath)
  await expect(page.getByTestId('credit-amount')).toHaveAttribute('data-rial', eligibleAmount)
})

test('approved home omits confirmed-empty financial sections', async ({ page, open, capture }) => {
  const paths = [`${me}/loans`, `${me}/purchases?page=1`, `${me}/notifications`] as const
  const completed = paths.map(path => page.waitForResponse(response => response.url().endsWith(path) && response.ok()))
  await open('customer', {
    ...approvedHome,
    [paths[0]]: [{ id: id(11), outstandingRial: '0', installments: [] }],
    [paths[1]]: { items: [] },
    [paths[2]]: [],
  })
  await Promise.all(completed)
  await expect(page.getByTestId(`home-credit-offer-${selectedPlanId}`)).toBeVisible()
  await expect(page.getByRole('heading', { name: /خریدهای اخیر|اقساط پیش رو و معوق|مانده بدهی قراردادهای اخیر|اعلان‌های اخیر/ })).toHaveCount(0)
  await expect(page.getByText('خانه و زندگی سپید')).toBeVisible()
  await capture('customer-home-no-obligations')
})

test('customer credit facilities show distinct personal and corporate cards', async ({ page, open, capture }) => {
  await open('customer', creditFacilities, '/credit')
  await expect(page.getByText('متصل', { exact: true })).toBeVisible()
  const personal = page.getByTestId(`credit-facility-${personalFacilityId}`)
  const corporate = page.getByTestId(`credit-facility-${corporateFacilityId}`)
  await expect(personal.getByTestId('credit-available')).toHaveAttribute('data-rial', '300000000')
  await expect(corporate.getByTestId('credit-available')).toHaveAttribute('data-rial', '222000000')
  await capture('customer-credit-multiple-facilities')

  const picker = page.getByRole('combobox', { name: 'نمایش خط اعتباری' })
  await picker.selectOption(corporateFacilityId)
  await expect(corporate).toBeVisible()
  await expect(personal).toHaveCount(0)
  await picker.selectOption('')
  await expect(personal).toBeVisible()
})

test('credit products and a restorable selected application route', async ({ page, open, capture }) => {
  await open('customer', creditApplication, '/credit/products')
  await expect(page.getByText('متصل', { exact: true })).toBeVisible()
  const selected = page.getByTestId(`credit-product-${selectedPlanId}`)
  await expect(selected).toHaveAttribute('href', `/credit/products/${selectedPlanId}`)
  await expect(page.getByTestId(`credit-product-${id(35)}`)).toBeDisabled()
  await capture('customer-credit-products')
  await selected.click()
  await expect(page.getByRole('heading', { name: 'طرح خرید چهار قسطه' })).toBeFocused()
  // Only direct page navigations declared in open() may go to the preview server.
  await expect(page.getByTestId('credit-amount')).toHaveAttribute('data-rial', eligibleAmount)
  await expect(page.getByRole('spinbutton')).toHaveCount(0)
  await expect(page.getByTestId('credit-save-draft')).toBeEnabled()
  await capture('customer-credit-application-plan-selected')
})

test('direct selected plan resolves on an initial load and reload', async ({ page, open }) => {
  await open('customer', creditApplication, `/credit/products/${selectedPlanId}`)
  for (const reload of [false, true]) {
    if (reload) await page.reload()
    await expect(page.getByTestId('credit-amount')).toHaveAttribute('data-rial', eligibleAmount)
    await expect(page.getByTestId('credit-save-draft')).toBeEnabled()
  }
})

test('credit draft consent is explicit and is not submitted', async ({ page, open, capture }) => {
  await open('customer', creditApplication, `/credit/applications/${draftId}`)
  const consent = page.getByTestId('credit-accept-terms')
  const submit = page.getByTestId('credit-submit')
  await expect(consent).toBeEnabled()
  await expect(consent).not.toBeChecked()
  await expect(submit).toBeDisabled()
  await capture('customer-credit-application-consent')
  await consent.check()
  await expect(submit).toBeEnabled()
  await consent.uncheck()
  await expect(submit).toBeDisabled()
  await consent.check()
  await page.reload()
  await expect(consent).not.toBeChecked()
  await expect(submit).toBeDisabled()
})

test('customer profile links to About while preserving the navigation dock', async ({ page, open, capture }) => {
  await open('customer', customer(true), '/profile')
  await expect(page.getByRole('heading', { name: 'پروفایل' })).toBeVisible()
  await expect(page.getByTestId('customer-number')).toHaveText('RY-C-000042')
  const dock = page.getByRole('navigation', { name: menu })
  await expect(dock.getByRole('link', { name: 'پروفایل' })).toHaveAttribute('aria-current', 'page')
  await capture('customer-profile')
  await page.getByRole('link', { name: 'درباره برنامه' }).click()
  await expect(page.getByRole('heading', { name: 'درباره برنامه', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'اطلاعات سامانه', exact: true })).toBeVisible()
  await dock.getByRole('link', { name: 'پروفایل' }).click()
  await expect(page.getByRole('heading', { name: 'پروفایل' })).toBeVisible()
})

test('document selection starts upload, retries and replaces without submitting KYC', async ({ page, open, capture }) => {
  const fixture = kycFixture('upload')
  await open('customer', fixture.responses, '/documents', { kyc: fixture })
  const submit = page.getByTestId('submit-kyc')
  await expect(submit).toBeDisabled()
  try {
    await page.getByTestId(front.side).setInputFiles(front)
    const progress = page.getByTestId(`upload-progress-${front.side}`)
    await expect(progress).toBeVisible()
    await expect(progress).toHaveAttribute('max', '100')
    await expect(page.getByTestId(`local-${front.side}`)).toBeVisible()
    await expect(submit).toBeDisabled()
    await expect.poll(() => fixture.attempts).toEqual([front.name])
    await capture('customer-document-upload-in-progress')
  } finally {
    fixture.releaseFirstUpload()
  }

  const retry = page.getByTestId(`upload-${front.side}`)
  await expect(retry).toHaveText('تلاش دوباره')
  await capture('customer-document-upload-retry')
  await retry.click()
  const savedFront = page.getByTestId(`preview-${front.side}`)
  await expect(savedFront).toBeVisible()
  await expect(submit).toBeDisabled()
  await page.getByTestId(back.side).setInputFiles(back)
  await expect(page.getByTestId(`preview-${back.side}`)).toBeVisible()
  const original = await savedFront.getAttribute('src')
  await expect(page.getByTestId(front.side)).toHaveAccessibleName('جایگزینی تصویر')
  await page.getByTestId(front.side).setInputFiles(replacement)
  await expect(savedFront).toBeVisible()
  await expect(savedFront).not.toHaveAttribute('src', original!)
  await expect(savedFront).toHaveJSProperty('naturalWidth', 120)
  await expect(submit).toBeEnabled()
  expect(fixture.attempts).toEqual([front.name, front.name, back.name, replacement.name])
  await capture('customer-document-upload-saved')
  await submit.click()
  const confirmation = page.getByRole('dialog', { name: 'ارسال درخواست احراز هویت' })
  await expect(confirmation).toBeVisible()
  await confirmation.getByRole('button', { name: 'بازگشت' }).click()
  await expect(confirmation).toBeHidden()
})

test('KYC follow-up persists a synthetic reference and status after reload', async ({ page, open, capture }) => {
  const fixture = kycFixture('follow-up')
  await open('customer', fixture.responses, '/kyc', { kyc: fixture })
  const section = page.getByTestId('kyc-follow-ups')
  const create = section.getByRole('button', { name: 'ثبت درخواست پیگیری' })
  await expect(section.getByText('رسیدگی‌شده', { exact: true })).toBeVisible()
  const resultPromise = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === followUpPath)
  await create.click()
  expect((await resultPromise).status()).toBe(201)
  for (const reload of [false, true]) {
    if (reload) await page.reload()
    await expect(section.getByTestId('kyc-follow-up-reference').filter({ hasText: followUpReference })).toBeVisible()
    await expect(section.getByText('در انتظار رسیدگی', { exact: true })).toBeVisible()
    await expect(section.getByText('رسیدگی‌شده', { exact: true })).toBeVisible()
    await expect(create).toHaveCount(0)
    await expect(page.getByTestId('kyc-status')).toHaveAttribute('data-status', 'UnderReview')
  }
  await capture('customer-kyc-follow-up')
})

async function assertGroups(nav: Locator) {
  const management = nav.getByRole('button', { name: 'مدیریت', exact: true })
  const operations = nav.getByRole('button', { name: 'عملیات', exact: true })
  await expect(management).toHaveAttribute('aria-expanded', 'true')
  await expect(operations).toHaveAttribute('aria-expanded', 'false')
  await expect(nav.getByRole('button', { name: 'پذیرندگان و سازمان‌ها', exact: true })).toHaveCount(0)
  await expect(nav.getByRole('link', { name: 'سفارش‌ها', exact: true })).toBeHidden()
  await operations.click()
  await expect(operations).toHaveAttribute('aria-expanded', 'true')
  await expect(nav.getByRole('link', { name: 'سفارش‌ها', exact: true })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'اقساط', exact: true, includeHidden: true })).toHaveCount(0)
  await expect(nav.getByRole('link', { name: 'گزارش‌های سیستمی', includeHidden: true })).toHaveCount(0)
  await operations.click()
  await expect(operations).toHaveAttribute('aria-expanded', 'false')
}

for (const expanded of [true, false]) {
  const state = expanded ? 'expanded' : 'collapsed'
  test(`backoffice navigation ${state}`, async ({ page, open, capture }) => {
    await open('backoffice', backoffice)
    await expect(page.getByText('متصل', { exact: true })).toBeVisible()
    await expect(page.getByRole('region', { name: 'آمار مشتریان' })).toBeVisible()
    if (mobileWidth(page)) {
      const trigger = page.getByRole('button', { name: openMenu, exact: true })
      const drawer = page.getByRole('dialog', { name: 'مدیریت سامانه' })
      const nav = drawer.getByRole('navigation', { name: menu })
      await expect(trigger).toHaveAttribute('aria-expanded', 'false')
      await trigger.click()
      await expect(drawer).toBeVisible()
      await expect(nav.getByRole('link', { name: 'داشبورد' })).toHaveAttribute('aria-current', 'page')
      await assertGroups(nav)
      if (!expanded) {
        await drawer.getByRole('button', { name: 'بستن', exact: true }).click()
        await expect(drawer).toBeHidden()
        await expect(trigger).toHaveAttribute('aria-expanded', 'false')
      }
      await capture(`backoffice-navigation-${state}`)
      if (expanded) {
        await page.keyboard.press('Escape')
        await expect(drawer).toBeHidden()
        await expect(trigger).toBeFocused()
        const viewport = page.viewportSize()!
        await trigger.click()
        await expect(drawer).toBeVisible()
        await page.setViewportSize({ width: 1440, height: viewport.height })
        await expect(drawer).toBeHidden()
        await expect(page.getByRole('button', { name: collapseSidebar, exact: true })).toBeFocused()
        await page.setViewportSize(viewport)
      }
      await trigger.click()
      await nav.getByRole('button', { name: 'پیکربندی', exact: true }).click()
      await nav.getByRole('link', { name: 'تغییر رمز عبور', exact: true }).click()
      await expect(page).toHaveURL(/\/password$/)
      await expect(drawer).toBeHidden()
      await expect(page.getByRole('heading', { name: 'تغییر رمز عبور', exact: true })).toBeVisible()
    } else {
      const nav = page.getByRole('navigation', { name: menu })
      const collapse = page.getByRole('button', { name: collapseSidebar, exact: true })
      const expand = page.getByRole('button', { name: expandSidebar, exact: true })
      await expect(collapse).toHaveAttribute('aria-expanded', 'true')
      if (!expanded) await collapse.click()
      await expect(expanded ? collapse : expand).toHaveAttribute('aria-expanded', String(expanded))
      await expect(nav.getByRole('link', { name: 'داشبورد' })).toHaveAttribute('aria-current', 'page')
      if (expanded) await assertGroups(nav)
      else {
        await expect(nav.getByRole('button')).toHaveCount(0)
        await expect(nav.getByRole('link', { name: 'سفارش‌ها', exact: true })).toBeVisible()
        await expect(nav.getByRole('link', { name: 'اقساط', exact: true })).toHaveCount(0)
      }
      await capture(`backoffice-navigation-${state}`)
      if (!expanded) {
        await page.reload()
        await expect(expand).toHaveAttribute('aria-expanded', 'false')
      }
      if (expanded) await nav.getByRole('button', { name: 'پیکربندی', exact: true }).click()
      await nav.getByRole('link', { name: 'تغییر رمز عبور', exact: true }).click()
      await expect(page).toHaveURL(/\/password$/)
      await expect(page.getByRole('heading', { name: 'تغییر رمز عبور', exact: true })).toBeVisible()
    }
  })
}

test('backoffice sign-in uses an embedded, keyboard-operable password control', async ({ page, open, capture }) => {
  await open('backoffice', backofficeLogin, '/login')
  await expect(page.getByRole('heading', { name: 'ورود به پنل مدیریت' })).toBeVisible()
  const password = page.getByLabel('رمز عبور', { exact: true })
  const control = page.locator('.password-control').filter({ has: password })
  const toggle = control.getByRole('button', { name: 'نمایش رمز عبور', exact: true })
  const value = 'Visual-fixture-only!42'
  await page.getByLabel('نام کاربری یا ایمیل').fill('visual-only')
  await password.fill(value)
  await expect(toggle).toHaveAttribute('type', 'button')
  await expect(toggle).toHaveAttribute('aria-pressed', 'false')
  await expect(password).toHaveAttribute('type', 'password')
  await expect(password).toHaveAttribute('dir', 'ltr')
  await capture('backoffice-login-password-masked')
  await toggle.focus()
  await page.keyboard.press('Enter')
  await expect(toggle).toBeFocused()
  await expect(toggle).toHaveAttribute('aria-pressed', 'true')
  await expect(password).toHaveAttribute('type', 'text')
  await expect(password).toHaveValue(value)
  await capture('backoffice-login-password-visible')
  await toggle.click()
  await expect(password).toHaveAttribute('type', 'password')
  await expect(password).toHaveValue(value)
  await expect(page).toHaveURL(/\/login$/)
})

test('authenticated merchant representative dashboard', async ({ page, open, capture }) => {
  await open('merchant', merchant)
  await expect(page.getByText('متصل', { exact: true })).toBeVisible()
  await expect(page.getByTestId('merchant-dashboard').getByRole('heading', { name: 'فروشگاه آزمایشی سرو' })).toBeVisible()
  await expect(page.getByTestId('merchant-dashboard').getByRole('link', { name: 'ایجاد سفارش جدید' })).toHaveAttribute('href', '/links')
  await expect(page.getByRole('heading', { name: 'فروش تأییدشده', exact: true })).toBeVisible()
  await expect(page.getByTestId('merchant-branch-count')).toHaveText('۲')
  await capture('merchant-representative-dashboard')

  if (mobileWidth(page)) {
    const trigger = page.getByRole('button', { name: openMenu, exact: true })
    await expect(trigger).toHaveAttribute('aria-expanded', 'false')
    await trigger.click()
    const drawer = page.getByRole('dialog', { name: 'پنل پذیرندگان' })
    await drawer.getByRole('link', { name: 'فروش', exact: true }).click()
    await expect(page).toHaveURL(/\/sales$/)
    await expect(page.getByRole('heading', { name: 'گزارش فروش', exact: true })).toBeVisible()
    await expect(drawer).toBeHidden()
    await expect(trigger).toHaveAttribute('aria-expanded', 'false')
  }
})

test('valid gateway checkout with a payment schedule and no reservation', async ({ page, open, capture }) => {
  await open('gateway', gateway, `/checkout/${checkoutToken}`)
  await expect(page.getByRole('heading', { name: 'فروشگاه آزمایشی سرو' })).toBeVisible()
  await page.getByRole('radio', { name: /طرح خرید چهار قسطه/ }).check()
  await expect(page.getByRole('region', { name: 'برنامه پرداخت' })).toBeVisible()
  await expect(page.getByRole('list', { name: 'اقساط بعدی' }).getByRole('listitem')).toHaveCount(3)
  await expect(page.getByRole('button', { name: 'تأیید و رزرو اعتبار' })).toBeDisabled()
  await capture('gateway-valid-checkout')
})
