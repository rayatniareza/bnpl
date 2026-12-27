import { expect, type Page } from '@playwright/test'
import { creditCommand, creditOperator, creditOwner, offerFor, readCredit } from './credit-fixture'
import { approveAndActivate, reviewCredit, submitCredit } from './credit-applications'
import { onboardMerchant } from './merchants'
import { adminPost, stamp } from './phase-three'
import { get } from './onboarding'
import { approveCustomer, employeeIdentity } from './organizations'
import { capture, url } from './browser'

export async function prepareOperations(
  buyer: Page,
  office: Page,
  approver: Page,
  screenshots = false,
) {
  await creditOwner(office)
  const identity = employeeIdentity()
  const customer = await approveCustomer(buyer, office, identity)
  const application = await submitCredit(buyer, await offerFor(buyer, 'Individual'), '200000000')
  await reviewCredit(office, application)
  await approveAndActivate(office, application, '200000000')
  const day = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'Asia/Tehran',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date())
  const tomorrow = new Date(Date.parse(`${day}T00:00:00Z`) + 86_400_000).toISOString().slice(0, 10)
  type Period = { startDate: string; endDateExclusive: string; status: string }
  let applicable: Period | undefined
  for (let page = 1; page <= 100 && !applicable; page++) {
    const result = (await (
      await get(office, `/admin/finance/periods?page=${page}&pageSize=100`)
    ).json()) as { items: Period[]; total: number }
    applicable = result.items.find((p) => p.startDate <= day && day < p.endDateExclusive)
    if (page * 100 >= result.total) break
  }
  if (applicable)
    expect(applicable.status, 'Synthetic checkout needs an open accounting period').toBe('Open')
  else
    await adminPost(office, '/admin/finance/periods', {
      code: `E2E${stamp()}`,
      displayName: 'دوره آزمایش چرخه خرید',
      startDate: day,
      endDateExclusive: tomorrow,
    })

  await creditOperator(office, approver, 'TreasuryApprover', 'SettlementApprover')
  type Transfer = { id: string; status: string }
  for (const [type, amountRial] of [
    ['InternalCapital', '50000000'],
    ['ExternalBank', '70000000'],
  ]) {
    const source = await adminPost<{ id: string }>(office, '/admin/treasury/sources', {
      code: `E2E-${stamp()}`,
      name: `منبع آزمایشی ${type}`,
      type,
      agreementReference: 'playwright',
      effectiveFrom: day,
      effectiveTo: tomorrow,
      ceilingRial: amountRial,
      annualCostBasisPoints: 0,
    })
    const transfer = await creditCommand<Transfer>(office, '/admin/treasury/transfers', {
      sourceId: source.id,
      amountRial,
    })
    await approver.goto(`${url('backoffice')}/treasury`)
    const line = approver
      .locator('div')
      .filter({ has: approver.locator('bdi').getByText(transfer.id, { exact: true }) })
      .filter({ has: approver.getByRole('button', { name: 'تأیید انتقال', exact: true }) })
      .last()
    approver.once('dialog', (dialog) => dialog.accept())
    await line.getByRole('button', { name: 'تأیید انتقال', exact: true }).click()
    await expect
      .poll(
        async () =>
          (await readCredit<Transfer[]>(office, '/admin/treasury/transfers')).find(
            (t) => t.id === transfer.id,
          )?.status,
      )
      .toBe('Completed')
  }
  if (screenshots) {
    await office.goto(`${url('backoffice')}/treasury`)
    await expect(office.getByRole('heading', { name: 'منابع مالی' })).toBeVisible()
    await capture(office, 'backoffice-funding', [1440], '006-008')
  }
  const sale = await onboardMerchant(office, false, true)
  return { customer, mobile: identity.mobile, sale, day }
}
