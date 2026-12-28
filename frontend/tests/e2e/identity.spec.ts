import { expect, type Page } from '@playwright/test'
import { setTimeout as delay } from 'node:timers/promises'
import {
  account,
  adminLogin,
  button,
  capture,
  customerLogin,
  field,
  mobileNumber,
  secret,
  test,
} from './browser'
import {
  admin,
  application,
  assign,
  completeProfile,
  confirm,
  customer,
  documents,
  endpoint,
  find,
  get,
  me,
  newSubmission,
  preview,
  profile,
  review,
  sides,
  submit,
  upload,
} from './onboarding'
import { awaitPrivateApi, restartApi } from './restart'

async function logout(page: Page) {
  await page.goto(`${customer}/profile`)
  await page.getByTestId('logout').click()
  await expect(page.getByTestId('mobile')).toBeVisible()
  await get(page, me, 401)
}

test('A registration, B returning customer, C profile, D documents, E development approval', async ({
  page,
  context,
}) => {
  test.setTimeout(300000)
  const mobile = mobileNumber()
  const { user, next } = await test.step('A: new customer begins onboarding', async () => {
    const next = await customerLogin(page, mobile, true)
    await get(page, '/auth/customer/me')
    const user = await profile(page)
    expect(user.status).toBe('PendingOnboarding')
    expect(user.onboarding.nextAction).toBe('CompleteProfile')
    await expect(page.getByTestId('home-kyc-banner')).toBeVisible()
    await capture(page, 'customer-dashboard')
    await capture(page, 'customer/home-before-kyc', [390, 1440], '009.3')
    await page.getByTestId('home-kyc-banner').click()
    await expect(page.getByTestId('next-action')).toBeVisible()
    await page.goto(`${customer}/sessions`)
    await expect(page.getByTestId('current-session')).toBeVisible()
    await capture(page, 'customer-sessions')
    await page.goto(`${customer}/profile`)
    await expect(page.getByTestId('logout')).toBeVisible()
    await capture(page, 'customer-profile')
    return { user, next }
  })
  const office = await context.newPage()
  await test.step('B: repeat login maps to exactly one customer', async () => {
    await logout(page)
    await delay(Math.max(0, next - Date.now()))
    await customerLogin(page, mobile)
    expect(await profile(page)).toMatchObject({ id: user.id, customerNumber: user.customerNumber })
    await adminLogin(office, undefined, true)
    await expect(office.getByText('کل مشتریان', { exact: true })).toBeVisible()
    await capture(office, 'backoffice-dashboard')
    await capture(office, 'backoffice/dashboard', [390, 1440], '009.3')
    const { token } = await (await get(office, '/auth/admin/csrf')).json()
    const result = await office.request.post(endpoint('/admin/customers/search'), {
      headers: { Origin: admin, 'X-CSRF-TOKEN': token },
      data: { search: '+98' + mobile.slice(1), page: 1, pageSize: 20 },
    })
    expect(result.ok()).toBe(true)
    expect((await result.json()).total).toBe(1)
  })
  await test.step('C: save and reload personal information', () => completeProfile(page, true))
  const kyc = await test.step('D: upload, reload and submit', () => documents(page, true))
  const reference = await test.step('KYC follow-up is persisted and visible after reload', async () => {
    await page.goto(`${customer}/kyc`)
    await button(page, 'ثبت درخواست پیگیری').click()
    const tracking = page.getByTestId('kyc-follow-up-reference')
    await expect(tracking).toBeVisible()
    const reference = (await tracking.innerText()).trim()
    expect(reference).not.toBe('')
    await capture(page, 'customer/kyc-follow-up', [390, 1440], '009.3')
    await page.reload()
    await expect(tracking).toHaveText(reference)
    await expect(button(page, 'ثبت درخواست پیگیری')).toHaveCount(0)
    return reference
  })
  await test.step('E: approve both documents and development application', async () => {
    await find(office, user, undefined, true)
    await expect(button(office, 'تعلیق حساب')).toBeVisible()
    await capture(office, 'backoffice-customer-detail')
    await find(office, user, kyc.id, true)
    await assign(office)
    await expect(office.getByText(reference, { exact: true })).toBeVisible()
    await capture(office, 'backoffice/kyc-follow-up', [390, 1440], '009.3')
    await button(office, 'اتمام رسیدگی به پیگیری').click()
    await confirm(office, `/${reference}/resolve`)
    await page.reload()
    await expect(page.getByText('رسیدگی‌شده', { exact: true })).toBeVisible()
    await expect(office.getByTestId(`doc-${sides[0]}`)).toBeVisible()
    await capture(office, 'backoffice-review')
    for (const side of sides) await review(office, side, undefined, side === sides[0])
    await button(office, 'تأیید درخواست').click()
    await confirm(office, `/${kyc.id}/approve`)
    await page.reload()
    await expect(page.getByTestId('kyc-status')).toHaveAttribute('data-status', 'Approved')
    expect(await application(page)).toMatchObject({
      status: 'Approved',
      verificationMode: 'DevelopmentManualReview',
    })
    await capture(page, 'customer-approved')
    await page.goto(customer)
    await expect(page.getByTestId('home-kyc-banner')).toHaveCount(0)
    const summary = page.getByRole('region', { name: 'خلاصه مالی' })
    await expect(summary).toBeVisible()
    await expect(summary.getByRole('heading', { name: 'خریدهای اخیر' })).toHaveCount(0)
    await expect(summary.getByRole('heading', { name: 'اقساط پیش رو و معوق' })).toHaveCount(0)
    await capture(page, 'customer/approved-home', [390, 1440], '009.3')
  })
})

