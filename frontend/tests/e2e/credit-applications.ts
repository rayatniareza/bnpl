import { expect, type Page } from '@playwright/test'
import { admin } from './onboarding'
import { mutation } from './phase-three'
import {
  adminCredit,
  creditHome,
  customerAmount,
  myCredit,
  readCredit,
  type ProductOffer,
  type Segment,
} from './credit-fixture'

export type Application = {
  id: string
  version: number
  status: string
  applicationType: Segment
  productVersionId: string
  requestedAmountRial: string
  organizationId?: string
  facilityId?: string
  riskAssessmentId?: string
  riskPolicyVersionId?: string
}

export type Facility = {
  id: string
  sourceApplicationId: string
  facilityType: Segment
  organizationId: string | null
  currency: 'IRR'
  status: string
  creditLimitRial: string
  utilizedAmountRial: string
  reservedAmountRial: string
  blockedAmountRial: string
  rawAvailableRial: string
  spendableRial: string
}

export const customerApplications = `${myCredit}/applications`
export const officeApplications = `${adminCredit}/applications`
export const facilities = (page: Page) =>
  readCredit<{ items: Facility[] }>(page, `${myCredit}/facilities`)

export async function submitCredit(page: Page, product: ProductOffer) {
  await page.goto(`${creditHome}/products`)
  await page.getByLabel('انتخاب نوع اعتبار').selectOption(product.applicationType)
  if (product.applicationType === 'Corporate' && product.organizationId)
    await page.getByLabel('انتخاب سازمان').selectOption(product.organizationId)
  await page.getByTestId(`credit-product-${product.productVersionId}`).click()
  expect(product.maximumEligibleAmountRial).toMatch(/^[1-9]\d*$/)
  await expect(page.getByTestId('credit-amount')).toHaveAttribute('data-rial', product.maximumEligibleAmountRial!)
  await expect(page.getByRole('textbox')).toHaveCount(0)
  const draft = await mutation<Application>(page, customerApplications, () =>
    page.getByTestId('credit-save-draft').click(),
  )
  expect(draft).toMatchObject({
    status: 'Draft',
    requestedAmountRial: product.maximumEligibleAmountRial,
    applicationType: product.applicationType,
    productVersionId: product.productVersionId,
  })
  await expect(page).toHaveURL(`${creditHome}/applications/${draft.id}`)
  await expect(page.getByTestId('credit-submit')).toBeDisabled()
  await expect(page.getByRole('textbox')).toHaveCount(0)
  await page.getByTestId('credit-accept-terms').check()
  const submitted = await mutation<Application>(
    page,
    `${customerApplications}/${draft.id}/submit`,
    () => page.getByTestId('credit-submit').click(),
  )
  expect(submitted).toMatchObject({ id: draft.id, status: 'PendingReview' })
  await expect(page.getByTestId('credit-application-status')).toHaveAttribute(
    'data-status',
    'PendingReview',
  )
  return submitted
}

export async function officeAction<T>(
  page: Page,
  control: string,
  path: string,
  values: Record<string, string> = {},
) {
  await page.getByTestId(control).click()
  const dialog = page.getByRole('dialog')
  for (const [name, value] of Object.entries(values))
    await dialog.locator(`[name="${name}"]`).fill(value)
  const result = await mutation<T>(page, path, () =>
    dialog.getByRole('button', { name: 'تأیید', exact: true }).click(),
  )
  await expect(dialog).toBeHidden()
  return result
}

export async function reviewCredit(page: Page, application: Application) {
  await page.goto(`${admin}/applications/${application.id}`)
  await officeAction(page, 'credit-assign', `${officeApplications}/${application.id}/assign`)
  await expect(page.getByTestId('credit-risk-assessment')).toBeVisible()
  const reviewed = await readCredit<Application>(page, `${officeApplications}/${application.id}`)
  expect(reviewed.riskAssessmentId).toBeTruthy()
  return reviewed
}

export async function approveAndActivate(page: Page, application: Application, approvedAmount = customerAmount) {
  const path = `${officeApplications}/${application.id}`
  const approved = await officeAction<Application>(page, 'credit-approve', `${path}/approve`, {
    approvedAmountRial: approvedAmount,
  })
  expect(approved).toMatchObject({ id: application.id, status: 'Approved' })
  await officeAction(page, 'credit-activate', `${path}/activate`)
}

export async function showFacility(page: Page, facility: Facility) {
  await page.goto(creditHome)
  const card = page.getByTestId(`credit-facility-${facility.id}`)
  await expect(card).toHaveAttribute('data-status', facility.status)
  return card
}

export async function assertDisplayedBalance(page: Page, facility: Facility) {
  const card = await showFacility(page, facility)
  await expect(card.getByTestId('credit-available')).toHaveAttribute(
    'data-rial',
    facility.spendableRial,
  )
  return card
}

export const rejection = {
  reasonCode: 'PolicyDeclined',
  customerVisibleMessage: 'درخواست آزمایشی مطابق ضوابط این طرح پذیرفته نشد.',
  internalNotes: 'SYNTHETIC_OFFICER_ONLY_NOTE_005',
}

export async function declineCredit(page: Page, application: Application) {
  const rejected = await officeAction<Application>(
    page,
    'credit-reject',
    `${officeApplications}/${application.id}/reject`,
    rejection,
  )
  expect(rejected).toMatchObject({ id: application.id, status: 'Rejected' })
}

export async function showOffers(page: Page) {
  await page.goto(creditHome)
  const link = page.locator('a[href="/credit/products"]')
  await expect(link).toBeVisible()
  await link.click()
  await expect(page).toHaveURL(`${creditHome}/products`)
}
