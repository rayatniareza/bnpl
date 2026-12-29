// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import userEvent from '@testing-library/user-event'
import { ApiError } from '@ry/api-client'
import { api, auth, MerchantContext, merchantPath, root, type Identity, type Membership } from './api'
import { Merchant } from './Merchant'
import { CreateOrder, OrderDetail } from './Orders'

vi.hoisted(() => { vi.stubEnv('VITE_API_URL', 'http://localhost:8080') })
vi.mock('@ry/shell', async importOriginal => ({
  ...(await importOriginal<typeof import('@ry/shell')>()),
  Connection: () => null,
}))

const identity: Identity = { id: 'principal', sessionId: 'session', username: 'operator', mustChangePassword: false, expiresAt: '2099-12-01T10:00:00Z' }
const membership = (id: string, permissions = ['merchant.branches.read']): Membership => ({
  merchantId: id, merchantNumber: `RY-${id}`, displayName: `پذیرنده ${id}`, role: 'MerchantViewer', branchId: null,
  merchantStatus: 'Active', status: 'Active', permissions,
})
const fill = (id: string, value: string) => fireEvent.change(screen.getByTestId(id), { target: { value } })

function show(path = '/') {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<MemoryRouter initialEntries={[path]}><QueryClientProvider client={cache}><Merchant /></QueryClientProvider></MemoryRouter>)
}

afterEach(() => { cleanup(); vi.restoreAllMocks() })

it.each(['0', '1'])('offers a selected manual checkout URL without Clipboard API (HTTP demo = %s)', async (mode) => {
  vi.stubEnv('RY_HTTP_DEMO', mode)
  vi.stubEnv('VITE_GATEWAY_URL', 'https://checkout.example/path-is-ignored-in-legacy')
  try {
    expect(navigator.clipboard).toBeUndefined()
    vi.spyOn(api, 'get').mockResolvedValue({
      id: 'order', number: 'RY-ORD-1', reference: 'INV-1', status: 'AwaitingCustomer',
      grossRial: '100', commissionRial: '5', merchantNetRial: '95',
      checkoutToken: 'synthetic', expiresAtUtc: '2099-12-01T10:00:00Z',
    })
    const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    await act(async () => { render(<MemoryRouter initialEntries={['/orders/order']}><QueryClientProvider client={cache}>
      <MerchantContext.Provider value={membership('first')}><Routes>
        <Route path="/orders/:id" element={<OrderDetail />} />
      </Routes></MerchantContext.Provider>
    </QueryClientProvider></MemoryRouter>) })
    const expected = `${mode === '1' ? `${location.origin}/gateway` : 'https://checkout.example'}/checkout/synthetic`
    expect(await screen.findByRole('link', { name: expected }, { timeout: 5000 })).toHaveAttribute('href', expected)
    fireEvent.click(screen.getByRole('button', { name: 'کپی لینک پرداخت' }))
    const input = screen.getByRole<HTMLInputElement>('textbox', { name: 'لینک پرداخت' })
    expect(input).toHaveValue(expected)
    expect(input).toHaveFocus()
    expect(input).toHaveAttribute('readonly')
    expect(input.selectionStart).toBe(0)
    expect(input.selectionEnd).toBe(expected.length)
  } finally {
    vi.unstubAllEnvs()
  }
})

it('reviews the next item refund using cumulative discount rounding before submission', async () => {
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === merchantPath('first', 'orders/order')) return { id: 'order', number: 'RY-ORD-1', reference: 'INV-1', status: 'PartiallyRefunded', grossRial: '100', commissionRial: '5', merchantNetRial: '95' }
    if (path === merchantPath('first', 'orders/order/refunds')) return []
    if (path === merchantPath('first', 'orders/order/refund-options')) return { canRequest: true, remainingRial: '34', lines: [
      { productReference: 'SKU', description: 'کالا', originalQuantity: 3, claimedQuantity: 2, totalRial: '100' },
    ] }
    throw new Error('unexpected GET')
  })
  const post = vi.spyOn(api, 'post').mockImplementation(() => new Promise(() => {}))
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  await act(async () => { render(<MemoryRouter initialEntries={['/orders/order']}><QueryClientProvider client={cache}>
    <MerchantContext.Provider value={{ ...membership('first'), role: 'MerchantOwner' }}><Routes><Route path="/orders/:id" element={<OrderDetail />} /></Routes></MerchantContext.Provider>
  </QueryClientProvider></MemoryRouter>) })
  fireEvent.change(await screen.findByLabelText('نوع مرجوعی'), { target: { value: 'items' } })
  fireEvent.change(screen.getByLabelText('تعداد مرجوعی کالا (SKU)'), { target: { value: '1' } })
  fireEvent.change(screen.getByLabelText('دلیل مرجوعی'), { target: { value: 'مرجوعی تست' } })
  fireEvent.submit(screen.getByRole('button', { name: 'بازبینی مرجوعی' }).closest('form')!)
  expect(post).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', { name: 'درخواست مرجوعی آزمایشی' }))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(merchantPath('first', 'orders/order/refunds'), {
    amountRial: '34', reason: 'مرجوعی تست', simulation: 'success', items: [{ productReference: 'SKU', quantity: 1 }],
  }, expect.any(String)))
})

