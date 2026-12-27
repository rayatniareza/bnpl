// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { api, Staff } from './common'
import { OrderAllocationsDetail, OrderDetail, OrderPayableDetail } from './OrderOperations'
import { RefundDetail } from './RefundOperations'
import { InstallmentRegister } from './InstallmentRegister'
import { ReconciliationCase } from './ReconciliationCase'
import { SettlementBatchDetail } from './Operations'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

const orderId = 'c677efc5-769c-4123-a275-02a06eb42578'
const orderUrl = `/orders/${orderId}`
const payableUrl = `/settlement/payables/${orderId}`
const allocationsUrl = `/treasury/allocations/${orderId}`
const admin = '/api/v1/admin'
const exactRial = '9007199254740993'
const exactToman = '۹۰۰٬۷۱۹٬۹۲۵٬۴۷۴٬۰۹۹٫۳ تومان'
const order = {
  id: orderId, number: 'RY-1', reference: 'INVOICE-1', merchantName: 'پذیرنده آزمایشی',
  description: 'خرید اعتباری', grossRial: '1000', commissionRial: '10', merchantNetRial: '990',
}
const payable = {
  orderId, merchantId: 'merchant', branchId: 'branch', agreementId: 'agreement',
  journalId: 'journal', eligibleOn: '2026-03-20', held: false, batchId: null,
  grossRial: '9007199254740999', commissionRial: '6', netRial: exactRial,
  adjustedRial: '0', remainingRial: exactRial, paidRial: '0', receivableRial: '0', currency: 'IRR',
}
const allocation = {
  orderId, sourceId: 'source', sourceCode: 'INTERNAL', sourceName: 'منبع داخلی',
  sourceType: 'InternalCapital', agreementReference: 'FUND-1', createdAtUtc: '2026-03-20T08:00:00Z',
  amountRial: exactRial, currency: 'IRR',
}

function show(path: string, permissions: string[]) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <QueryClientProvider client={new QueryClient()}>
        <Staff.Provider value={{
          id: 'operator', username: 'operator', roles: [], permissions, sessionId: 'staff-session',
          mustChangePassword: false, expiresAt: '2030-01-01T00:00:00Z',
        }}>
          <Routes>
            <Route path="/orders/:id" element={<OrderDetail />} />
            <Route path="/settlement/payables/:orderId" element={<OrderPayableDetail />} />
            <Route path="/treasury/allocations/:orderId" element={<OrderAllocationsDetail />} />
            <Route path="/refunds/:id" element={<RefundDetail />} />
            <Route path="/installments" element={<InstallmentRegister />} />
            <Route path="/case-test" element={<ReconciliationCase statementId="statement-1" row={7} refresh={() => undefined} />} />
            <Route path="/settlement/batches/:id" element={<SettlementBatchDetail />} />
          </Routes>
        </Staff.Provider>
      </QueryClientProvider>
    </MemoryRouter>,
  )
}

it('shows unresolved payout guidance without exposing an unauthorized payment link', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({
    batch: { id: 'batch', merchantId: 'merchant', makerId: 'maker', approverId: 'checker', amountRial: '114000000', status: 'PendingResolution', orders: [] },
    paymentId: 'payment', providerStatus: 'PendingResolution', hasVerifiedEvidence: false,
  })
  show('/settlement/batches/batch', ['settlement.read'])
  expect(await screen.findByText(/پردازشگر همان پرداخت را پیگیری می‌کند/)).toBeVisible()
  expect(screen.queryByRole('link', { name: 'جزئیات پرداخت و مدرک ارائه‌دهنده' })).not.toBeInTheDocument()
  expect(screen.queryByText('مدرک موفقیت پرداخت تأیید شده است.')).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'تازه‌سازی وضعیت' }))
  await waitFor(() => expect(get).toHaveBeenCalledTimes(2))
})

it.each([false, true])('requires reconciliation permission and explicit confirmation (%s)', async (allowed) => {
  const post = vi.spyOn(api, 'post').mockResolvedValue({ status: 'Investigating' })
  show('/case-test', allowed ? ['reconciliation.review', 'reconciliation.resolve'] : ['reconciliation.review'])
  const review = screen.queryByRole('button', { name: 'بازبینی آغاز رسیدگی' })
  if (!allowed) {
    expect(review).not.toBeInTheDocument()
    expect(post).not.toHaveBeenCalled()
    return
  }
  fireEvent.change(screen.getByLabelText('کد دلیل رسیدگی (لاتین)'), { target: { value: 'amount_mismatch' } })
  fireEvent.click(review!)
  expect(post).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', { name: 'تأیید ثبت رسیدگی' }))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(`${admin}/reconciliation/statements/statement-1/rows/7/investigate`,
    { reasonCode: 'amount_mismatch', note: null }))
})

