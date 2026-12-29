// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { act, cleanup, configure, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import { api, Staff, type Session } from '../common'
import { CreateTicket, SupportDashboard, TicketInbox } from './SupportPages'
import { supportBase, ticketsPath, type Ticket } from './shared'

configure({ asyncUtilTimeout: 6_000 })
vi.setConfig({ testTimeout: 20_000 })

const ticketsApi = `${supportBase}/tickets`
const categoriesApi = `${supportBase}/categories`
const lookupPath = `${ticketsApi}/customer-lookup`
const customerId = '12345678-1111-2222-3333-123456789abc'
const secondId = '23456789-1111-2222-3333-123456789abc'
const ticketId = '34567890-1111-2222-3333-123456789abc'
const reference = 'TKT-00000001'
const maskedMobile = '+9891*****123'
const now = '2026-12-29T10:00:00Z'
const ticket: Ticket = {
  id: ticketId, reference, customerId, subject: 'درخواست نمونه', categoryCode: 'account', status: 'New', priority: 'Normal',
  assigneeId: null, createdAt: now, updatedAt: now, version: 3, source: 'Backoffice',
}
const customer = { id: customerId, customerNumber: 'C-449', maskedMobile }
const activeCategory = { id: secondId, code: 'account', label: 'حساب کاربری', isActive: true, sortOrder: 1 }
const inactiveCategory = { ...activeCategory, id: customerId, code: 'hidden', label: 'دسته غیرفعال', isActive: false }
const receipt = { id: ticketId, reference, version: 3 }

function CurrentLocation() {
  const { pathname, search } = useLocation()
  const navigate = useNavigate()
  return <><output data-testid="location">{pathname}{search}</output><button onClick={() => navigate(-1)}>بازگشت آزمایشی</button></>
}

function show(path: string, extra: string[] = []) {
  const staff: Session = {
    id: 'operator', username: 'operator', sessionId: 'session', roles: [], permissions: ['crm.tickets.read', ...extra],
    expiresAt: now, mustChangePassword: false,
  }
  return render(<MemoryRouter initialEntries={[path]}>
    <QueryClientProvider client={new QueryClient()}>
      <Staff.Provider value={staff}>
        <CurrentLocation />
        <Routes>
          <Route path="/crm" element={<SupportDashboard />} />
          <Route path={ticketsPath} element={<TicketInbox view="all" />} />
          <Route path={`${ticketsPath}/mine`} element={<TicketInbox view="mine" />} />
          <Route path={`${ticketsPath}/unassigned`} element={<TicketInbox view="unassigned" />} />
          <Route path={`${ticketsPath}/new`} element={<CreateTicket />} />
          <Route path={`${ticketsPath}/:id`} element={<h2>جزئیات درخواست</h2>} />
        </Routes>
      </Staff.Provider>
    </QueryClientProvider>
  </MemoryRouter>)
}

function mockReads(pageItems = [ticket], hasMore = true) {
  return vi.spyOn(api, 'get').mockImplementation(async (path) => {
    if (path === categoriesApi) return [activeCategory, inactiveCategory] as never
    const query = new URLSearchParams(path.split('?')[1])
    return { items: pageItems, page: Number(query.get('page')), pageSize: 20, hasMore } as never
  })
}

function defer<T>() {
  let resolve!: (value: T) => void
  let reject!: (error: unknown) => void
  const promise = new Promise<T>((done, fail) => { resolve = done; reject = fail })
  return { promise, resolve, reject }
}

const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const fill = (name: string, value: string) => fireEvent.change(screen.getByLabelText(name, { exact: true }), { target: { value } })

afterEach(() => { cleanup(); vi.restoreAllMocks() })

it('shows scoped dashboard totals and only links to independently authorized customer and intake routes', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({ counts: { New: 3, Open: 1 }, mine: 1, unassigned: 2, recent: [ticket] })
  const view = show('/crm', ['crm.customers.read'])
  await screen.findByText(ticket.subject)
  const link = (href: string) => view.container.querySelector(`a[href="${href}"]`)
  expect(link(`${ticketsPath}?status=New`)).toHaveAccessibleName('جدید: ۳')
  expect(link(`${ticketsPath}/mine`)).toHaveTextContent('۱')
  expect(link(`${ticketsPath}/${ticketId}`)).toHaveTextContent(reference)
  expect(link(`${ticketsPath}/new`)).not.toBeInTheDocument()
  expect(link(`/crm/customers/${customerId}`)).not.toBeInTheDocument()
  expect(get).toHaveBeenCalledExactlyOnceWith(`${supportBase}/dashboard`, expect.any(AbortSignal))
  view.unmount()
  const permitted = show('/crm', ['customers.read', 'crm.customers.read', 'crm.tickets.create'])
  await screen.findByText(ticket.subject)
  expect(screen.getByRole('link', { name: `مشاهده مشتری درخواست ${ticket.reference}` })).toHaveAttribute('href', `/crm/customers/${customerId}`)
  expect(permitted.container.querySelector(`a[href="${ticketsPath}/new"]`)).toHaveTextContent('ثبت درخواست')
})