it('reviews an itemized invoice and submits exact Rial strings only after confirmation', async () => {
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return identity
    if (path === `${root}/memberships`) return [{ ...membership('first'), role: 'MerchantOwner' }]
    if (path === merchantPath('first', 'branches')) return [{ id: 'b1', status: 'Active', branchName: 'شعبه اول' }]
    if (path === merchantPath('first', 'terminals')) return [{ id: 't1', branchId: 'b1', status: 'Active', terminalName: 'ترمینال اول' }]
    throw new Error('unexpected GET')
  })
  const post = vi.spyOn(api, 'post').mockImplementation(() => new Promise(() => {}))
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  await act(async () => { render(<MemoryRouter><QueryClientProvider client={cache}>
    <MerchantContext.Provider value={{ ...membership('first'), role: 'MerchantOwner' }}><CreateOrder /></MerchantContext.Provider>
  </QueryClientProvider></MemoryRouter>) })
  const add = await screen.findByRole('button', { name: 'افزودن ردیف فاکتور' })
  fireEvent.click(add)
  const change = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })
  change('شماره فاکتور پذیرنده', 'INV-1')
  change('شرح سفارش', 'شرح سفارش تست')
  change('کد کالا', 'SKU-1')
  change('شرح کالا', 'کالای آزمایشی')
  change('تعداد', '2')
  change('مبلغ واحد (ریال)', '۶۰۰۰۰۰۰۱')
  change('تخفیف کل ردیف (ریال)', '۱')
  await screen.findByRole('option', { name: 'شعبه اول' })
  change('شعبه', 'b1')
  await screen.findByRole('option', { name: 'ترمینال اول' })
  change('ترمینال', 't1')
  fireEvent.submit(screen.getByRole('button', { name: 'بازبینی سفارش' }).closest('form')!)
  expect(screen.getByRole('heading', { name: 'بازبینی سفارش' })).toBeVisible()
  expect(post).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', { name: 'ایجاد سفارش و لینک پرداخت' }))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(merchantPath('first', 'orders'), {
    reference: 'INV-1', description: 'شرح سفارش تست', branchId: 'b1', terminalId: 't1', validMinutes: 60,
    amountRial: '120000001', items: [{ productReference: 'SKU-1', description: 'کالای آزمایشی', quantity: 2, unitPriceRial: '60000001', discountRial: '1' }],
  }, expect.any(String)))
})

it('redirects an anonymous deep link and does not fetch private data', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({ authenticated: false })
  show('/branches/private')
  expect(await screen.findByTestId('merchant-login')).toBeVisible()
  expect(get.mock.calls.map(([path]) => path)).toEqual([`${auth}/status`])
})
it('keeps the registered login password and submits only after explicit login', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({ authenticated: false })
  const post = vi.spyOn(api, 'post').mockRejectedValue(new ApiError('http', 401))
  const user = userEvent.setup()
  show('/login')
  const input = await screen.findByTestId('merchant-password')
  fill('merchant-username', 'operator')
  await user.type(input, 'TestOnly123!')
  const toggle = screen.getByRole('button', { name: 'نمایش رمز عبور' })
  await user.click(toggle)
  expect(input).toHaveAttribute('type', 'text')
  expect(input).toHaveFocus()
  await user.click(toggle)
  expect(input).toHaveAttribute('type', 'password')
  expect(post).not.toHaveBeenCalled()
  await user.click(screen.getByTestId('merchant-login'))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(`${auth}/login`, {
    username: 'operator', password: 'TestOnly123!',
  }))
})

