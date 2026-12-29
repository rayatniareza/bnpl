import { expect } from '@playwright/test'
import { test, url, appPath, capture, developmentOtp, httpDemo, restartHttpDemo, secret } from './browser'
import { readCredit } from './credit-fixture'
import { facilities } from './credit-applications'
import { merchantLogin, stamp } from './phase-three'
import { endpoint, get } from './onboarding'

import { prepareOperations } from './operations-fixture'

test('HTTP demo serves app roots and deep links in an insecure context', async ({ page }) => {
  test.skip(!httpDemo, 'Only applicable to the opt-in HTTP demo topology')
  for (const [app, deep] of [
    ['customer', '/login'], ['merchant', '/login'], ['gateway', '/checkout/test'], ['backoffice', '/login'],
  ] as const) {
    const root = await page.goto(`${url(app)}/`)
    expect(root?.ok(), `${app} landing`).toBe(true)
    await expect(page.locator('#root > *').first()).toBeVisible()
    expect(await page.evaluate(() => window.isSecureContext)).toBe(false)
    const response = await page.goto(`${url(app)}${deep}`)
    expect(response?.ok(), `${app} deep link`).toBe(true)
    const refreshed = await page.reload()
    expect(refreshed?.ok(), `${app} deep refresh`).toBe(true)
    await expect(page.locator('#root > *').first()).toBeVisible()
    expect(new URL(page.url()).pathname.startsWith(`/${app}/`)).toBe(true)
  }
})

