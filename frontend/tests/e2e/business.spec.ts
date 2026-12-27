import { expect, type Page } from '@playwright/test'
import { consume } from './downloads'
import { account, adminLogin, button, customerLogin, mobileNumber, test } from './browser'
import {
  assertMerchant,
  branchData,
  category,
  developmentReason,
  merchantApi,
  merchantContactChange,
  merchantProfile,
  onboardMerchant,
  openMerchantSmoke,
  provision,
  type Merchant,
} from './merchants'
import { admin, customer, get, me, profile } from './onboarding'
import {
  addEmployee,
  approveCustomer,
  confirmMembership,
  employeeIdentity,
  employeesTab,
  onboardOrganization,
  type Employee,
} from './organizations'
import {
  adminPost,
  date,
  evidence,
  merchant,
  merchantLogin,
  mutation,
  stamp,
  tab,
  transition,
  type Entity,
} from './phase-three'
import { fillEmployeeTemplate } from './workbook'
import { awaitPrivateApi, restartApi } from './restart'

test('003 A: onboard and activate a merchant, then sign in as the provisioned owner', async ({
  page,
  context,
}) => {
  await adminLogin(page)
  const record = await onboardMerchant(page, true)
  const portal = await context.newPage()
  await merchantLogin(portal, record.owner, true, true)
  await assertMerchant(portal, record.profile)
  expect(
    await (await get(portal, `/merchant/me?merchantId=${record.profile.id}`)).json(),
  ).toMatchObject({
    email: 'merchant@example.invalid',
    website: 'https://merchant.example.invalid',
  })
  await evidence(portal, 'merchant-dashboard')
  await portal.goto(`${merchant}/branches`)
  await expect(portal.locator(`a[href="/branches/${record.branch.id}"]`)).toBeVisible()
  await portal.goto(`${merchant}/terminals`)
  await expect(portal.locator(`a[href="/terminals/${record.terminal.id}"]`)).toBeVisible()
})

test('003 B: merchant and branch scope isolate real records', async ({ page, context }) => {
  await adminLogin(page)
  const first = await onboardMerchant(page)
  const secondCategory = await category(page)
  const second = await adminPost<Merchant>(page, merchantApi, merchantProfile(secondCategory.id))
  const secondBranch = await adminPost<Entity>(
    page,
    `${merchantApi}/${second.id}/branches`,
    branchData(true),
  )
  const restrictedBranch = await adminPost<Entity>(
    page,
    `${first.base}/branches`,
    branchData(false),
  )
  const cashier = account()
  await provision(page, first.base, cashier, 'Cashier', first.branch.id)

  const portal = await context.newPage()
  const scope = (id: string) => `?merchantId=${id}`
  await merchantLogin(portal, first.owner, true)
  await assertMerchant(portal, first.profile)
  expect(await (await get(portal, '/merchant/memberships')).json()).toEqual([
    expect.objectContaining({ merchantId: first.profile.id }),
  ])
  await expect(portal.getByText(second.displayName)).toHaveCount(0)
  await get(portal, `/merchant/me${scope(second.id)}`, 404)
  await get(portal, `/merchant/branches/${secondBranch.id}${scope(first.profile.id)}`, 404)
  await get(portal, `/merchant/branches/${restrictedBranch.id}${scope(first.profile.id)}`)

  await portal.getByTestId('merchant-logout').click()
  await expect(portal.getByTestId('merchant-username')).toBeVisible()
  await merchantLogin(portal, cashier, true)
  await portal.goto(`${merchant}/branches`)
  await expect(portal.locator(`a[href="/branches/${first.branch.id}"]`)).toBeVisible()
  await expect(portal.locator(`a[href="/branches/${restrictedBranch.id}"]`)).toHaveCount(0)
  const list = await (await get(portal, `/merchant/branches${scope(first.profile.id)}`)).json()
  expect(list.map((branch: Entity) => branch.id)).toEqual([first.branch.id])
  await get(portal, `/merchant/branches/${restrictedBranch.id}${scope(first.profile.id)}`, 404)
})

