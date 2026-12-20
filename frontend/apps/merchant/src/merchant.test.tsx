// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import { api, auth, merchantPath, root, type Identity, type Membership } from './api'
import { Merchant } from './Merchant'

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

it('redirects an anonymous deep link and does not fetch private data', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({ authenticated: false })
  show('/branches/private')
  expect(await screen.findByTestId('merchant-login')).toBeVisible()
  expect(get.mock.calls.map(([path]) => path)).toEqual([`${auth}/status`])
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
