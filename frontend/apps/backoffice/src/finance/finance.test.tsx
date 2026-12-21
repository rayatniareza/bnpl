// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router'
import type { ComponentProps, ReactNode } from 'react'
import { api, Staff } from '../common'
import { amountText, parseAmount } from './amount'
import { Editor, Review } from './Journal'
import { Dashboard, Integrity, Report } from './Reports'
import { Accounts } from './Registers'
import { finance } from './shared'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

function show(content: ReactNode, permissions: string[] = []) {
  return render(
    <MemoryRouter>
      <QueryClientProvider client={new QueryClient()}>
        <Staff.Provider
          value={{
            id: 'maker',
            username: 'operator',
            roles: [],
            permissions: permissions.map((p) => `finance.${p}`),
            sessionId: 'session',
            mustChangePassword: false,
            expiresAt: '2030-01-01T00:00:00Z',
          }}
        >
          {content}
        </Staff.Provider>
      </QueryClientProvider>
    </MemoryRouter>,
  )
}
const journal: ComponentProps<typeof Review>['journal'] = {
  id: 'j',
  journalNumber: 'RY-J-1',
  journalType: 'Standard',
  status: 'Draft',
  accountingDate: '2026-03-20',
  sourceModule: 'Backoffice',
  description: 'سند آزمایشی',
  version: 1,
  createdBy: 'maker',
  debitRial: '100',
  creditRial: '100',
  lines: [],
}
const accounts = [
  { id: 'a', code: '1100', name: 'دارایی', status: 'Active', isPosting: true, level: 1 },
  { id: 'b', code: '2100', name: 'بدهی', status: 'Active', isPosting: true, level: 2 },
]

