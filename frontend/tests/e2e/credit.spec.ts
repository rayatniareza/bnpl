import { expect, type Page } from '@playwright/test'
import { capture, customerLogin, mobileNumber, test, url } from './browser'
import { randomUUID } from 'node:crypto'
import {
  adminCredit,
  creditCommand,
  creditEvidence,
  creditHome,
  creditOffice,
  creditOperator,
  creditOwner,
  customerAmount,
  myCredit,
  offerFor,
  readCredit,
  verifiedCustomer,
  verifiedEmployee,
} from './credit-fixture'
import {
  approveAndActivate,
  assertDisplayedBalance,
  customerApplications,
  declineCredit,
  facilities,
  officeAction,
  officeApplications,
  rejection,
  reviewCredit,
  showOffers,
  submitCredit,
  type Facility,
} from './credit-applications'
import { productVersioning } from './credit-versioning'

const balances = {
  creditLimitRial: customerAmount,
  utilizedAmountRial: '0',
  reservedAmountRial: '0',
  blockedAmountRial: '0',
  rawAvailableRial: customerAmount,
  spendableRial: customerAmount,
  currency: 'IRR',
}

const customerFacility = (page: Page, id: string) =>
  readCredit<Facility>(page, `${myCredit}/facilities/${id}`)

test('005 §39 A, B, E, F: approve independent credit, adjust with two operators, freeze and reactivate', async ({
  browser,
  context,
  page: customer,
}) => {
  const owner = await context.newPage()
  await creditOwner(owner)
  const employee = await verifiedEmployee(customer, owner)
  const individual =
    await test.step('A: review four-installment risk and activate individual capacity', async () => {
      await showOffers(customer)
      const application = await submitCredit(customer, await offerFor(customer, 'Individual'))
      await customer.goto(url('customer'))
      const pending = customer.getByTestId('home-credit-offers').locator(`a[href="/credit/applications/${application.id}"]`)
      await expect(pending).toContainText('در انتظار بررسی')
      const review = await reviewCredit(owner, application)
      expect(review.riskAssessmentId).toBeTruthy()
      await creditEvidence(owner, 'a-risk-review')
      await approveAndActivate(owner, application)
      const { items } = await facilities(customer)
      expect(items).toHaveLength(1)
      const [facility] = items
      expect(facility).toMatchObject({
        ...balances,
        sourceApplicationId: application.id,
        facilityType: 'Individual',
        organizationId: null,
        status: 'Active',
      })
      await assertDisplayedBalance(customer, facility!)
      await creditEvidence(customer, 'a-individual-credit')
      return facility!
    })

  await test.step('B: review confirmed organization eligibility and keep corporate capacity separate', async () => {
    const offer = await offerFor(customer, 'Corporate', employee.organization.id)
    const application = await submitCredit(customer, offer)
    const review = await reviewCredit(owner, application)
    expect(review).toMatchObject({ organizationId: employee.organization.id })
    await expect(
      owner.getByText(employee.organization.displayName, { exact: false }).first(),
    ).toBeVisible()
    await approveAndActivate(owner, application)
    const { items } = await facilities(customer)
    expect(items).toHaveLength(2)
    const corporate = items.find((facility) => facility.sourceApplicationId === application.id)!
    expect(corporate).toMatchObject({
      ...balances,
      facilityType: 'Corporate',
      organizationId: employee.organization.id,
      status: 'Active',
    })
    expect(await customerFacility(customer, individual.id)).toMatchObject(balances)
    await assertDisplayedBalance(customer, corporate)
    await expect(customer.getByTestId(`credit-facility-${individual.id}`)).toBeVisible()
    await creditEvidence(customer, 'b-corporate-credit')
    await customer.goto(url('customer'))
    const corporateCard = customer.getByTestId('home-credit-offers').getByTestId(`credit-facility-${corporate.id}`)
    await expect(corporateCard).toContainText(employee.organization.displayName)
    await expect(corporateCard.getByTestId('credit-available')).toHaveAttribute('data-rial', corporate.spendableRial)
    await capture(customer, 'customer/home-corporate-credit', [390, 1440], '009.3')
  })

  const officers = await browser.newContext({ locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
  const approvers = await browser.newContext({ locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
  const maker = await officers.newPage()
  const checker = await approvers.newPage()
  const clientErrors: string[] = []
  for (const extra of [officers, approvers]) {
    extra.on('weberror', () => clientErrors.push('uncaught exception'))
    extra.on('console', (message) => {
      if (message.type() === 'error') clientErrors.push('console error')
    })
  }
  const facilityPath = `${creditOffice}/${individual.id}`
  const apiPath = `${adminCredit}/facilities/${individual.id}`
  try {
    const approverId = await creditOperator(owner, checker, 'CreditApprover')
    const makerId = await creditOperator(owner, maker, 'CreditOfficer', 'CreditApprover')
    expect(approverId).not.toBe(makerId)

    const increased =
      await test.step('E: deny self-approval, approve with a second identity and verify audit', async () => {
        const adjustments = `${adminCredit}/adjustments`
        const amountRial = '1000000'
        await maker.goto(facilityPath)
        const request = await officeAction<{ id: string; requestedBy: string; status: string }>(
          maker,
          'credit-request-adjustment',
          adjustments,
          { amountRial, reason: 'افزایش سقف آزمایشی' },
        )
        expect(request).toMatchObject({ requestedBy: makerId, status: 'Pending' })
        const approvalPath = `${adjustments}/${request.id}/approve`
        await expect(maker.getByTestId('credit-approve-adjustment')).toHaveCount(0)
        const denied = await creditCommand<{ code: string }>(
          maker,
          approvalPath,
          { idempotencyKey: randomUUID() },
          { status: 403 },
        )
        expect(denied.code).toBe('credit.adjustment_self_approval')
        expect(await customerFacility(customer, individual.id)).toMatchObject(balances)

        await checker.goto(facilityPath)
        const approved = await officeAction(checker, 'credit-approve-adjustment', approvalPath)
        expect(approved).toMatchObject({
          id: request.id,
          approvedBy: approverId,
          status: 'Approved',
        })
        const updated = await customerFacility(customer, individual.id)
        expect(updated).toMatchObject({ creditLimitRial: '4000000', spendableRial: '4000000' })
        const audit = await readCredit<{ items: unknown[] }>(
          owner,
          `/admin/audit-events?module=Credit&targetId=${request.id}`,
        )
        expect(audit.items).toEqual(
          expect.arrayContaining([
            expect.objectContaining({
              actorId: makerId,
              action: 'CreditAdjustmentRequested',
              outcome: 'Success',
            }),
            expect.objectContaining({
              actorId: approverId,
              action: 'CreditAdjustmentApproved',
              outcome: 'Success',
            }),
          ]),
        )
        await assertDisplayedBalance(customer, updated)
        await creditEvidence(customer, 'e-adjusted-limit')
        return updated
      })

    await test.step('F: freeze spendable credit without losing balances, then reactivate current capacity', async () => {
      await checker.goto(facilityPath)
      await officeAction(checker, 'credit-freeze', `${apiPath}/freeze`, { reason: 'توقف آزمایشی' })
      const frozen = await customerFacility(customer, individual.id)
      const {
        creditLimitRial,
        utilizedAmountRial,
        reservedAmountRial,
        blockedAmountRial,
        rawAvailableRial,
      } = increased
      expect(frozen).toMatchObject({
        creditLimitRial,
        utilizedAmountRial,
        reservedAmountRial,
        blockedAmountRial,
        rawAvailableRial,
        status: 'Frozen',
        spendableRial: '0',
      })
      await assertDisplayedBalance(customer, frozen)
      await creditEvidence(customer, 'f-frozen-credit')
      await customer.goto(url('customer'))
      const frozenCard = customer.getByTestId('home-credit-offers').getByTestId(`credit-facility-${frozen.id}`)
      await expect(frozenCard).toHaveAttribute('data-status', 'Frozen')
      await expect(frozenCard.getByTestId('credit-available')).toHaveAttribute('data-rial', '0')
      await officeAction(checker, 'credit-reactivate', `${apiPath}/unfreeze`, {
        reason: 'فعال‌سازی آزمایشی',
      })
      const restored = await customerFacility(customer, individual.id)
      expect(restored).toMatchObject({
        creditLimitRial,
        utilizedAmountRial,
        reservedAmountRial,
        blockedAmountRial,
        rawAvailableRial,
        status: 'Active',
        spendableRial: increased.spendableRial,
      })
      await assertDisplayedBalance(customer, restored)
    })
  } finally {
    await Promise.all([officers.close(), approvers.close()])
  }
  expect(clientErrors).toEqual([])
})

test('005 §39 C: unverified customer sees the KYC blocker and gains no facility', async ({
  page,
}) => {
  await customerLogin(page, mobileNumber())
  await showOffers(page)
  const offer = await offerFor(page, 'Individual')
  expect(offer.eligible).toBe(false)
  expect(offer.reasonCodes).toContain('VERIFIED_KYC_REQUIRED')
  const control = page.getByTestId(`credit-product-${offer.productVersionId}`)
  await expect(control).toBeDisabled()
  await expect(page.getByText(/احراز هویت/).first()).toBeVisible()
  expect((await facilities(page)).items).toEqual([])
  await creditEvidence(page, 'c-kyc-blocker')
})

test('005 §39 D: rejection exposes only the customer-facing reason', async ({ context, page }) => {
  const owner = await context.newPage()
  await creditOwner(owner)
  await verifiedCustomer(page, owner)
  await showOffers(page)
  const application = await submitCredit(page, await offerFor(page, 'Individual'))
  await reviewCredit(owner, application)
  await declineCredit(owner, application)
  const decision = await readCredit(owner, `${officeApplications}/${application.id}`)
  expect(JSON.stringify(decision)).toContain(rejection.internalNotes)

  await page.goto(`${creditHome}/applications/${application.id}`)
  await expect(page.getByTestId('credit-application-status')).toHaveAttribute(
    'data-status',
    'Rejected',
  )
  await expect(page.getByText(rejection.customerVisibleMessage, { exact: true })).toBeVisible()
  await expect(page.getByText(rejection.internalNotes)).toHaveCount(0)
  const visible = await readCredit(page, `${customerApplications}/${application.id}`)
  expect(JSON.stringify(visible)).not.toContain(rejection.internalNotes)
  expect((await facilities(page)).items).toEqual([])
  await creditEvidence(page, 'd-decision')
})

test('005 §39 G: newer product version applies only to new requests', async ({
  browser,
  context,
  page,
}) => {
  const owner = await context.newPage()
  await creditOwner(owner)
  await verifiedCustomer(page, owner)
  const second = await browser.newPage({ locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
  try {
    await creditOperator(owner, second, 'CreditApprover')
    await productVersioning(page, second, owner)
  } finally {
    await second.close()
  }
})
