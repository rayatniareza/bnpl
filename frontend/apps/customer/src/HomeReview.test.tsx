// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { api, me } from './api'
import { HomeFinances } from './HomeFinances'
import { Stores } from './Stores'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))
afterEach(() => { cleanup(); vi.restoreAllMocks() })

function show(element: React.ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<MemoryRouter><QueryClientProvider client={client}>{element}</QueryClientProvider></MemoryRouter>)
}

it('hides empty debt and purchases, but preserves an actionable merchant preview', async () => {
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path.endsWith('/credit/products')) return []
    if (path.includes('/credit/applications') || path.includes('/credit/facilities')) return { items: [] }
    if (path.endsWith('/credit/summary')) return { creditLimitRial: '0', spendableRial: '0', utilizedAmountRial: '0', reservedAmountRial: '0' }
    if (path.endsWith('/loans')) return []
    if (path.includes('/purchases?')) return { items: [] }
    if (path.includes('/merchant-directory')) return { items: [{ id: 'm1', displayName: 'فروشگاه آزمایشی' }], hasNext: false }
    if (path.includes('/notifications')) return []
    throw new Error(`unexpected GET ${path}`)
  })
  show(<HomeFinances />)
  expect(await screen.findByText('فروشگاه آزمایشی')).toBeVisible()
  expect(await screen.findByText('اعتبار قابل استفاده')).toBeVisible()
  expect(screen.queryByText('اقساط پیش رو و معوق')).not.toBeInTheDocument()
  expect(screen.queryByText('مانده بدهی قراردادهای اخیر')).not.toBeInTheDocument()
  expect(screen.queryByText('خریدهای اخیر')).not.toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'مشاهده فروشگاه‌ها' })).toHaveAttribute('href', '/stores')
})

it('navigates merchant directory pages and returns to the previous page', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async path => path.endsWith('page=1')
    ? { items: [{ id: 'm1', displayName: 'فروشگاه یک' }], hasNext: true }
    : { items: [{ id: 'm2', displayName: 'فروشگاه دو' }], hasNext: false })
  show(<Stores />)
  expect(await screen.findByText('فروشگاه یک')).toBeVisible()
  await userEvent.click(screen.getByRole('button', { name: 'بعدی' }))
  expect(await screen.findByText('فروشگاه دو')).toBeVisible()
  expect(screen.getByRole('button', { name: 'بعدی' })).toBeDisabled()
  await userEvent.click(screen.getByRole('button', { name: 'قبلی' }))
  expect(await screen.findByText('فروشگاه یک')).toBeVisible()
  expect(get).toHaveBeenCalledWith(`${me}/merchant-directory?page=2`, expect.any(AbortSignal))
})