it('round trips every Rial digit without a float, including amounts beyond MAX_SAFE_INTEGER', () => {
  for (const rial of [1n, 10n, 100199n, 9007199254740993n, 9223372036854775807n]) {
    for (const unit of ['IRR', 'Toman'] as const)
      expect(parseAmount(amountText(rial, unit), unit)).toBe(rial)
  }
  expect(parseAmount('١٢٬٣٤٥٫٦', 'Toman')).toBe(123456n)
  expect(amountText('-1', 'Toman')).toBe('−۰٫۱')
  expect(amountText('92233720368547758071', 'Toman')).toBe('۹٬۲۲۳٬۳۷۲٬۰۳۶٬۸۵۴٬۷۷۵٬۸۰۷٫۱')
})
it.each(['1.01', '-1', '1e3', '1,00', '۹۲۲۳۳۷۲۰۳۶۸۵۴۷۷۵۸۰٫۸', '0x10'])(
  'rejects invalid Toman input %s',
  (value) => {
    expect(parseAmount(value, 'Toman')).toBeNull()
    expect(parseAmount('۱٫۵', 'IRR')).toBeNull()
  },
)
it('keeps voucher lines one-sided and saves exact integer IRR across unit switches', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({ items: accounts })
  const post = vi.spyOn(api, 'post').mockResolvedValue(journal)
  show(<Editor />, ['accounts.read'])
  await waitFor(()=>expect(screen.getAllByLabelText('حساب')).toHaveLength(2),{timeout:8000})
  const picks = screen.getAllByLabelText('حساب')
  const set = (el: HTMLElement, value: string) => fireEvent.change(el, { target: { value } })
  set(picks[0]!, 'a')
  set(picks[1]!, 'b')
  set(screen.getByLabelText(/تاریخ حسابداری/), journal.accountingDate)
  set(screen.getByLabelText('شرح سند'), journal.description)
  const debit = screen.getAllByLabelText(/^بدهکار/)[0]!
  const credits = screen.getAllByLabelText(/^بستانکار/)
  set(debit, '۹۰۰۷۱۹۹۲۵۴۷۴۰۹۹۳')
  fireEvent.blur(debit)
  expect(credits[0]).toBeDisabled()
  set(credits[1]!, '9007199254740992')
  expect(screen.getByTestId('journal-totals')).toHaveAttribute('data-difference', '1')
  set(screen.getByLabelText('واحد مبلغ'), 'Toman')
  expect(debit).toHaveValue('۹۰۰٬۷۱۹٬۹۲۵٬۴۷۴٬۰۹۹٫۳')
  set(credits[1]!, '۹۰۰۷۱۹۹۲۵۴۷۴۰۹۹٫۳')
  expect(screen.getByTestId('journal-totals')).toHaveAttribute('data-difference', '0')
  fireEvent.click(screen.getByTestId('journal-save'))
  await waitFor(() =>
    expect(post).toHaveBeenCalledWith(
      `${finance}/journals`,
      expect.objectContaining({
        accountingDate: journal.accountingDate,
        lines: ['Debit', 'Credit'].map((direction, i) =>
          expect.objectContaining({
            accountId: accounts[i]!.id,
            direction,
            currency: 'IRR',
            amountRial: '9007199254740993',
          }),
        ),
      }),
      expect.any(String),
    ),
  )
})
it('prevents submission of a persisted unbalanced draft', async () => {
  vi.spyOn(api, 'get').mockResolvedValue([])
  show(<Review journal={{ ...journal, creditRial: '99' }} />, ['journals.submit'])
  expect(screen.getByTestId('journal-submit')).toBeDisabled()
  expect(await screen.findByText('تاریخچه بررسی')).toBeInTheDocument()
})
it('hides self-approval and self-rejection even with both permissions', async () => {
  vi.spyOn(api, 'get').mockResolvedValue([])
  show(<Review journal={{ ...journal, status: 'PendingApproval' }} />, [
    'journals.approve',
    'journals.reject',
  ])
  expect(await screen.findByText(/کاربر دیگری/)).toBeVisible()
  expect(screen.queryByTestId('journal-approve')).toBeNull()
  expect(screen.queryByTestId('journal-reject')).toBeNull()
})
it('requires the extra reversal approval permission', () => {
  vi.spyOn(api, 'get').mockResolvedValue([])
  show(
    <Review
      journal={{
        ...journal,
        status: 'PendingApproval',
        createdBy: 'another',
        reversalOfId: 'original',
      }}
    />,
    ['journals.approve'],
  )
  expect(screen.queryByTestId('journal-approve')).toBeNull()
})
it('does not edit a posted journal or reverse twice', () => {
  vi.spyOn(api, 'get').mockResolvedValue([])
  show(<Review journal={{ ...journal, status: 'Posted', reversalId: 'r' }} />, [
    'journals.create',
    'journals.read',
    'reversals.request',
  ])
  expect(screen.queryByText('ویرایش پیش‌نویس')).toBeNull()
  expect(screen.queryByTestId('journal-reverse')).toBeNull()
  expect(screen.getByRole('link', { name: 'سند برگشتی' })).toHaveAttribute(
    'href',
    '/finance/journals/r',
  )
})
it('displays real discrepancies but hides execution without permission', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({
    valid: false,
    verifiedAt: '2026-01-01T00:00:00Z',
    accounts: 2,
    journals: 1,
    lines: 2,
    discrepancyCount: 1,
    discrepancies: [{ code: 'ledger.mismatch', expected: '100', actual: '90' }],
  })
  show(<Integrity />)
  expect(await screen.findByText('ledger.mismatch')).toBeVisible()
  expect(screen.getByTestId('integrity-result')).toHaveAttribute('data-valid', 'false')
  expect(screen.queryByTestId('integrity-run')).toBeNull()
})
it('uses only applied report filters for Excel, without pagination or display units', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({
    items: [],
    total: 0,
    page: 1,
    pageSize: 20,
    openingDebitRial: '0',
    openingCreditRial: '0',
    closingDebitRial: '0',
    closingCreditRial: '0',
    debitRial: '10001',
    creditRial: '10001',
  })
  const download = vi.spyOn(api, 'blob').mockRejectedValue(new Error('offline'))
  show(<Report kind="trial-balance" />, ['reports.export'])
  expect(await screen.findByTestId('report-totals')).toHaveTextContent('۱٬۰۰۰٫۱ تومان')
  const search = screen.getByLabelText('جست‌وجو')
  fireEvent.change(search, { target: { value: '۱۲۳' } })
  fireEvent.click(screen.getByTestId('report-filter'))
  await screen.findByTestId('report-export')
  fireEvent.change(search, { target: { value: '456' } })
  fireEvent.click(screen.getByTestId('report-export'))
  expect(download).toHaveBeenCalledWith(`${finance}/reports/trial-balance/export?search=123`)
  expect(await screen.findByRole('alert')).toHaveTextContent(/ارتباط/)
})
it('distinguishes no activity from an integrity pass', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({
    accounts: 0,
    journals: 0,
    pending: 0,
    debitRial: '0',
    creditRial: '0',
    differenceRial: '0',
  })
  show(<Dashboard />)
  expect(await screen.findByText('انجام نشده')).toBeVisible()
  expect(screen.getByText('هنوز سندی ثبت قطعی نشده است')).toBeVisible()
})
it('builds a tree across pages and hides create without manage permission', async () => {
  vi.spyOn(api, 'get')
    .mockResolvedValueOnce({ items: [accounts[0]], total: 2 })
    .mockResolvedValueOnce({ items: [{ ...accounts[1], parentId: 'a' }], total: 2 })
  show(<Accounts />)
  const leaf = await screen.findByText(/بدهی/)
  expect(leaf.closest('details')).toHaveAttribute('open')
  expect(screen.queryByTestId('account-create')).toBeNull()
})