test('003 C: active organization and program link an existing eligible customer', async ({
  page,
  context,
}) => {
  const office = await context.newPage()
  await adminLogin(office)
  const identity = employeeIdentity()
  const user = await approveCustomer(page, office, identity)
  const org = await onboardOrganization(office, true)
  const employee = await addEmployee(office, org, identity)
  expect(employee).toMatchObject({ customerId: null, linkingStatus: 'PendingCustomerConfirmation' })
  await evidence(office, 'backoffice-employees')
  await confirmMembership(page, org, employee)
  await evidence(page, 'customer-organization-memberships')
  expect(await (await get(office, `${org.base}/employees/${employee.id}`)).json()).toMatchObject({
    customerId: user.id,
    linkingStatus: 'Linked',
  })
})

type Import = {
  id: string
  status: string
  validRows: number
  invalidRows: number
  importedRows: number
  rows: {
    rowNumber: number
    employeeNumber: string | null
    errors: { column: string; code: string }[]
  }[]
}

test('003 D: downloaded Excel template validates, previews without writes, then imports once', async ({
  page,
}) => {
  // Keep the import operator's request budget independent of previous onboarding scenarios.
  await adminLogin(page, undefined, false, true)
  const org = await onboardOrganization(page, false, true)
  const path = `${org.base}/imports`
  const employees = async (): Promise<{ items: Employee[]; total: number }> =>
    (await get(page, `${org.base}/employees`)).json()
  await page.goto(org.detail)
  await tab(page, 'ورود گروهی')
  const template = await consume(page, page.getByTestId('organization-import-template'))
  const makeRow = () => {
    const identity = employeeIdentity()
    return [
      `00${stamp().toUpperCase()}`,
      'نام آزمایشی',
      'کارمند آزمایشی',
      identity.mobile,
      identity.nationalId,
      'آزمون',
      'کارشناس',
      org.program.programCode,
      '3000000',
      date(-1),
    ]
  }
  const good = makeRow()
  const corrected = makeRow()
  const bad = corrected.map((value, i) => (i === 3 ? 'not-a-mobile' : value))
  const upload = async (rows: string[][]) => {
    await page
      .getByTestId('organization-import-file')
      .setInputFiles(fillEmployeeTemplate(template, rows))
    const result = await mutation<Import>(page, `${path}/preview`, () =>
      page.getByTestId('organization-import-upload').click(),
    )
    await expect(page.getByText(rows[0]![0]!, { exact: true })).toBeVisible()
    return result
  }
  const preview = await upload([good, bad])
  expect(preview).toMatchObject({
    status: 'Preview',
    validRows: 1,
    invalidRows: 1,
    importedRows: 0,
  })
  expect(preview.rows.find((row) => row.rowNumber === 3)?.errors).toContainEqual(
    expect.objectContaining({ column: 'mobile' }),
  )
  const badRow = page
    .getByRole('row')
    .filter({ has: page.getByRole('cell', { name: (3).toLocaleString('fa-IR'), exact: true }) })
  await expect(badRow).toContainText('موبایل')
  await expect(page.getByTestId('organization-import-commit')).toBeDisabled()
  expect((await employees()).total).toBe(0)
  await evidence(page, 'backoffice-excel-import-preview')

  const cleaned = await upload([good, corrected])
  expect(cleaned).toMatchObject({
    status: 'Preview',
    validRows: 2,
    invalidRows: 0,
    importedRows: 0,
  })
  expect((await employees()).total).toBe(0)
  const confirmPath = `${path}/${cleaned.id}/confirm`
  const result = await transition<Import>(
    page,
    page.getByTestId('organization-import-commit'),
    confirmPath,
  )
  expect(result).toMatchObject({ id: cleaned.id, status: 'Confirmed', importedRows: 2 })
  const report = await consume(page, page.getByTestId('organization-import-report'))
  expect(report.subarray(0, 4).equals(Buffer.from([0x50, 0x4b, 3, 4]))).toBe(true)
  await tab(page, employeesTab)
  for (const row of [good, corrected])
    await expect(page.getByText(row[0]!, { exact: true })).toBeVisible()
  const first = await employees()
  expect(first.total).toBe(2)
  expect(first.items.map((row) => row.employeeNumber).sort()).toEqual(
    [good[0], corrected[0]].sort(),
  )
  // Replay the exact previously confirmed request; the UI no longer offers the action after success.
  expect(await adminPost<Import>(page, confirmPath)).toEqual(result)
  expect(await employees()).toEqual(first)
})

