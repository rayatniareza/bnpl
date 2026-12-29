// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { Link, MemoryRouter, useLocation } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import type { ReactNode } from 'react'
import { Staff, api, type Session } from './common'
import './main'

const { mount } = vi.hoisted(() => ({ mount: vi.fn<(app: ReactNode) => void>() }))
vi.mock('@ry/shell', async (original) => ({
  ...await original<typeof import('@ry/shell')>(), mount, Connection: () => null,
}))
vi.mock('./Auth', () => ({ Auth: ({ children }: { children: (actions: ReactNode) => ReactNode }) => children(null) }))

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

const permissions = ['customers.read', 'crm.customers.lookup', 'crm.customers.read']
const kycPermissions = ['customers.kyc.read', 'crm.customers.kyc_read']
const loanPermissions = ['lending.read', 'crm.customers.financial_read']
const id = '11111111-2222-4333-8444-555555555555'
const otherId = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee'
const route = '/crm/customers'
const base = '/api/v1/admin/crm'
const profilePath = `${base}/customers/${id}`
const lookupPath = `${base}/customer-lookup`
const asOfUtc = '2026-12-29T10:00:00.1234567+00:00'
const candidate = { id, customerNumber: 'C-449', firstName: 'آریا', lastName: 'احمدی', maskedMobile: '+9891*****123', status: 'Active' }
const lookupResult = { items: [candidate], page: 1, total: 1, pageSize: 20 }
const profile = { ...candidate, createdAt: asOfUtc }

function CurrentLocation() {
  const { pathname, search } = useLocation()
  return <output data-testid="location">{pathname}{search}</output>
}

function show(path: string, grants = permissions, extra?: ReactNode) {
  const client = new QueryClient()
  const staff: Session = {
    id: 'operator', username: 'operator', sessionId: 'session', roles: [], permissions: grants,
    expiresAt: asOfUtc, mustChangePassword: false,
  }
  render(
    <MemoryRouter initialEntries={[path]}>
      <QueryClientProvider client={client}>
        <Staff.Provider value={staff}>
          {mount.mock.calls[0]![0]}
          <CurrentLocation />
          {extra}
        </Staff.Provider>
      </QueryClientProvider>
    </MemoryRouter>,
  )
  return client
}

function search(label: string, value: string) {
  fireEvent.change(screen.getByRole('textbox', { name: new RegExp(`^${label}`) }), { target: { value } })
  fireEvent.click(screen.getByRole('button', { name: 'جست‌وجو' }))
}

it.each([
  { path: route, grants: ['customers.read'] },
  { path: route, grants: ['crm.customers.lookup'] },
  { path: `${route}/${id}`, grants: ['customers.read', 'crm.customers.lookup'] },
  { path: `${route}/${id}`, grants: ['crm.customers.read'] },
])('requires both grants on direct entry to $path', ({ path, grants }) => {
  const get = vi.spyOn(api, 'get')
  const post = vi.spyOn(api, 'post')
  show(path, grants)
  expect(screen.getByRole('alert')).toHaveTextContent('اجازه دسترسی')
  if (path === route) {
    expect(screen.getByRole('navigation', { name: 'منوی اصلی' }).querySelector(`a[href="${route}"]`)).toBeNull()
  }
  expect(get).not.toHaveBeenCalled()
  expect(post).not.toHaveBeenCalled()
})

it('offers exact ID lookup but no mobile or profile action with only lookup permissions', async () => {
  const post = vi.spyOn(api, 'post').mockResolvedValue(lookupResult)
  const get = vi.spyOn(api, 'get')
  show(route, permissions.slice(0, 2))
  expect(screen.getByRole('link', { name: 'نمای ۳۶۰ مشتری' })).toHaveAttribute('href', route)
  expect(screen.queryByRole('combobox', { name: 'روش جست‌وجو' })).not.toBeInTheDocument()
  expect(post).not.toHaveBeenCalled()
  search('شناسه کامل مشتری', 'C-449')
  expect(screen.getByRole('alert')).toHaveTextContent('شناسه کامل و معتبر')
  expect(post).not.toHaveBeenCalled()
  search('شناسه کامل مشتری', id.replaceAll('1', '۱'))
  expect(await screen.findByText(candidate.maskedMobile)).toBeVisible()
  expect(post).toHaveBeenCalledExactlyOnceWith(lookupPath, {
    kind: 'customerId', term: id, purpose: 'customer_support', page: 1, pageSize: 20,
  })
  expect(screen.queryByRole('link', { name: /مشاهده پرونده/ })).not.toBeInTheDocument()
  expect(get).not.toHaveBeenCalled()
})