it('allowlists inbox URL filters, uses Tehran date ranges and keeps pagination in browser history', async () => {
  const get = mockReads()
  show(`${ticketsPath}?phone=09123456789&subject=private&status=new&createdFrom=2026-12-29&activityTo=2026-12-29&page=2`)
  expect(await screen.findByText('صفحه ۲')).toBeVisible()
  expect(screen.getByTestId('location')).toHaveTextContent(`${ticketsPath}?status=New&createdFrom=2026-12-29&activityTo=2026-12-29&page=2`)
  const params = new URLSearchParams(get.mock.calls.find(([path]) => path.startsWith(`${ticketsApi}?`))?.[0].split('?')[1])
  expect(Object.fromEntries(params)).toEqual({ status: 'New', createdFrom: '2026-12-28T20:30:00.000Z', activityTo: '2026-12-29T20:29:59.9999999Z', page: '2', pageSize: '20' })
  click('بعدی')
  expect(await screen.findByText('صفحه ۳')).toBeVisible()
  click('بازگشت آزمایشی')
  expect(await screen.findByText('صفحه ۲')).toBeVisible()
  fill('وضعیت', 'Resolved')
  click('اعمال فیلترها')
  expect(await screen.findByText('صفحه ۱')).toBeVisible()
  expect(screen.getByTestId('location')).toHaveTextContent('status=Resolved')
  expect(screen.getByTestId('location')).not.toHaveTextContent('page=')
})

it.each([['mine', 'mine=true'], ['unassigned', 'assignment=unassigned']])('fixes the %s queue regardless of caller-supplied assignment filters', async (view, expected) => {
  const get = mockReads([], false)
  show(`${ticketsPath}/${view}?mine=false&assignment=assigned&assigneeId=${secondId}`)
  expect(await screen.findByText('درخواستی یافت نشد')).toBeVisible()
  expect(get).toHaveBeenCalledWith(`${ticketsApi}?${expected}&page=1&pageSize=20`, expect.any(AbortSignal))
  expect(screen.getByTestId('location')).toHaveTextContent(new RegExp(`/crm/tickets/${view}$`))
  expect(screen.getByRole('button', { name: 'بعدی' })).toBeDisabled()
  expect(screen.queryByLabelText('شناسه مسئول')).not.toBeInTheDocument()
})

it('aborts superseded list reads and does not render their late result', async () => {
  const original = defer<unknown>()
  let firstSignal: AbortSignal | undefined
  vi.spyOn(api, 'get').mockImplementation((path, signal) => {
    if (path === categoriesApi) return Promise.resolve([activeCategory]) as never
    if (path.includes('status=Closed')) return Promise.resolve({ items: [], page: 1, pageSize: 20, hasMore: false }) as never
    firstSignal = signal
    return original.promise as never
  })
  show(ticketsPath)
  fill('وضعیت', 'Closed')
  click('اعمال فیلترها')
  expect(await screen.findByText('درخواستی یافت نشد')).toBeVisible()
  expect(firstSignal?.aborted).toBe(true)
  await act(async () => { original.resolve({ items: [ticket], page: 1, pageSize: 20, hasMore: false }); await original.promise })
  expect(screen.queryByText(ticket.subject)).not.toBeInTheDocument()
})

it('claims once per in-flight request, then replays an uncertain result with the same version and key', async () => {
  const get = mockReads()
  const first = defer<never>()
  const post = vi.spyOn(api, 'post').mockReturnValueOnce(first.promise).mockResolvedValueOnce(receipt)
  show(`${ticketsPath}/unassigned`, ['crm.tickets.assign_self'])
  const button = await screen.findByRole('button', { name: `قبول درخواست ${reference}` })
  fireEvent.click(button)
  fireEvent.click(button)
  expect(post).toHaveBeenCalledTimes(1)
  await act(async () => { first.reject(new ApiError('network')) })
  click('تلاش دوباره برای قبول همان درخواست')
  expect(await screen.findByText('به شما واگذار شد.', { exact: false })).toBeVisible()
  expect(post).toHaveBeenCalledTimes(2)
  expect(post.mock.calls[0]).toEqual([`${ticketsApi}/${ticketId}/assignment`, { operation: 'claim', version: 3 }, expect.any(String), expect.any(AbortSignal)])
  expect(post.mock.calls[1]?.slice(0, 3)).toEqual(post.mock.calls[0]?.slice(0, 3))
  await waitFor(() => expect(get.mock.calls.filter(([path]) => path.startsWith(`${ticketsApi}?`))).toHaveLength(2))
})