it('pages and filters installment records on the server without showing unauthorized order links', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${admin}/installments?page=1&balance=open`) return { hasNext: true, items: [{
      loanId: 'loan', orderId, installment: { id: 'part', number: 2, dueDate: '2026-03-20', status: 'Overdue',
        originalRial: exactRial, remainingRial: exactRial, checkout: false },
    }] }
    return { items: [], hasNext: false }
  })
  show('/installments', ['lending.read'])
  expect(await screen.findByRole('link', { name: 'قرارداد' })).toHaveAttribute('href', '/contracts/loan')
  expect(screen.queryByRole('link', { name: 'سفارش' })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'بعدی' }))
  await waitFor(() => expect(get).toHaveBeenCalledWith(`${admin}/installments?page=2&balance=open`, expect.anything()))
  fireEvent.change(screen.getByLabelText('وضعیت مانده'), { target: { value: 'overdue' } })
  await waitFor(() => expect(get).toHaveBeenCalledWith(`${admin}/installments?page=1&balance=overdue`, expect.anything()))
})

it.each([
  { permissions: ['payments.read'], canRetryCash: true, allowed: false },
  { permissions: ['payments.read', 'payments.refund.retry'], canRetryCash: false, allowed: false },
  { permissions: ['payments.read', 'payments.refund.retry'], canRetryCash: true, allowed: true },
])('requires both operator permission and verified failure before cash retry ($allowed)', async ({ permissions, canRetryCash, allowed }) => {
  vi.spyOn(api, 'get').mockResolvedValue({ canRetryCash, attempts: [], record: { reason: 'درخواست آزمایشی', refund: {
    id: 'refund-id', orderId, status: 'CashFailed', grossRial: '1000', principalRial: '0', cashRial: '1000', commissionRial: '0',
  } } })
  const post = vi.spyOn(api, 'post').mockResolvedValue({ status: 'CashPending' })
  show('/refunds/refund-id', permissions)
  expect(await screen.findByText('درخواست آزمایشی')).toBeVisible()
  if (!allowed) {
    expect(screen.queryByLabelText('دلیل تلاش مجدد')).not.toBeInTheDocument()
    return
  }
  fireEvent.change(screen.getByLabelText('دلیل تلاش مجدد'), { target: { value: 'شکست تأییدشده' } })
  fireEvent.click(screen.getByRole('button', { name: 'بازبینی درخواست' }))
  expect(post).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', { name: 'تأیید تلاش مجدد آزمایشی' }))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(`${admin}/orders/refunds/refund-id/retry-cash`,
    { reason: 'شکست تأییدشده', simulation: 'success' }, expect.any(String)))
})

it.each([
  { permission: 'settlement.read', url: payableUrl, label: 'جزئیات بدهی پذیرنده' },
  { permission: 'treasury.read', url: allocationsUrl, label: 'جزئیات تخصیص منابع مالی' },
])('uses the Orders response ID and only queries the owner allowed by $permission', async ({ permission, url, label }) => {
  const get = vi.spyOn(api, 'get').mockImplementation(async (path) => {
    if (path === `${admin}/orders/route-value`) return { order, history: [] }
    if (path === `${admin}${url}`) return permission === 'settlement.read'
      ? { payable } : { items: [allocation], hasNext: false }
    throw new Error(`Unexpected API request: ${path}`)
  })

  show('/orders/route-value', ['orders.read', permission])
  expect(await screen.findByRole('link', { name: label }, { timeout: 4000 })).toHaveAttribute('href', url)
  expect(get.mock.calls.map(([path]) => path)).toEqual([
    `${admin}/orders/route-value`, `${admin}${url}`,
  ])
})

it('distinguishes an absent payable from an independent Treasury error', async () => {
  vi.spyOn(api, 'get').mockImplementation(async (path) => {
    if (path === `${admin}${orderUrl}`) return { order, history: [] }
    if (path === `${admin}${payableUrl}`) return { payable: null }
    throw new Error('Temporary service failure')
  })

  show(orderUrl, ['orders.read', 'settlement.read', 'treasury.read'])
  expect(await screen.findByText('برای این سفارش بدهی پذیرنده ثبت نشده است.')).toBeVisible()
  expect(await screen.findByRole('button', { name: 'تلاش دوباره' })).toBeVisible()
  expect(screen.queryByRole('link', { name: 'جزئیات بدهی پذیرنده' })).not.toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'جزئیات تخصیص منابع مالی' })).not.toBeInTheDocument()
})

it('renders an exact payable without fetching Orders or exposing unpermitted links', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({ payable })
  show(payableUrl, ['settlement.read'])
  expect(await screen.findAllByText(exactToman)).toHaveLength(2)
  expect(get.mock.calls.map(([path]) => path)).toEqual([`${admin}${payableUrl}`])
  expect(screen.queryByRole('link', { name: 'جزئیات سفارش' })).not.toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'سند حسابداری خرید' })).not.toBeInTheDocument()
})

it('renders exact allocations and requests subsequent pages for the same order', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async (path) =>
    path === `${admin}${allocationsUrl}`
      ? { items: [allocation], hasNext: true }
      : { items: [{ ...allocation, sourceId: 'other', sourceCode: 'BANK' }], hasNext: false },
  )
  show(allocationsUrl, ['treasury.read'])
  expect(await screen.findByText(exactToman)).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: 'بعدی' }))
  expect(await screen.findByText('BANK')).toBeVisible()
  expect(get.mock.calls.map(([path]) => path)).toEqual([
    `${admin}${allocationsUrl}`, `${admin}${allocationsUrl}?page=2`,
  ])
  expect(screen.getByRole('button', { name: 'بعدی' })).toBeDisabled()
})