test('006–008 synthetic purchase, settlement and repayment across four apps', async ({
  browser,
  context,
  page: buyer,
}) => {
  test.setTimeout(900_000)
  const office = await context.newPage()
  const approverContext = await browser.newContext({ locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
  const checkoutContext = await browser.newContext({ locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
  try {
    const approver = await approverContext.newPage()
    const { sale, mobile } = await prepareOperations(buyer, office, approver, true)
    if (httpDemo) {
      const rejected = await office.request.post(endpoint('/admin/treasury/transfers'), {
        headers: { Origin: new URL(url('backoffice')).origin }, data: {},
      })
      expect(rejected.status(), 'Authenticated mutation without CSRF token').toBe(400)
      expect(JSON.stringify(await rejected.json())).toContain('CSRF_INVALID')
    }
    await buyer.goto(url('customer'))
    const directory = await readCredit<{ items: { displayName: string }[] }>(buyer, '/customers/me/merchant-directory?page=1')
    expect(directory.items.length).toBeGreaterThan(0)
    const preview = buyer.getByRole('list', { name: 'نمونه پذیرندگان فعال' }).getByRole('listitem')
    await expect(preview).toHaveText(directory.items.slice(0, 3).map(item => item.displayName))
    await capture(buyer, 'customer/home-operational-merchants', [390, 1440], '009.3')
    await buyer.getByRole('navigation', { name: 'منوی اصلی' }).getByRole('link', { name: 'اعتبار', exact: true }).click()
    await buyer.getByRole('link', { name: 'مشاهده فروشگاه‌های فعال' }).click()
    await expect(buyer.getByRole('list', { name: 'پذیرندگان فعال' }).getByRole('heading', { name: sale.profile.displayName, exact: true })).toBeVisible()
    const merchant = await context.newPage()
    await merchantLogin(merchant, sale.owner, true)
    await merchant.getByRole('link', { name: 'تنظیمات اتصال', exact: true }).click()
    await expect(merchant.getByRole('heading', { name: 'صدور اعتبارنامه آزمایشی' })).toBeVisible()
    await expect(merchant.getByRole('combobox', { name: 'ترمینال اتصال' }).locator(`option[value="${sale.terminal.id}"]`)).toHaveCount(1)
    await expect(merchant.getByText('اعتبارنامه‌ای ثبت نشده است')).toBeVisible()
    await merchant.goto(`${url('merchant')}/links`)
    await merchant.getByLabel('شماره فاکتور پذیرنده').fill(`E2E-${stamp()}`)
    await merchant.getByLabel('مبلغ خرید (ریال)').fill('120000000')
    await merchant.getByLabel('شرح سفارش').fill('خرید آزمایشی یکپارچه')
    await merchant.getByRole('combobox', { name: /^شعبه/ }).selectOption(sale.branch.id)
    await merchant.getByRole('combobox', { name: /^ترمینال/ }).selectOption(sale.terminal.id)
    await capture(merchant, 'merchant-order', [390, 1440], '006-008')
    await capture(merchant, 'merchant/create-order', [390, 1440], '009.3')
    await merchant.getByRole('button', { name: 'بازبینی سفارش' }).click()
    await expect(merchant.getByRole('heading', { name: 'بازبینی سفارش' })).toBeVisible()
    await merchant.getByRole('button', { name: 'ایجاد سفارش و لینک پرداخت' }).click()
    const checkoutLink = merchant.locator('a[href*="/checkout/"]')
    await expect(checkoutLink).toBeVisible()
    if (httpDemo) {
      const target = new URL((await checkoutLink.getAttribute('href'))!, merchant.url())
      expect(target.origin).toBe(new URL(url('gateway')).origin)
      expect(target.pathname).toMatch(/^\/gateway\/checkout\//)
    }
    const checkout = await checkoutContext.newPage()
    await checkout.goto(new URL((await checkoutLink.getAttribute('href'))!).href)
    await checkout.getByLabel('شماره موبایل').fill(mobile)
    await expect(checkout.getByLabel('شماره موبایل')).toHaveValue(mobile)
    const otp = checkout.waitForResponse(r => r.url().endsWith('/auth/customer/otp/request') && r.request().method() === 'POST')
    await checkout.getByRole('button', { name: 'دریافت کد تأیید' }).click()
    const requested = await otp
    expect(requested.ok()).toBe(true)
    const { challengeId } = (await requested.json()) as { challengeId: string }
    await secret(checkout.getByLabel('کد تأیید'), developmentOtp(challengeId))
    await checkout.getByRole('button', { name: 'تأیید و ادامه' }).click()
    await checkout.getByRole('radio').check()
    const checkoutSchedule = checkout.getByRole('region', { name: 'برنامه پرداخت' })
    await expect(checkoutSchedule.getByText('مبلغ تأمین مالی', { exact: true })).toBeVisible()
    await expect(checkoutSchedule.getByRole('listitem')).toHaveCount(3)
    await capture(checkout, 'gateway-preview', [390, 1440], '006-008')
    await capture(checkout, 'gateway/checkout-preview', [390, 1440], '009.3')
    await checkout.getByRole('checkbox').check()
    const view = async () => (await facilities(buyer)).items[0]
    expect(await view()).toMatchObject({ spendableRial: '200000000', reservedAmountRial: '0', utilizedAmountRial: '0' })
    await checkout.getByRole('button', { name: 'تأیید و رزرو اعتبار' }).click()
    await expect.poll(view).toMatchObject({ spendableRial: '110000000', reservedAmountRial: '90000000', utilizedAmountRial: '0' })
    await checkout.getByRole('button', { name: 'پرداخت آزمایشی', exact: true }).click()
    await expect(
      checkout.getByRole('status', { name: '' }).filter({ hasText: 'خرید با موفقیت ثبت شد' }),
    ).toBeVisible()
    await expect.poll(view).toMatchObject({ spendableRial: '110000000', reservedAmountRial: '0', utilizedAmountRial: '90000000' })
    await capture(checkout, 'gateway-confirmed', [390, 1440], '006-008')
    await capture(checkout, 'gateway/payment-confirmed', [390, 1440], '009.3')

    const loans = () =>
      readCredit<{ id: string; orderId: string; customerId: string; outstandingRial: string; status: string }[]>(
        buyer,
        '/customers/me/loans',
      )
    const [loan] = await loans()
    expect(loan?.outstandingRial).toBe('90000000')
    await merchant.getByRole('link', { name: 'تراکنش‌ها', exact: true }).click()
    const transaction = merchant.locator(`a[href="${appPath('merchant', `/orders/${loan!.orderId}`)}"]`)
    await expect(transaction).toBeVisible()
    await transaction.click()
    await expect(merchant.getByRole('heading', { name: 'جزئیات سفارش' })).toBeVisible()
    await buyer.getByRole('navigation', { name: 'منوی اصلی' }).getByRole('link', { name: 'خانه' }).click()
    await buyer.getByRole('link', { name: 'همه اعلان‌ها', exact: true }).click()
    const purchaseNotice = buyer.getByRole('listitem').filter({ has: buyer.getByRole('heading', { name: 'خرید اعتباری تأیید شد' }) })
    await expect(purchaseNotice.getByRole('link', { name: 'مشاهده خرید' })).toHaveAttribute('href', appPath('customer', `/purchases/${loan!.orderId}`))
    await purchaseNotice.getByRole('button', { name: 'علامت‌گذاری به‌عنوان خوانده شده' }).click()
    await expect(purchaseNotice.getByText('خوانده شده', { exact: true })).toBeVisible()
    await buyer.reload()
    await expect(purchaseNotice.getByText('خوانده شده', { exact: true })).toBeVisible()
    await buyer.getByRole('navigation', { name: 'منوی اصلی' }).getByRole('link', { name: 'خانه' }).click()
    await buyer.getByRole('link', { name: /خریدهای من/ }).click()
    await buyer.getByRole('link', { name: /جزئیات خرید RY-ORD-/ }).click()
    await expect(buyer.getByRole('heading', { name: 'جزئیات خرید' })).toBeVisible()
    await buyer.reload()
    await expect(buyer.getByRole('heading', { name: 'جزئیات خرید' })).toBeVisible()
    await capture(buyer, 'customer-purchase-detail', [390, 1440], '006-008-R01')
    await buyer.getByRole('link', { name: 'رسید پرداخت اولیه', exact: true }).click()
    await expect(buyer.getByRole('heading', { name: 'پرداخت اولیه تأییدشده آزمایشی' })).toBeVisible()
    const receipt = await readCredit<{ amountRial: string; providerReference: string }>(buyer, `/customers/me/purchases/${loan!.orderId}/initial-payment-receipt`)
    expect(receipt.amountRial).toBe('30000000')
    await expect(buyer.getByText(receipt.providerReference, { exact: true })).toBeVisible()
    await capture(buyer, 'customer-initial-payment-receipt', [390, 1440], '006-008-R01')
    await buyer.getByRole('link', { name: 'بازگشت به جزئیات خرید' }).click()
    await buyer.getByRole('link', { name: 'قرارداد و اقساط این خرید' }).click()
    await expect(buyer.getByRole('list', { name: 'جدول اقساط' }).getByRole('listitem')).toHaveCount(4)
    type Receipt = { id: string; partyId: string; purpose: string; status: string }
    const receipts = async () =>
      (await readCredit<Receipt[]>(office, '/admin/payments?status=Succeeded')).filter(
        (row) => row.partyId === loan!.customerId,
      )
    const deposit = async (id: string) => {
      const path = `/admin/payments/${id}/deposit`
      await office.goto(`${url('backoffice')}/transactions/${id}`)
      const request = office.waitForResponse(r => r.url() === endpoint(path) && r.request().method() === 'POST')
      office.once('dialog', dialog => dialog.accept())
      await office.getByRole('button', { name: 'درخواست ثبت واریز' }).click()
      expect((await request).ok()).toBe(true)
      await expect
        .poll(async () => (await readCredit<{ deposit: { journalId: string | null } | null }>(office, path)).deposit?.journalId,
          { timeout: 90_000, intervals: [1_000, 2_000, 4_000] })
        .toBeTruthy()
      await office.getByRole('button', { name: 'تازه‌سازی وضعیت' }).click()
      await expect(office.getByRole('link', { name: 'سند واریز' })).toBeVisible()
    }
    const initial = (await receipts()).find((r) => r.purpose === 'PurchaseInitialPayment')
    expect(initial).toBeDefined()
    const operationsGroup = office.getByRole('navigation', { name: 'منوی اصلی' }).getByRole('button', { name: 'عملیات', exact: true })
    if (await operationsGroup.getAttribute('aria-expanded') === 'false') await operationsGroup.click()
    await office.getByRole('link', { name: 'سفارش‌ها', exact: true }).click()
    await office.locator(`a[href="${appPath('backoffice', `/orders/${loan!.orderId}`)}"]`).click()
    await expect(office.getByRole('heading', { name: 'جزئیات سفارش' })).toBeVisible()
    await expect(office.getByRole('link', { name: 'قرارداد و اقساط', exact: true })).toHaveAttribute('href', appPath('backoffice', `/contracts/${loan!.id}`))
    await expect(office.getByRole('link', { name: 'پرداخت اولیه و مدرک ارائه‌دهنده' })).toHaveAttribute('href', appPath('backoffice', `/transactions/${initial!.id}`))
    await expect(office.getByRole('link', { name: 'سند حسابداری خرید' })).toHaveAttribute('href', new RegExp(`^${appPath('backoffice', '/finance/journals/')}[\\da-f-]{36}$`, 'i'))
    await capture(office, 'backoffice-linked-order', [1440], '006-008-R01')
    await office.getByRole('link', { name: 'جزئیات رزرو و برداشت اعتبار' }).click()
    await expect(office.getByRole('heading', { name: 'جزئیات رزرو اعتبار' })).toBeVisible()
    await expect(office.getByText('شناسه برداشت اعتبار', { exact: true })).toBeVisible()
    await office.goBack()
    await office.getByRole('link', { name: 'جزئیات بدهی پذیرنده' }).click()
    await expect(office.getByText(loan!.orderId, { exact: true })).toBeVisible()
    await office.getByRole('link', { name: 'جزئیات سفارش', exact: true }).click()
    await expect(office.getByRole('heading', { name: 'جزئیات سفارش', exact: true })).toBeVisible()
    const allocations = await readCredit<{ items: { orderId: string; amountRial: string }[] }>(office, `/admin/treasury/allocations/${loan!.orderId}`)
    expect(allocations.items.length).toBeGreaterThan(0)
    expect(allocations.items.every(item => item.orderId === loan!.orderId)).toBe(true)
    // Treasury funds the merchant net, not the customer's financed principal.
    expect(allocations.items.reduce((total, item) => total + BigInt(item.amountRial), 0n)).toBe(114_000_000n)
    await office.getByRole('link', { name: 'جزئیات تخصیص منابع مالی' }).click()
    await expect(office.getByRole('heading', { name: 'جزئیات تخصیص منابع مالی' })).toBeVisible()
    await deposit(initial!.id)

    type Batch = {
      id: string
      amountRial: string
      merchantId: string
      status: string
      journalId: string | null
    }
    await office.goto(`${url('backoffice')}/settlement`)
    await office.getByLabel('شناسه پذیرنده').fill(sale.profile.id)
    await office.getByRole('button', { name: 'آماده‌سازی دسته', exact: true }).click()
    const findBatch = async () =>
      (await readCredit<Batch[]>(office, '/admin/settlement/batches')).find(
        (b) => b.merchantId === sale.profile.id,
      )
    await expect
      .poll(findBatch)
      .toMatchObject({ amountRial: '114000000', status: 'PendingApproval' })
    const batch = (await findBatch())!
    await approver.goto(`${url('backoffice')}/settlement`)
    approver.once('dialog', (dialog) => dialog.accept())
    await approver
      .locator('h2')
      .getByText(batch.id, { exact: true })
      .locator('../..')
      .getByRole('button', { name: 'تأیید دسته', exact: true })
      .click()
    await expect
      .poll(findBatch)
      .toMatchObject({ status: 'Completed', journalId: expect.any(String) })
    await merchant.goto(`${url('merchant')}/settlement`)
    await expect(merchant.getByText('دسته تسویه:', { exact: false })).toContainText(batch.id)
    await capture(merchant, 'merchant-settlement', [390, 1440], '006-008')
    await merchant.locator(`a[href="${appPath('merchant', `/settlement/statements/${batch.id}`)}"]`).click()
    await expect(merchant.getByRole('heading', { name: 'صورت‌حساب تسویه', exact: true })).toBeVisible()
    await expect(merchant.getByText('تسویه‌شده', { exact: true })).toBeVisible()
    await expect(merchant.locator(`a[href="${appPath('merchant', `/orders/${loan!.orderId}`)}"]`)).toBeVisible()
    const statement = await readCredit<{ batch: { status: string; amountRial: string }; items: { orderId: string; amountRial: string }[] }>(
      merchant, `/merchant/settlement-statements/${batch.id}?merchantId=${sale.profile.id}`,
    )
    expect(statement.batch).toMatchObject({ status: 'Completed', amountRial: '114000000' })
    expect(statement.items).toEqual([expect.objectContaining({ orderId: loan!.orderId, amountRial: '114000000' })])
    await capture(merchant, 'merchant-settlement-statement', [390, 1440], '009')
    await merchant.getByRole('link', { name: 'اعلان‌های پذیرنده', exact: true }).click()
    const settlementNotice = merchant.getByRole('list', { name: 'صندوق اعلان‌های پذیرنده' }).getByRole('listitem').filter({ hasText: batch.id })
    await expect(settlementNotice.getByRole('heading', { name: 'تسویه تکمیل شد' })).toBeVisible()
    await settlementNotice.getByRole('button', { name: 'علامت‌گذاری به‌عنوان خوانده شده' }).click()
    await expect(settlementNotice.getByText('خوانده شده', { exact: true })).toBeVisible()
    await merchant.reload()
    await expect(settlementNotice.getByText('خوانده شده', { exact: true })).toBeVisible()

    await buyer.goto(`${url('customer')}/installments`)
    const schedule = buyer.getByRole('list', { name: 'جدول اقساط' })
    await expect(schedule.getByRole('listitem')).toHaveCount(4)
    await capture(buyer, 'customer-installments', [390, 1440], '006-008')
    for (let n = 1; n <= 3; n++) {
      const posted = buyer.waitForResponse(
        (r) =>
          r.url().startsWith(endpoint('/customers/me/loans/')) &&
          r.url().endsWith('/repayments') &&
          r.request().method() === 'POST',
      )
      await buyer.getByRole('button', { name: 'پرداخت قسط بعدی' }).click()
      await buyer.getByRole('button', { name: 'تأیید مبلغ و پرداخت آزمایشی' }).click()
      expect((await posted).ok()).toBe(true)
      const outstanding = String((3 - n) * 30_000_000)
      await expect.poll(view).toMatchObject({
        utilizedAmountRial: outstanding, reservedAmountRial: '0', spendableRial: String(110_000_000 + n * 30_000_000),
      })
      await expect.poll(async () => (await loans()).find(item => item.id === loan!.id)?.outstandingRial).toBe(outstanding)
      if (n < 3) await buyer.getByRole('button', { name: 'بررسی وضعیت' }).click()
    }
    await expect
      .poll(async () => {
        const loans = (await (await get(buyer, '/customers/me/loans')).json()) as {
          status: string
          outstandingRial: string
        }[]
        return loans[0]
      })
      .toMatchObject({ status: 'Settled', outstandingRial: '0' })
    await buyer.getByRole('button', { name: 'بررسی وضعیت' }).click()
    await capture(buyer, 'customer-receipts', [390, 1440], '006-008')
    const repayments = (await receipts()).filter((r) => r.purpose === 'InstallmentRepayment')
    expect(repayments).toHaveLength(3)
    for (const repayment of repayments) await deposit(repayment.id)
    const controls = await readCredit<{
      controls: { name: string; matches: boolean; observedRial: string }[]
    }>(office, '/admin/reconciliation/controls')
    const relevant = controls.controls.filter((c) =>
      [
        'PspClearing',
        'CreditUtilization',
        'CustomerReceivable',
        'MerchantPayable',
        'FundingLiability',
      ].includes(c.name),
    )
    expect(relevant).toHaveLength(5)
    // The verification database can contain other synthetic orders. Compare control totals, not global zero balances.
    expect(relevant.every((c) => c.matches)).toBe(true)
    await office.goto(`${url('backoffice')}/reconciliation`)
    await expect(office.getByRole('heading', { name: 'کنترل مانده‌ها' })).toBeVisible()
    await capture(office, 'backoffice-reconciliation', [1440], '006-008')
    if (httpDemo) {
      // Stop active polling during planned downtime without clearing session cookies.
      await Promise.all([buyer, merchant, office, approver, checkout].map(page => page.goto('about:blank')))
      restartHttpDemo()
      await buyer.goto(`${url('customer')}/installments`)
      await expect(schedule.getByRole('listitem')).toHaveCount(4)
      expect((await loans()).find(item => item.id === loan!.id)).toMatchObject({ status: 'Settled', outstandingRial: '0' })
      await office.goto(`${url('backoffice')}/reconciliation`)
      await expect(office.getByRole('heading', { name: 'کنترل مانده‌ها' })).toBeVisible()
    }
  } finally {
    await checkoutContext.close()
    await approverContext.close()
  }
})