test('003 E: an unlinked employee registers by OTP, completes KYC, and confirms one membership', async ({
  page,
  context,
}) => {
  const office = await context.newPage()
  await adminLogin(office)
  const identity = employeeIdentity()
  const org = await onboardOrganization(office, false, true)
  const employee = await addEmployee(office, org, identity)
  expect(employee).toMatchObject({ customerId: null, linkingStatus: 'Unlinked' })
  const user = await approveCustomer(page, office, identity)
  await confirmMembership(page, org, employee)
  const matches = await adminPost<{ total: number; items: { id: string }[] }>(
    office,
    '/admin/customers/search',
    { search: '+98' + identity.mobile.slice(1), page: 1, pageSize: 20 },
  )
  expect(matches.total).toBe(1)
  expect(matches.items.map((item) => item.id)).toEqual([user.id])
  expect(await (await get(office, `${org.base}/employees/${employee.id}`)).json()).toMatchObject({
    customerId: user.id,
    linkingStatus: 'Linked',
  })
})

test('003 F: suspension and termination preserve independent records across API restart', async ({
  page,
  context,
  request,
}) => {
  const office = await context.newPage()
  const portal = await context.newPage()
  await adminLogin(office)
  const record = await onboardMerchant(office)
  await merchantLogin(portal, record.owner, true)
  await assertMerchant(portal, record.profile)
  await office.goto(`${admin}/merchants/${record.profile.id}`)
  const state = await transition<Merchant>(
    office,
    office.getByTestId('merchant-suspend'),
    `${record.base}/suspend`,
    developmentReason,
  )
  expect(state.status).toBe('Suspended')
  const merchantMe = `/merchant/me?merchantId=${record.profile.id}`
  expect(await (await get(portal, merchantMe)).json()).toMatchObject({ status: 'Suspended' })
  const terminalPath = `/merchant/terminals/${record.terminal.id}?merchantId=${record.profile.id}`
  expect(await (await get(portal, terminalPath)).json()).toMatchObject({ operational: false })
  await merchantContactChange(
    portal,
    record.profile.id,
    { email: 'blocked@example.invalid', version: state.version },
    409,
  )
  const restored = await transition<Merchant>(
    office,
    office.getByTestId('merchant-reactivate'),
    `${record.base}/reactivate`,
    developmentReason,
  )
  expect(restored.status).toBe('Active')
  await portal.reload()
  await assertMerchant(portal, record.profile)
  expect(await (await get(portal, terminalPath)).json()).toMatchObject({ operational: true })

  const org = await onboardOrganization(office, false, true)
  const identity = employeeIdentity()
  const before = await approveCustomer(page, office, identity)
  const employee = await addEmployee(office, org, identity)
  await confirmMembership(page, org, employee)
  await office.reload()
  await tab(office, employeesTab)
  const employeeRow = office.getByRole('row').filter({ hasText: employee.employeeNumber })
  await expect(employeeRow).toContainText('فعال')
  const terminated = await transition<Employee>(
    office,
    employeeRow.getByTestId('organization-employee-terminate'),
    `${org.base}/employees/${employee.id}/terminate`,
    'پایان همکاری آزمایشی',
  )
  expect(terminated).toMatchObject({ customerId: before.id, membershipStatus: 'Terminated' })
  expect(await profile(page)).toEqual(before)
  const memberships: Employee[] = await (await get(page, `${me}/organizations`)).json()
  expect(memberships).toEqual([
    expect.objectContaining({ id: employee.id, membershipStatus: 'Terminated' }),
  ])
  expect(memberships[0]).not.toHaveProperty('configuredCeilingRial')
  await page.goto(`${customer}/credit`)
  await expect(page.getByText('هنوز خط اعتباری ندارید')).toBeVisible()
  await expect(page.locator('[data-testid^="credit-facility-"]')).toHaveCount(0)
  await portal.goto(`${merchant}/settlement`)
  await expect(portal.getByRole('heading', { name: 'مطالبات و تسویه‌های آزمایشی' })).toBeVisible()
  expect(await (await get(portal, `/merchant/payables?merchantId=${record.profile.id}`)).json()).toEqual([])

  const original = await (await get(office, record.documentPath)).body()
  expect(original.length).toBeGreaterThan(0)
  const employeePath = `${org.base}/employees/${employee.id}`
  const persistedEmployee = await (await get(office, employeePath)).json()
  expect(persistedEmployee).toMatchObject({
    id: terminated.id,
    version: terminated.version,
    membershipStatus: 'Terminated',
  })
  // Keep the browser tabs idle during intentional downtime to avoid background polling errors.
  await Promise.all([page, office, portal].map((tab) => tab.goto('about:blank')))
  await restartApi(request)
  await awaitPrivateApi(context.request, admin, record.base)
  await Promise.all([
    page.goto(`${customer}/credit`),
    office.goto(`${admin}/merchants/${record.profile.id}`),
    portal.goto(`${merchant}/settlement`),
  ])
  expect(await (await get(office, record.base)).json()).toMatchObject({
    id: record.profile.id,
    status: 'Active',
  })
  expect(await (await get(office, org.base)).json()).toMatchObject({
    id: org.organization.id,
    status: 'Active',
  })
  expect(await (await get(office, employeePath)).json()).toEqual(persistedEmployee)
  expect((await (await get(office, record.documentPath)).body()).equals(original)).toBe(true)
  expect(await profile(page)).toEqual(before)
})