test('F: correction and replacement retain prior decisions and documents', async ({
  page,
  context,
}) => {
  const old = await newSubmission(page)
  const office = await context.newPage()
  await adminLogin(office)
  await find(office, await profile(page), old.id)
  await assign(office)
  const reason = 'تصویر روی کارت آزمایشی را جایگزین کنید'
  await review(office, sides[0], reason)
  await button(office, 'درخواست اصلاح اطلاعات').click()
  await confirm(office, '/request-changes', reason)
  await page.reload()
  await expect(page.getByTestId('customer-message')).toContainText(reason)
  await page.getByTestId('start-kyc').click()
  await upload(page, sides[0], true)
  const revised = await submit(page)
  expect(revised.applicationVersion).toBeGreaterThan(old.applicationVersion)
  const front = old.documents.find((d) => d.documentType === sides[0])!
  expect(revised.documents.map((d) => d.id)).not.toContain(front.id)
  await page.reload()
  await expect(page.getByTestId('kyc-history')).toContainText(reason)
  const history = await (await get(page, `${me}/kyc/history`)).json()
  expect(history).toContainEqual(
    expect.objectContaining({
      id: old.id,
      status: 'ChangesRequested',
      customerVisibleMessage: reason,
      documents: expect.arrayContaining([
        expect.objectContaining({ id: front.id, reviewStatus: 'ReplacementRequested' }),
      ]),
    }),
  )
})

test('G: suspension invalidates the session; activation permits a fresh login', async ({
  page,
  context,
}) => {
  const mobile = mobileNumber()
  const next = await customerLogin(page, mobile)
  const user = await profile(page)
  const office = await context.newPage()
  await adminLogin(office)
  await find(office, user)
  await button(office, 'تعلیق حساب').click()
  await confirm(office, '/suspend', 'درخواست آزمایشی تعلیق')
  await get(page, '/auth/customer/me', 401)
  await get(page, me, 401)
  await button(office, 'فعال‌سازی حساب').click()
  await confirm(office, '/activate', 'پایان بررسی آزمایشی')
  await get(page, me, 401)
  await delay(Math.max(0, next - Date.now()))
  await customerLogin(page, mobile)
  expect((await profile(page)).id).toBe(user.id)
})

