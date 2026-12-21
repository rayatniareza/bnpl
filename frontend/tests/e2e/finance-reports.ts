import { expect, type Page } from '@playwright/test'
import { inflateRawSync } from 'node:zlib'
import { field } from './browser'
import { consume } from './downloads'
import { endpoint, get } from './onboarding'
import { mutation } from './phase-three'
import {
  amount,
  chooseAccount,
  finance,
  office,
  type Fixture,
  type Journal,
} from './finance-fixture'

export async function positions(page: Page, { debit, credit }: Fixture) {
  const balance = async (id: string) =>
    (await get(page, `${finance}/balances?accountId=${id}`)).json()
  return [await balance(debit.id), await balance(credit.id)]
}

type Movement = {
  journalNumber: string
  debitRial: string
  creditRial: string
  runningRial: string
}
type Report = {
  openingRial: string
  debitRial: string
  creditRial: string
  closingRial: string
  items: Movement[]
}

async function report(page: Page, fixture: Fixture, kind: 'general-ledger' | 'trial-balance') {
  const { date, debit } = fixture
  await page.goto(`${office}/${kind}`)
  await field(page, 'from').fill(date)
  await field(page, 'to').fill(date)
  if (kind === 'general-ledger') await chooseAccount(page, debit)
  const [response] = await Promise.all([
    page.waitForResponse((response) => {
      const url = new URL(response.url())
      const query = url.searchParams
      return (
        response.request().method() === 'GET' &&
        url.origin + url.pathname === endpoint(`${finance}/reports/${kind}`) &&
        query.get('from') === date &&
        query.get('to') === date &&
        (kind !== 'general-ledger' || query.get('accountId') === debit.id)
      )
    }),
    page.getByTestId('report-filter').click(),
  ])
  expect(response.ok()).toBe(true)
  const data: Report = await response.json()
  const totals = page.getByTestId('report-totals')
  await expect(totals).toBeVisible()
  await expect(totals).toHaveAttribute('data-debit', data.debitRial)
  await expect(totals).toHaveAttribute('data-credit', data.creditRial)
  return data
}

export async function trialBalance(page: Page, fixture: Fixture) {
  const data = await report(page, fixture, 'trial-balance')
  expect(data).toMatchObject({
    currency: 'IRR',
    balanced: true,
    differenceRial: '0',
    debitRial: amount,
    creditRial: amount,
  })
  await expect(page.getByTestId('report-totals')).toHaveAttribute('data-difference', '0')
}

// Read the single inline-string sheet directly, without coercing Excel amounts to JS numbers.
function worksheet(file: Buffer) {
  const end = file.lastIndexOf(Buffer.from([0x50, 0x4b, 5, 6]))
  if (end < 0) throw new Error('Invalid XLSX')
  let cursor = file.readUInt32LE(end + 16)
  for (let i = 0; i < file.readUInt16LE(end + 10); i++) {
    const length = file.readUInt16LE(cursor + 28)
    const name = file.toString('utf8', cursor + 46, cursor + 46 + length)
    if (/^xl\/worksheets\/[^/]+\.xml$/.test(name)) {
      const offset = file.readUInt32LE(cursor + 42)
      const start = offset + 30 + file.readUInt16LE(offset + 26) + file.readUInt16LE(offset + 28)
      const data = file.subarray(start, start + file.readUInt32LE(cursor + 20))
      const method = file.readUInt16LE(cursor + 10)
      if (method === 0) return data.toString('utf8')
      if (method === 8)
        return inflateRawSync(data, { maxOutputLength: 1024 * 1024 }).toString('utf8')
    }
    cursor += 46 + length + file.readUInt16LE(cursor + 30) + file.readUInt16LE(cursor + 32)
  }
  throw new Error('Missing ledger worksheet')
}

export async function ledger(page: Page, fixture: Fixture, posted: Journal, reversal: Journal) {
  const data = await report(page, fixture, 'general-ledger')
  expect(data).toMatchObject({
    currency: 'IRR',
    total: 2,
    openingRial: '0',
    debitRial: amount,
    creditRial: amount,
    closingRial: '0',
    items: [
      { journalId: posted.id, debitRial: amount, creditRial: '0', runningRial: amount },
      { journalId: reversal.id, debitRial: '0', creditRial: amount, runningRial: '0' },
    ],
  })
  for (const journal of [posted, reversal])
    await expect(page.getByText(journal.journalNumber, { exact: true }).first()).toBeVisible()
  const file = await consume(page, page.getByTestId('report-export'))
  const rows = await page.evaluate((xml) => {
    const sheet = new DOMParser().parseFromString(xml, 'application/xml')
    if (sheet.querySelector('parsererror, f')) throw new Error('Invalid or formula-based worksheet')
    return [...sheet.querySelectorAll('row')].map((row) =>
      [...row.querySelectorAll('c')].map((cell) => cell.querySelector('t')?.textContent ?? ''),
    )
  }, worksheet(file))
  expect(rows).toHaveLength(5)
  const money = (rial: string) => [rial, `${BigInt(rial) / 10n}.${BigInt(rial) % 10n}`]
  expect(rows[0]!.slice(9)).toEqual([
    'Debit (IRR)',
    'Debit (Toman)',
    'Credit (IRR)',
    'Credit (Toman)',
    'Running (IRR)',
    'Running (Toman)',
  ])
  expect(rows[1]![0]).toBe('Opening')
  expect(rows[1]!.slice(13)).toEqual(money(data.openingRial))
  for (const [index, item] of data.items.entries()) {
    const row = rows[index + 2]!
    expect(row.slice(0, 3)).toEqual([item.journalNumber, fixture.date, fixture.debit.code])
    expect(row.slice(9)).toEqual([item.debitRial, item.creditRial, item.runningRial].flatMap(money))
  }
  expect(rows[4]![0]).toBe('Total')
  expect(rows[4]!.slice(9)).toEqual(
    [data.debitRial, data.creditRial, data.closingRial].flatMap(money),
  )
}

export async function verifyIntegrity(page: Page) {
  await page.goto(`${office}/integrity`)
  const result = await mutation<{ id: string }>(page, `${finance}/integrity/verify`, () =>
    page.getByTestId('integrity-run').click(),
  )
  expect(result).toMatchObject({ valid: true, discrepancyCount: 0, discrepancies: [] })
  await expect(page.getByTestId('integrity-result')).toHaveAttribute('data-valid', 'true')
  return result.id
}