test('003 G: Customer, Backoffice and Merchant sessions coexist and logout is isolated', async ({
  page,
  context,
}) => {
  await customerLogin(page, mobileNumber())
  const office = await context.newPage()
  const portal = await context.newPage()
  await portal.goto(`${merchant}/branches`)
  await expect(portal).toHaveURL(`${merchant}/login`)
  await expect(portal.getByTestId('merchant-username')).toBeVisible()
  await get(portal, '/auth/merchant/me', 401)
  await adminLogin(office)
  await openMerchantSmoke(portal, office)
  const contexts: [Page, string][] = [
    [page, 'customer'],
    [office, 'admin'],
    [portal, 'merchant'],
  ]
  const sessions = await Promise.all(
    contexts.map(
      async ([tab, kind]) => (await (await get(tab, `/auth/${kind}/me`)).json()).sessionId,
    ),
  )
  expect(new Set(sessions).size).toBe(3)
  await portal.getByTestId('merchant-logout').click()
  await expect(portal.getByTestId('merchant-username')).toBeVisible()
  await get(portal, '/auth/merchant/me', 401)
  await page.reload()
  await expect(page.getByTestId('customer-number')).toBeVisible()
  await office.reload()
  await expect(button(office, 'خروج')).toBeVisible()
  for (const [i, [tab, kind]] of contexts.slice(0, 2).entries()) {
    expect((await (await get(tab, `/auth/${kind}/me`)).json()).sessionId).toBe(sessions[i])
  }
})