it('keeps normalized mobile in the POST body, renders only masked results and follows the profile link', async () => {
  const post = vi.spyOn(api, 'post').mockResolvedValue({ ...lookupResult, items: [{ ...candidate, mobile: '+989120000123' }] })
  const get = vi.spyOn(api, 'get').mockResolvedValue(profile)
  const client = show(route, [...permissions, 'customers.read_sensitive'])
  fireEvent.change(screen.getByRole('combobox', { name: 'روش جست‌وجو' }), { target: { value: 'mobile' } })
  search('شماره همراه کامل', '۰۹۱۲ ۰۰۰ ۰۱۲۳')
  const link = await screen.findByRole('link', { name: /مشاهده پرونده C-449/ })
  expect(post).toHaveBeenCalledExactlyOnceWith(lookupPath, {
    kind: 'mobile', term: '+989120000123', purpose: 'customer_support', page: 1, pageSize: 20,
  })
  expect(screen.getByTestId('location')).toHaveTextContent(new RegExp(`^${route}$`))
  expect(client.getQueryCache().getAll()).toHaveLength(0)
  expect(screen.getByText(candidate.maskedMobile)).toBeVisible()
  expect(screen.queryByText('+989120000123')).not.toBeInTheDocument()
  fireEvent.click(link)
  expect(await screen.findByRole('heading', { name: 'مشخصات مشتری' })).toBeVisible()
  expect(screen.getByTestId('location')).toHaveTextContent(`${route}/${id}`)
  expect(get).toHaveBeenCalledExactlyOnceWith(profilePath, expect.any(AbortSignal))
  expect(JSON.stringify(client.getQueryCache().getAll().map((item) => item.queryKey))).not.toContain(id)
})

it('discards an in-flight mobile result when switching mode and distinguishes an empty lookup', async () => {
  let finish!: (value: unknown) => void
  const post = vi.spyOn(api, 'post')
    .mockReturnValueOnce(new Promise((resolve) => { finish = resolve }))
    .mockResolvedValueOnce({ ...lookupResult, items: [], total: 0 })
  show(route, [...permissions, 'customers.read_sensitive'])
  const selector = screen.getByRole('combobox', { name: 'روش جست‌وجو' })
  fireEvent.change(selector, { target: { value: 'mobile' } })
  search('شماره همراه کامل', '09120000123')
  expect(screen.getByText('در حال بارگذاری')).toBeVisible()
  fireEvent.change(selector, { target: { value: 'customerId' } })
  search('شناسه کامل مشتری', id)
  expect(await screen.findByText('نتیجه‌ای پیدا نشد')).toBeVisible()
  await act(async () => { finish(lookupResult) })
  expect(screen.queryByText(candidate.maskedMobile)).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledTimes(2)
})

it.each([
  { grants: [kycPermissions[0]!, loanPermissions[1]!] },
  { grants: [kycPermissions[1]!, loanPermissions[0]!] },
])('does not request sections with only $grants', async ({ grants }) => {
  const get = vi.spyOn(api, 'get').mockResolvedValue(profile)
  show(`${route}/${id}`, ['customers.read', 'crm.customers.read', ...grants])
  expect(await screen.findByRole('heading', { name: 'مشخصات مشتری' })).toBeVisible()
  expect(screen.getAllByRole('alert')).toHaveLength(3)
  expect(screen.queryByRole('link', { name: 'بازگشت به جست‌وجوی مشتری' })).not.toBeInTheDocument()
  expect(get).toHaveBeenCalledExactlyOnceWith(profilePath, expect.any(AbortSignal))
})

it('does not fan out on a missing or out-of-scope profile', async () => {
  const get = vi.spyOn(api, 'get').mockRejectedValue(new ApiError('http', 404))
  show(`${route}/${id}`, [...permissions, ...kycPermissions, ...loanPermissions])
  expect(await screen.findByText('موردی در محدوده دسترسی شما پیدا نشد.')).toBeVisible()
  expect(get).toHaveBeenCalledExactlyOnceWith(profilePath, expect.any(AbortSignal))
})