it('requires password change before fetching merchant data and submits only the two passwords', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return { ...identity, mustChangePassword: true }
    return []
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue({ ...identity, sessionId: 'rotated' })
  show('/branches')
  expect(await screen.findByTestId('merchant-change-password')).toBeVisible()
  expect(get.mock.calls.map(([path]) => path)).not.toContain(`${root}/memberships`)
  fill('merchant-current-password', 'Temporary#Testing1')
  fill('merchant-new-password', 'Replacement#Testing2')
  fill('merchant-confirm-password', 'unmatched')
  fireEvent.click(screen.getByTestId('merchant-change-password'))
  await waitFor(() => expect(screen.getByTestId('merchant-confirm-password')).toBeInvalid())
  expect(post).not.toHaveBeenCalled()
  fill('merchant-confirm-password', 'Replacement#Testing2')
  fireEvent.click(screen.getByTestId('merchant-change-password'))
  await waitFor(() => expect(get.mock.calls.map(([path]) => path)).toContain(`${root}/memberships`), { timeout: 5000 })
  expect(screen.queryByText('پیش از استفاده از پنل، رمز موقت خود را تغییر دهید.')).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledWith(`${auth}/change-password`, { currentPassword: 'Temporary#Testing1', newPassword: 'Replacement#Testing2' })
}, 15000)

it('never loads an ungranted route or shows branch editing to a read-only role', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return identity
    if (path === `${root}/memberships`) return [membership('first')]
    if (path === merchantPath('first', 'branches')) return []
    throw new Error('unexpected GET')
  })
  show('/users')
  expect(await screen.findByText('اجازه دسترسی به این بخش را ندارید.')).toBeVisible()
  expect(get.mock.calls.map(([path]) => path)).not.toContain(merchantPath('first', 'users'))
  fireEvent.click(screen.getByRole('link', { name: /^شعب$/ }))
  expect(await screen.findByText('شعبه‌ای در دسترس نیست')).toBeVisible()
  expect(screen.queryByTestId('merchant-branch-create')).not.toBeInTheDocument()
}, 15000)

it('switches only to a server-listed merchant, fetching its own data without displaying the prior scope', async () => {
  let releaseSecond: (value: unknown) => void = () => undefined
  const second = new Promise(resolve => { releaseSecond = resolve })
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return identity
    if (path === `${root}/memberships`) return [membership('first'), membership('second'), { ...membership('suspended'), status: 'Suspended' }]
    if (path === merchantPath('first', 'branches')) return [{}]
    if (path === merchantPath('second', 'branches')) return second
    throw new Error('unexpected GET')
  })
  show()
  fireEvent.click(await screen.findByTestId('merchant-select-first'))
  expect(await screen.findByTestId('merchant-branch-count')).toHaveTextContent('۱')
  fireEvent.click(screen.getByRole('link', { name: 'تغییر پذیرنده' }))
  expect(screen.queryByTestId('merchant-select-suspended')).not.toBeInTheDocument()
  fireEvent.click(await screen.findByTestId('merchant-select-second'))
  await waitFor(() => expect(get.mock.calls.map(([path]) => path)).toContain(merchantPath('second', 'branches')), { timeout: 5000 })
  expect(screen.queryByTestId('merchant-branch-count')).not.toBeInTheDocument()
  await act(async () => releaseSecond([]))
  expect(await screen.findByTestId('merchant-branch-count')).toHaveTextContent('۰')
  act(() => window.dispatchEvent(new Event('ry:expired')))
  expect(await screen.findByTestId('merchant-login')).toBeVisible()
  expect(screen.queryByTestId('merchant-dashboard')).not.toBeInTheDocument()
}, 15000)

it('shows a safe login failure and clears the submitted password', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({ authenticated: false })
  const post = vi.spyOn(api, 'post').mockRejectedValue(new ApiError('http', 401, { title: 'server detail' }))
  show('/login')
  await screen.findByTestId('merchant-login')
  fill('merchant-username', ' operator ')
  fill('merchant-password', 'Temporary#Testing1')
  fireEvent.click(screen.getByTestId('merchant-login'))
  expect(await screen.findByRole('alert')).toHaveTextContent('نام کاربری یا رمز عبور درست نیست')
  expect(screen.getByTestId('merchant-password')).toHaveValue('')
  expect(screen.queryByText('server detail')).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledWith(`${auth}/login`, { username: 'operator', password: 'Temporary#Testing1' })
})
