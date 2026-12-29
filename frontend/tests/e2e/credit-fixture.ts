import { expect, type Page } from '@playwright/test'
import { account, adminLogin, api, button, capture, field, httpDemo, secret } from './browser'
import { admin, confirm, customer, endpoint, get, me } from './onboarding'
import {
  addEmployee,
  approveCustomer,
  confirmMembership,
  employeeIdentity,
  onboardOrganization,
} from './organizations'
import { randomUUID } from 'node:crypto'
import { stamp } from './phase-three'

export const creditOffice = `${admin}/credit`
export const creditHome = `${customer}/credit`
export const adminCredit = '/admin/credit'
export const myCredit = `${me}/credit`
export const productsApi = '/admin/products'
export const customerAmount = '3000000'

export type Segment = 'Individual' | 'Corporate'
export type ProductOffer = {
  productId: string
  productVersionId: string
  productType: string
  applicationType: Segment
  displayName: string
  eligible: boolean
  maximumEligibleAmountRial: string | null
  reasonCodes: string[]
  organizationId?: string
  employeeMembershipId?: string
  organizationProgramId?: string
}

export async function offerFor(page: Page, type: Segment, organizationId?: string) {
  const offers = await readCredit<ProductOffer[]>(page, `${myCredit}/products`)
  const found = offers.find(
    (offer) =>
      offer.productType === 'PayInFour' &&
      offer.applicationType === type &&
      (!organizationId || offer.organizationId === organizationId),
  )
  expect(found, `${type} four-installment offer`).toBeDefined()
  return found!
}

export async function creditOwner(page: Page) {
  // These scenarios create real persisted records and must stay on the local dev stack.
  if (!httpDemo) expect(new URL(api).hostname).toMatch(/^(localhost|127\.0\.0\.1)$/)
  await adminLogin(page)
}

export async function verifiedCustomer(page: Page, office: Page) {
  return approveCustomer(page, office, employeeIdentity())
}

export async function verifiedEmployee(page: Page, office: Page) {
  const identity = employeeIdentity()
  const user = await approveCustomer(page, office, identity)
  const organization = await onboardOrganization(office, false, true)
  const employee = await addEmployee(office, organization, identity)
  await confirmMembership(page, organization, employee)
  return { user, ...organization, employee }
}

type Role = 'CreditOfficer' | 'CreditApprover' | 'TreasuryApprover' | 'SettlementApprover'

export async function creditOperator(owner: Page, page: Page, ...roles: Role[]) {
  const credentials = account()
  await owner.goto(`${admin}/users`)
  await button(owner, 'ایجاد کاربر').click()
  await field(owner, 'username').fill(credentials.username)
  await field(owner, 'displayName').fill('کاربر اعتباری آزمایشی')
  await secret(field(owner, 'password'), credentials.password)
  for (const role of roles) await owner.locator(`input[value=${role}]`).check()
  await confirm(owner, '/admin/users')
  await adminLogin(page, credentials)
  const result = await (await get(page, '/auth/admin/me')).json()
  expect(result.mustChangePassword).toBe(false)
  expect([...result.roles].sort()).toEqual([...roles].sort())
  return result.id as string
}

export const creditEvidence = (page: Page, name: string) => capture(page, name, [390, 1440], '005')

export async function readCredit<T>(page: Page, path: string): Promise<T> {
  return (await get(page, path)).json() as Promise<T>
}

export async function creditCommand<T>(
  page: Page,
  path: string,
  data: unknown,
  {
    method = 'POST',
    status,
    context = 'admin',
  }: {
    method?: string
    status?: number
    context?: 'admin' | 'customer'
  } = {},
): Promise<T> {
  const { token } = await readCredit<{ token: string }>(page, `/auth/${context}/csrf`)
  const response = await page.request.fetch(endpoint(path), {
    method,
    headers: {
      Origin: new URL(context === 'admin' ? admin : customer).origin,
      'X-CSRF-TOKEN': token,
      'Idempotency-Key': randomUUID(),
    },
    data,
  })
  if (status === undefined)
    expect(response.ok(), `${method} ${path}: ${response.status()}`).toBe(true)
  else expect(response.status(), `${method} ${path}`).toBe(status)
  return (response.status() === 204 ? undefined : await response.json()) as T
}

type Product = { id: string; code: string; displayName: string }
export type ProductVersion = {
  id: string
  versionNumber: number
  concurrencyVersion: number
  status: string
}

// Versioning uses a test-owned product, never a shared reference product or policy.
export async function individualProduct(page: Page, offer: ProductOffer) {
  const reference = await readCredit<{ versions: { id: string; riskPolicyVersionId: string }[] }>(
    page,
    `${productsApi}/${offer.productId}`,
  )
  const riskPolicyVersionId = reference.versions.find(
    (v) => v.id === offer.productVersionId,
  )?.riskPolicyVersionId
  expect(riskPolicyVersionId).toBeTruthy()
  const code = `E2E${stamp().toUpperCase()}`
  return {
    ...(await creditCommand<Product>(page, productsApi, {
      code,
      displayName: `چهار قسط آزمایشی ${code}`,
      description: 'طرح ساختگی آزمون مرورگر',
      productType: 'PayInFour',
      segment: 'Individual',
    })),
    riskPolicyVersionId: riskPolicyVersionId!,
  }
}

export type TestProduct = Awaited<ReturnType<typeof individualProduct>>