it('isolates KYC failure, displays exact Toman, and pages lending without reloading the profile', async () => {
  let kycCalls = 0
  const get = vi.spyOn(api, 'get')
    .mockImplementation(async (path) => {
      if (path === profilePath) return profile
      if (path.endsWith('/kyc')) {
        if (++kycCalls === 1) throw new ApiError('http', 503, { title: 'internal owner failure' })
        return { status: 'NotStarted', asOfUtc }
      }
      if (path.endsWith('?page=1')) return {
        page: 1, hasMore: true, asOfUtc, items: [{
          number: 'L-100', status: 'Active', maturity: '2027-01-03',
          outstandingPrincipal: { amountRial: '9007199254740993', currency: 'IRR' },
           installments: [{ number: 1, status: 'Scheduled', dueDate: '2027-01-02', remainingPrincipal: { amountRial: '1', currency: 'IRR' } }],
        }],
      }
      if (path.endsWith('?page=2')) return { page: 2, hasMore: false, asOfUtc, items: [] }
      throw new Error('Unexpected request')
    })
  show(`${route}/${id}`, [...permissions, ...kycPermissions, ...loanPermissions])
  expect(await screen.findByText('دریافت اطلاعات این بخش در حال حاضر ممکن نیست.')).toBeVisible()
  expect(screen.queryByText('internal owner failure')).not.toBeInTheDocument()
  expect(await screen.findByText('۹۰۰٬۷۱۹٬۹۲۵٬۴۷۴٬۰۹۹٫۳')).toBeVisible()
  const schedule = screen.getByRole('table', { name: 'اقساط قرارداد L-100' })
  expect(within(schedule).getByText('۰٫۱')).toBeVisible()
  expect(within(schedule).getByText('تومان')).toBeVisible()
  expect(within(schedule).getByText('۱۲ دی ۱۴۰۵')).toBeVisible()
  expect(screen.getByText(/هنوز پیاده‌سازی نشده است/)).toBeVisible()
  expect(screen.queryByRole('link', { name: /سوابق خرید|پرداخت|عضویت سازمانی/ })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'تلاش دوباره' }))
  expect(await screen.findByText('شروع نشده')).toBeVisible()
  fireEvent.click(within(screen.getByRole('navigation', { name: 'صفحه‌بندی قراردادها' })).getByRole('button', { name: 'بعدی' }))
  expect(await screen.findByText('قراردادی در این صفحه نیست')).toBeVisible()
  expect(screen.queryByRole('table', { name: 'اقساط قرارداد L-100' })).not.toBeInTheDocument()
  expect(get.mock.calls.map(([path]) => path)).toEqual([
    profilePath, `${profilePath}/sections/kyc`, `${profilePath}/sections/lending?page=1`,
    `${profilePath}/sections/kyc`, `${profilePath}/sections/lending?page=2`,
  ])
})

it('loads recent ticket summaries only with the separate ticket grant', async () => {
  const endpoint = `${profilePath}/sections/tickets`
  const get = vi.spyOn(api, 'get').mockImplementation(async (path) => {
    if (path === profilePath) return profile
    if (path === endpoint) return { items: [{ id: otherId, reference: 'TKT-00000001', subject: 'درخواست نمونه',
      status: 'New', priority: 'Normal', categoryLabel: 'حساب کاربری', updatedAt: asOfUtc }] }
    throw new Error('Unexpected request')
  })
  show(`${route}/${id}`, [...permissions, 'crm.tickets.read'])
  const table = await screen.findByRole('table', { name: 'درخواست‌های اخیر پشتیبانی مشتری' })
  expect(within(table).getByText('درخواست نمونه')).toBeVisible()
  expect(within(table).getByText('حساب کاربری')).toBeVisible()
  expect(within(table).getByRole('link', { name: 'TKT-00000001' })).toHaveAttribute('href', `/crm/tickets/${otherId}`)
  expect(screen.getByRole('link', { name: 'همه درخواست‌های این مشتری' })).toHaveAttribute('href', `/crm/tickets?customerId=${id}`)
  expect(screen.queryByRole('link', { name: 'ثبت درخواست برای مشتری' })).not.toBeInTheDocument()
  expect(get.mock.calls.map(([path]) => path)).toEqual([profilePath, endpoint])
})

it('separates empty ticket results from restricted ticket access', async () => {
  const endpoint = `${profilePath}/sections/tickets`
  const get = vi.spyOn(api, 'get').mockImplementation(async (path) => path === profilePath ? profile : { items: [] })
  const view = show(`${route}/${id}`, permissions)
  await screen.findByText('درخواست‌های اخیر پشتیبانی')
  expect(get.mock.calls.map(([path]) => path)).not.toContain(endpoint)
  view.unmount()
  show(`${route}/${id}`, [...permissions, 'crm.tickets.read'])
  expect(await screen.findByText('درخواست پشتیبانی پیدا نشد')).toBeVisible()
})

it('aborts pending profile and section reads when changing customer', async () => {
  const signals: Record<string, AbortSignal> = {}
  const get = vi.spyOn(api, 'get').mockImplementation(async (path, signal) => {
    signals[path] = signal!
    if (path === profilePath) return profile
    return new Promise(() => {})
  })
  show(`${route}/${id}`, [...permissions, ...kycPermissions, ...loanPermissions], <Link to={`${route}/${otherId}`}>مشتری دیگر</Link>)
  const pending = [`${profilePath}/sections/kyc`, `${profilePath}/sections/lending?page=1`]
  await waitFor(() => expect(get).toHaveBeenCalledTimes(3))
  for (const path of pending) expect(signals[path]!.aborted).toBe(false)
  fireEvent.click(screen.getByRole('link', { name: 'مشتری دیگر' }))
  await waitFor(() => expect(get).toHaveBeenCalledWith(`${base}/customers/${otherId}`, expect.any(AbortSignal)))
  for (const path of pending) expect(signals[path]!.aborted).toBe(true)
  expect(screen.queryByText(candidate.maskedMobile)).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('link', { name: 'بازگشت به جست‌وجوی مشتری' }))
  expect(signals[`${base}/customers/${otherId}`]!.aborted).toBe(true)
})
