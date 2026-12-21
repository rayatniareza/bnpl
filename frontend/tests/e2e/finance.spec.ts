import { expect, type Page } from '@playwright/test'
import { button, field, test } from './browser'
import { admin, get } from './onboarding'
import { adminPost, mutation, transition } from './phase-three'
import { awaitPrivateApi, restartApi } from './restart'
import {
  amount,
  chooseAccount,
  finance,
  journals,
  office,
  operator,
  reject,
  setup,
  type Fixture,
  type Journal,
} from './finance-fixture'
import { ledger, positions, trialBalance, verifyIntegrity } from './finance-reports'

const reason = 'کنترل سند آزمایشی'

async function periods(page: Page, { period }: Fixture) {
  await page.goto(`${office}/periods`)
  await field(page, 'search').fill(period.code)
  await button(page, 'جست‌وجو').click()
  const row = page.getByRole('row').filter({ hasText: period.code })
  await expect(row).toContainText('باز')
  return row
}

async function editor(page: Page, fixture: Fixture, credit: string) {
  await page.goto(`${office}/journals/new`)
  await field(page, 'businessDate').fill(fixture.date)
  await field(page, 'description').first().fill(`سند آزمایشی ${fixture.period.code}`)
  await field(page, 'unit').selectOption('IRR')
  await chooseAccount(page, fixture.debit)
  await field(page, 'debit').first().fill(amount)
  await chooseAccount(page, fixture.credit, 1)
  await field(page, 'credit').nth(1).fill(credit)
  const totals = page.getByTestId('journal-totals')
  await expect(totals).toHaveAttribute('data-debit', amount)
  await expect(totals).toHaveAttribute('data-credit', credit)
  await expect(totals).toHaveAttribute('data-difference', String(BigInt(amount) - BigInt(credit)))
  return totals
}

async function detail(page: Page, journal: Journal) {
  await page.goto(`${office}/journals/${journal.id}`)
  await expect(page.getByTestId('journal-status')).toHaveAttribute('data-status', journal.status)
  await expect(page.getByText(journal.journalNumber, { exact: false }).first()).toBeVisible()
}

async function approve(page: Page, pending: Journal, maker: string, checker: string) {
  await detail(page, pending)
  const posted = await transition<Journal>(
    page,
    page.getByTestId('journal-approve'),
    `${journals}/${pending.id}/approve`,
  )
  expect(posted).toMatchObject({
    id: pending.id,
    status: 'Posted',
    createdBy: maker,
    submittedBy: maker,
    postedBy: checker,
    debitRial: amount,
    creditRial: amount,
    currency: 'IRR',
    lines: pending.lines,
  })
  await expect(page.getByTestId('journal-status')).toHaveAttribute('data-status', 'Posted')
  return posted
}

