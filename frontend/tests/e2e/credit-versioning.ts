import { expect, type Page } from '@playwright/test'
import { admin } from './onboarding'
import {
  creditCommand,
  creditEvidence,
  individualProduct,
  myCredit,
  offerFor,
  productsApi,
  readCredit,
  type ProductOffer,
  type ProductVersion,
  type TestProduct,
} from './credit-fixture'
import {
  declineCredit,
  officeAction,
  officeApplications,
  reviewCredit,
  submitCredit,
  type Application,
} from './credit-applications'

async function version(owner: Page, approver: Page, product: TestProduct, gracePeriodDays: number) {
  const base = `${productsApi}/${product.id}/versions`
  const draft = await creditCommand<ProductVersion>(owner, base, {
    effectiveFrom: new Date(Date.now() - 60_000).toISOString(),
    minimumCreditLimitRial: '1000000',
    maximumCreditLimitRial: '10000000',
    minimumPurchaseAmountRial: '1000000',
    maximumPurchaseAmountRial: '10000000',
    installmentCount: 4,
    initialPaymentBasisPoints: 2500,
    firstPaymentTiming: 'AtPurchase',
    repaymentFrequency: 'Monthly',
    gracePeriodDays,
    creditValidityDays: 90,
    isRevolving: false,
    allowsPartialCreditUsage: true,
    allowsCombinedPayment: true,
    requiresVerifiedKyc: true,
    requiresOrganizationMembership: false,
    requiresManualApproval: true,
    riskPolicyVersionId: product.riskPolicyVersionId,
  })
  expect(draft.status).toBe('Draft')
  const path = `${base}/${draft.id}`
  await creditCommand(owner, `${path}/submit`, { concurrencyVersion: draft.concurrencyVersion })
  await approver.goto(`${admin}/products/${product.id}`)
  const active = await officeAction<ProductVersion>(
    approver,
    `product-version-approve-${draft.id}`,
    `${path}/approve`,
  )
  expect(active).toMatchObject({ id: draft.id, status: 'Active' })
  return active
}

async function assess(page: Page, owner: Page, product: TestProduct, expected: ProductVersion) {
  const offers = await readCredit<ProductOffer[]>(page, `${myCredit}/products`)
  const matching = offers.filter((offer) => offer.productId === product.id)
  expect(matching).toEqual([
    expect.objectContaining({ productVersionId: expected.id, eligible: true }),
  ])
  const application = await submitCredit(page, matching[0]!)
  const reviewed = await reviewCredit(owner, application)
  expect(reviewed.riskAssessmentId).toBeTruthy()
  expect(reviewed.productVersionId).toBe(expected.id)
  return reviewed
}

export async function productVersioning(page: Page, approver: Page, owner: Page) {
  const reference = await offerFor(page, 'Individual')
  const product = await individualProduct(owner, reference)
  const firstVersion = await version(owner, approver, product, 0)
  const first = await assess(page, owner, product, firstVersion)
  await declineCredit(owner, first)
  await creditCommand(approver, `${productsApi}/${product.id}/versions/${firstVersion.id}/retire`, {})
  const secondVersion = await version(owner, approver, product, 3)
  expect(secondVersion.versionNumber).toBe(firstVersion.versionNumber + 1)
  await creditEvidence(approver, 'g-product-versions')

  const second = await assess(page, owner, product, secondVersion)
  const historical = await readCredit<Application>(owner, `${officeApplications}/${first.id}`)
  expect(historical).toMatchObject({
    productVersionId: firstVersion.id,
    riskAssessmentId: first.riskAssessmentId,
    riskPolicyVersionId: first.riskPolicyVersionId,
    status: 'Rejected',
  })
  expect(second.riskAssessmentId).not.toBe(historical.riskAssessmentId)
  expect(second.riskPolicyVersionId).toBe(product.riskPolicyVersionId)
}