it('aborts an old intake lookup and does not unlock creation for the stale identity', async () => {
  const old = defer<unknown>()
  const post = vi.spyOn(api, 'post').mockReturnValueOnce(old.promise as never)
  const get = vi.spyOn(api, 'get')
  show(`${ticketsPath}/new?customerId=${customerId}&mobile=09123456789`, ['crm.tickets.create'])
  expect(screen.getByLabelText('شناسه مشتری')).toHaveValue(customerId)
  expect(screen.getByTestId('location')).not.toHaveTextContent('mobile=')
  expect(post).not.toHaveBeenCalled()
  click('بررسی مشتری')
  const signal = post.mock.calls[0]?.[3]
  expect(post.mock.calls[0]).toEqual([lookupPath, { customerId }, undefined, expect.any(AbortSignal)])
  fill('شناسه مشتری', secondId)
  expect(signal?.aborted).toBe(true)
  await act(async () => { old.resolve(customer); await old.promise })
  expect(screen.queryByText(maskedMobile)).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'ثبت درخواست' })).not.toBeInTheDocument()
  expect(get).not.toHaveBeenCalled()
})

it.each([false, true])('creates with verified customer and active category, priority grant=%s', async (allowPriority) => {
  mockReads()
  const post = vi.spyOn(api, 'post').mockResolvedValueOnce({ ...customer, mobile: '09123456789' }).mockResolvedValueOnce(receipt)
  show(`${ticketsPath}/new?customerId=${customerId}`, ['crm.tickets.create', ...(allowPriority ? ['crm.tickets.priority'] : [])])
  click('بررسی مشتری')
  expect(await screen.findByText(maskedMobile)).toBeVisible()
  expect(screen.queryByText('09123456789')).not.toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'مشاهده مشتری' })).not.toBeInTheDocument()
  await screen.findByText(activeCategory.label)
  expect(screen.queryByText(inactiveCategory.label)).not.toBeInTheDocument()
  fill('موضوع', 'موضوع نمونه')
  fill('دسته‌بندی', activeCategory.code)
  fill('متن درخواست', 'شرح نمونه')
  if (allowPriority) fill('اولویت', 'High')
  else expect(screen.queryByLabelText('اولویت')).not.toBeInTheDocument()
  click('ثبت درخواست')
  expect(await screen.findByRole('heading', { name: 'جزئیات درخواست' })).toBeVisible()
  expect(post.mock.calls[1]?.slice(0, 3)).toEqual([ticketsApi, { customerId, categoryCode: 'account', subject: 'موضوع نمونه', body: 'شرح نمونه', ...(allowPriority ? { priority: 'High' } : {}) }, expect.any(String)])
  expect(screen.getByTestId('location')).toHaveTextContent(new RegExp(`${ticketsPath}/${ticketId}$`))
})

it('preserves the create draft and exact key when retrying an ambiguous result', async () => {
  mockReads()
  const post = vi.spyOn(api, 'post').mockResolvedValueOnce(customer).mockRejectedValueOnce(new ApiError('network')).mockResolvedValueOnce(receipt)
  show(`${ticketsPath}/new?customerId=${customerId}`, ['crm.tickets.create'])
  click('بررسی مشتری')
  await screen.findByText(activeCategory.label)
  fill('موضوع', 'موضوع نمونه')
  fill('دسته‌بندی', activeCategory.code)
  fill('متن درخواست', 'شرح نمونه')
  click('ثبت درخواست')
  await screen.findByRole('button', { name: 'ارسال دوباره همان درخواست' })
  expect(screen.getByLabelText('موضوع')).toHaveValue('موضوع نمونه')
  expect(screen.getByLabelText('موضوع')).toBeDisabled()
  expect(screen.getByLabelText('شناسه مشتری')).toBeDisabled()
  click('ارسال دوباره همان درخواست')
  await screen.findByRole('heading', { name: 'جزئیات درخواست' })
  expect(post).toHaveBeenCalledTimes(3)
  expect(post.mock.calls[1]?.slice(0, 3)).toEqual(post.mock.calls[2]?.slice(0, 3))
})