test('004 §27 A-F: synthetic journal, controls, reversal, reports and restart', async ({
  browser,
  page: owner,
}) => {
  const fixture = await setup(owner)
  const { period, debit, credit, date } = fixture
  const maker = await browser.newPage()
  const checker = await browser.newPage()
  const errors: string[] = []
  for (const page of [maker, checker]) {
    page.on('pageerror', () => errors.push('uncaught exception'))
    page.on('console', (message) => {
      if (message.type() === 'error') errors.push(`console error: ${message.text().split(':')[0]}`)
    })
  }
  try {
    const makerId = await operator(owner, maker, 'Accountant')
    const lines = [
      { accountId: debit.id, direction: 'Debit', amountRial: amount, currency: 'IRR' },
      { accountId: credit.id, direction: 'Credit', amountRial: amount, currency: 'IRR' },
    ]
    const { posted, checkerId, input } =
      await test.step('A: save, submit, deny self-approval and post with a second operator', async () => {
        await periods(maker, fixture)
        const before = await positions(maker, fixture)
        for (const balance of before)
          expect(balance).toMatchObject({ debitRial: '0', creditRial: '0', signedRial: '0' })
        await editor(maker, fixture, amount)
        await maker.screenshot({
          path: 'artifacts/screenshots/RY-BNPL-004/voucher.png',
          fullPage: true,
        })
        const draft = await mutation<Journal & { journalType: string }>(maker, journals, () =>
          maker.getByTestId('journal-save').click(),
        )
        expect(draft).toMatchObject({
          status: 'Draft',
          accountingDate: date,
          periodId: period.id,
          createdBy: makerId,
          lines,
        })
        await expect(maker.getByTestId('journal-status')).toHaveAttribute('data-status', 'Draft')
        expect(await positions(maker, fixture)).toEqual(before)
        const pending = await transition<Journal>(
          maker,
          maker.getByTestId('journal-submit'),
          `${journals}/${draft.id}/submit`,
        )
        expect(pending.status).toBe('PendingApproval')
        await expect(maker.getByTestId('journal-status')).toHaveAttribute(
          'data-status',
          'PendingApproval',
        )
        await expect(maker.getByTestId('journal-approve')).toHaveCount(0)
        await reject(maker, `${journals}/${draft.id}/approve`, { version: pending.version }, 403)
        const checkerId = await operator(owner, checker, 'FinancialApprover')
        expect(checkerId).not.toBe(makerId)

        // Check maker-checker independently of the Accountant's missing approval permission.
        const input = {
          journalType: draft.journalType,
          accountingDate: date,
          description: reason,
          currency: 'IRR',
          lines,
        }
        const own = await adminPost<Journal>(owner, journals, input)
        const ownPath = `${journals}/${own.id}`
        const submitted = await adminPost<Journal>(owner, `${ownPath}/submit`, {
          version: own.version,
        })
        await reject(
          owner,
          `${ownPath}/approve`,
          { version: submitted.version },
          403,
          'ledger.maker_checker',
        )
        const rejected = await adminPost<Journal>(checker, `${ownPath}/reject`, {
          version: submitted.version,
          reason,
        })
        expect(rejected.status).toBe('Rejected')
        expect(await positions(maker, fixture)).toEqual(before)
        const posted = await approve(checker, pending, makerId, checkerId)
        await checker.screenshot({
          path: 'artifacts/screenshots/RY-BNPL-004/posted.png',
          fullPage: true,
        })
        expect(await positions(maker, fixture)).toMatchObject([
          { accountId: debit.id, debitRial: amount, creditRial: '0', signedRial: amount },
          { accountId: credit.id, debitRial: '0', creditRial: amount, signedRial: `-${amount}` },
        ])
        await trialBalance(maker, fixture)
        await maker.screenshot({
          path: 'artifacts/screenshots/RY-BNPL-004/trial.png',
          fullPage: true,
        })
        return { posted, checkerId, input }
      })

    await test.step('B: show the difference and reject an unbalanced submission without posting', async () => {
      const before = await positions(maker, fixture)
      const short = String(BigInt(amount) - 1n)
      const totals = await editor(maker, fixture, short)
      await expect(totals).toContainText(/اختلاف\s*۱\s*ریال/)
      const invalid = await mutation<Journal>(maker, journals, () =>
        maker.getByTestId('journal-save').click(),
      )
      expect(invalid).toMatchObject({
        status: 'Draft',
        lines: [lines[0], { ...lines[1], amountRial: short }],
      })
      await expect(maker).toHaveURL(`${office}/journals/${invalid.id}`)
      await expect(maker.getByTestId('journal-submit')).toBeDisabled()
      const path = `${journals}/${invalid.id}`
      await reject(maker, `${path}/submit`, { version: invalid.version }, 400, 'ledger.unbalanced')
      expect(await (await get(maker, path)).json()).toMatchObject({
        status: 'Draft',
        postedAt: null,
      })
      await adminPost(maker, `${path}/cancel`, { version: invalid.version, reason })
      expect(await positions(maker, fixture)).toEqual(before)
    })

    const reversal =
      await test.step('C: approve a linked reversal once and restore both net balances', async () => {
        await detail(maker, posted)
        await maker.getByTestId('journal-reverse').click()
        const dialog = maker.getByRole('dialog')
        await dialog.locator('[name=businessDate]').fill(date)
        await dialog.locator('[name=reason]').fill(reason)
        const path = `${journals}/${posted.id}/request-reversal`
        const pending = await mutation<Journal>(maker, path, () =>
          dialog.getByRole('button', { name: 'تأیید', exact: true }).click(),
        )
        expect(pending).toMatchObject({
          reversalOfId: posted.id,
          status: 'PendingApproval',
          accountingDate: date,
        })
        const reversed = await approve(checker, pending, makerId, checkerId)
        expect(reversed.id).not.toBe(posted.id)
        await detail(maker, posted)
        await detail(maker, reversed)
        await reject(maker, path, { accountingDate: date, reason }, 409, 'ledger.already_reversed')
        for (const balance of await positions(maker, fixture))
          expect(balance).toMatchObject({ debitRial: amount, creditRial: amount, signedRial: '0' })
        return reversed
      })

    const history = async () => {
      const result = []
      for (const journal of [posted, reversal])
        result.push(await (await get(owner, `${journals}/${journal.id}`)).json())
      return result
    }
    const records = await history()
    const balances = await positions(owner, fixture)
    await test.step('D: close only the fixture period and reject further entries without changing history', async () => {
      const row = await periods(owner, fixture)
      await transition(
        owner,
        row.getByTestId('period-close'),
        `${finance}/periods/${period.id}/close`,
        reason,
      )
      await expect(row).toContainText('بسته')
      await reject(maker, journals, input, 409, 'ledger.period_closed')
      expect(await history()).toEqual(records)
      expect(await positions(owner, fixture)).toEqual(balances)
    })
    await test.step('E: compare opening, movements, running and closing balances with the XLSX', () =>
      ledger(owner, fixture, posted, reversal))
    await test.step('F: run integrity checks around an API restart and compare persisted positions', async () => {
      const first = await verifyIntegrity(owner)
      await owner.screenshot({
        path: 'artifacts/screenshots/RY-BNPL-004/integrity.png',
        fullPage: true,
      })
      await Promise.all([maker, checker, owner].map((tab) => tab.goto('about:blank')))
      await restartApi(owner.request)
      await awaitPrivateApi(owner.request, admin, `${finance}/periods/${period.id}`)
      await detail(maker, posted)
      await detail(checker, reversal)
      expect(await verifyIntegrity(owner)).not.toBe(first)
      expect(await history()).toEqual(records)
      expect(await positions(owner, fixture)).toEqual(balances)
    })
    expect(errors).toEqual([])
  } finally {
    await Promise.all([maker.close(), checker.close()])
  }
})