test('H: CustomerSupport may read customers but cannot approve KYC', async ({ page, context }) => {
  const kyc = await newSubmission(page)
  const user = await profile(page)
  const office = await context.newPage()
  await adminLogin(office)
  await office.goto(`${admin}/roles`)
  await button(office, 'نمایش دسترسی‌ها').first().click()
  await expect(office.getByRole('dialog').getByRole('checkbox').first()).toBeVisible()
  await capture(office, 'backoffice-role-matrix')
  await office.goto(`${admin}/users`)
  await expect(office.getByRole('table')).toBeVisible()
  await capture(office, 'backoffice-users')
  const staff = account()
  await button(office, 'ایجاد کاربر').click()
  await field(office, 'username').fill(staff.username)
  await field(office, 'displayName').fill('پشتیبان آزمایشی')
  await secret(field(office, 'password'), staff.password)
  await office.locator('input[value=CustomerSupport]').check()
  await confirm(office, '/admin/users')
  await button(office, 'خروج').click()
  await expect(field(office, 'username')).toBeVisible()
  await adminLogin(office, staff)
  const session = await (await get(office, '/auth/admin/me')).json()
  expect(session.roles).toEqual(['CustomerSupport'])
  await find(office, user)
  await get(office, `/admin/customers/${user.id}`)
  await office.goto(`${admin}/kyc/${kyc.id}`)
  await expect(office.getByRole('heading', { name: /اطلاعات ارسالی/ })).toBeVisible()
  for (const action of ['شروع بررسی', 'تأیید درخواست', 'رد درخواست', 'درخواست اصلاح اطلاعات']) {
    await expect(button(office, action)).toHaveCount(0)
  }
  const { token } = await (await get(office, '/auth/admin/csrf')).json()
  const denied = await office.request.post(endpoint(`/admin/kyc/applications/${kyc.id}/approve`), {
    headers: { Origin: admin, 'X-CSRF-TOKEN': token },
    data: {},
  })
  expect(denied.status()).toBe(403)
  expect((await application(page)).status).toBe('Submitted')
})

test('I: customer and admin sessions survive only the other identity logging out', async ({
  page,
  context,
}) => {
  const office = await context.newPage()
  await customerLogin(page, mobileNumber())
  const user = await profile(page)
  const username = await adminLogin(office)
  const adminMe = '/auth/admin/me'
  const staff = await (await get(office, adminMe)).json()
  expect(staff.username).toBe(username)
  expect((await profile(page)).id).toBe(user.id)
  await logout(page)
  await office.reload()
  await expect(button(office, 'خروج')).toBeVisible()
  expect((await (await get(office, adminMe)).json()).id).toBe(staff.id)
  await customerLogin(page, mobileNumber())
  const second = await profile(page)
  expect(second.id).not.toBe(user.id)
  await button(office, 'خروج').click()
  await expect(field(office, 'username')).toBeVisible()
  await get(office, adminMe, 401)
  await page.reload()
  await expect(page.getByTestId('customer-number')).toBeVisible()
  expect((await profile(page)).id).toBe(second.id)
})

test('J: API restart preserves sessions, customer data, document bytes and audit history', async ({
  page,
  context,
  request,
}) => {
  const kyc = await newSubmission(page)
  const user = await profile(page)
  const office = await context.newPage()
  await adminLogin(office)
  const events = `/admin/audit-events?targetId=${kyc.id}&action=KycSubmitted`
  const audit = async () =>
    (await (await get(office, events)).json()).items.map((e: { id: string }) => e.id)
  const before = await audit()
  expect(before.length).toBeGreaterThan(0)
  const images = async () =>
    Promise.all(kyc.documents.map(async (d) => (await get(page, `${me}/documents/${d.id}`)).body()))
  const originals = await images()
  await page.goto('about:blank')
  await office.goto('about:blank')
  await restartApi(request)
  await awaitPrivateApi(context.request, customer, me)
  await page.goto(`${customer}/documents`)
  for (const side of sides) await preview(page.getByTestId(`preview-${side}`))
  expect(await profile(page)).toEqual(user)
  expect(await application(page)).toEqual(kyc)
  const restored = await images()
  originals.forEach((bytes, i) => expect(bytes.equals(restored[i]!)).toBe(true))
  await office.goto(`${admin}/audit`)
  await expect(office.getByRole('table')).toBeVisible()
  expect(await audit()).toEqual(expect.arrayContaining(before))
  await capture(office, 'backoffice-audit')
})
