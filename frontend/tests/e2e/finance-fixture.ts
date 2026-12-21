import { expect, type Page } from '@playwright/test'
import { randomInt, randomUUID } from 'node:crypto'
import { account, adminLogin, api, button, field, secret } from './browser'
import { admin, confirm, endpoint, get } from './onboarding'
import { adminPost, stamp, type Entity } from './phase-three'

export const finance = '/admin/finance'
export const office = `${admin}/finance`
export const journals = `${finance}/journals`
export const amount = '1234567'
export type Leaf = Entity & { code: string }
export type Journal = Entity & { journalNumber: string; lines: unknown[] }
type Period = Entity & { startDate: string; endDateExclusive: string; code: string }

export async function operator(owner: Page, page: Page, role: 'Accountant' | 'FinancialApprover') {
  const credentials = account()
  await owner.goto(`${admin}/users`)
  await button(owner, 'ایجاد کاربر').click()
  await field(owner, 'username').fill(credentials.username)
  await field(owner, 'displayName').fill(`آزمایشی ${role}`)
  await secret(field(owner, 'password'), credentials.password)
  await owner.locator(`input[value=${role}]`).check()
  await confirm(owner, '/admin/users')
  await adminLogin(page, credentials)
  const profile = await (await get(page, '/auth/admin/me')).json()
  expect(profile).toMatchObject({
    username: credentials.username,
    roles: [role],
    mustChangePassword: false,
  })
  return profile.id as string
}

export async function reject(
  page: Page,
  path: string,
  data: unknown,
  status: number,
  code?: string,
) {
  const { token } = await (await get(page, '/auth/admin/csrf')).json()
  const result = await page.request.post(endpoint(path), {
    headers: { Origin: admin, 'X-CSRF-TOKEN': token, 'Idempotency-Key': randomUUID() },
    data,
  })
  expect(result.status(), `POST ${path}`).toBe(status)
  if (code) expect((await result.json()).code).toBe(code)
}

// Every run owns its date and posting leaves. Never reopen an old period or fall back to seeded leaves.
async function unusedDay(owner: Page) {
  const periods: Period[] = []
  for (let page = 1; ; page++) {
    const result = await get(owner, `${finance}/periods?page=${page}&pageSize=100`)
    const { items, total } = await result.json()
    periods.push(...items)
    if (periods.length >= total) break
    expect(items.length).toBeGreaterThan(0)
  }
  const day = (offset: number) => new Date(Date.UTC(2001, 0, 1 + offset)).toISOString().slice(0, 10)
  const start = randomInt(7000)
  for (let i = 0; i < 7000; i++) {
    const offset = (start + i) % 7000
    const date = day(offset)
    if (!periods.some((p) => p.startDate <= date && date < p.endDateExclusive))
      return { startDate: date, endDateExclusive: day(offset + 1) }
  }
  throw new Error('No unused synthetic accounting date')
}

export async function setup(owner: Page) {
  expect(new URL(api).hostname).toMatch(/^(localhost|127\.0\.0\.1)$/)
  await adminLogin(owner)
  const code = `E2E${stamp().toUpperCase()}`
  const dates = await unusedDay(owner)
  const period = await adminPost<Period>(owner, `${finance}/periods`, {
    code,
    displayName: `دوره آزمایشی ${code}`,
    ...dates,
  })
  expect(period).toMatchObject({ code, status: 'Open', ...dates })
  async function leaf(normalBalance: 'Debit' | 'Credit') {
    const input = {
      code: `${code}${normalBalance[0]}`,
      name: `آزمایشی ${code} ${normalBalance}`,
      normalBalance,
      accountType: normalBalance === 'Debit' ? 'Asset' : 'Liability',
      currency: 'IRR',
      isPosting: true,
      partyPolicy: 'Prohibited',
    }
    const result = await adminPost<Leaf>(owner, `${finance}/accounts`, input)
    expect(result).toMatchObject({ ...input, isSystem: false, status: 'Active' })
    return result
  }
  const debit = await leaf('Debit')
  const credit = await leaf('Credit')
  expect(debit.id).not.toBe(credit.id)
  return { period, debit, credit, date: period.startDate }
}

export type Fixture = Awaited<ReturnType<typeof setup>>

export async function chooseAccount(page: Page, account: Leaf, index = 0) {
  const search = field(page, 'accountSearch').nth(index)
  const [response] = await Promise.all([
    page.waitForResponse((response) => {
      const url = new URL(response.url())
      return (
        response.request().method() === 'GET' &&
        url.origin + url.pathname === endpoint(`${finance}/accounts`) &&
        url.searchParams.get('search') === account.code
      )
    }),
    search.fill(account.code),
  ])
  expect(response.ok()).toBe(true)
  const select = page
    .locator('.fin-pick:has([name=accountSearch])')
    .nth(index)
    .locator('[name=accountId]')
  await select.selectOption(account.id)
  await expect(select).toHaveValue(account.id)
}
