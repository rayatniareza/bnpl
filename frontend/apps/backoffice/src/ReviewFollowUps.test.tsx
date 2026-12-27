// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { admin, api, Staff, type Session } from './common'
import { ReviewFollowUps } from './ReviewFollowUps'
import { Queue, Review, type Application } from './Reviews'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

const applicationPath = `${admin}/kyc/applications/app-id`
const path = `${applicationPath}/follow-ups`
const resolveLabel = 'اتمام رسیدگی به پیگیری'
const opened = {
  trackingReference: '1770b896-5579-4f4f-8607-2295ebfdb127',
  status: 'Open', createdAt: '2026-12-27T06:00:00Z', resolvedAt: null,
}

function show(permissions: string[], content = <ReviewFollowUps applicationPath={applicationPath} assignedReviewerId={null} />) {
  const staff: Session = {
    id: 'reviewer', username: 'operator', sessionId: 'session', permissions, roles: [],
    mustChangePassword: false, expiresAt: '2026-12-27T12:00:00Z',
  }
  return render(<MemoryRouter><QueryClientProvider client={new QueryClient()}>
    <Staff.Provider value={staff}>{content}</Staff.Provider>
  </QueryClientProvider></MemoryRouter>)
}

it('does not request follow-ups without KYC read access', () => {
  const get = vi.spyOn(api, 'get')
  show(['customers.kyc.review'])
  expect(screen.queryByRole('heading')).not.toBeInTheDocument()
  expect(get).not.toHaveBeenCalled()
})

it('allows a read-only reviewer to see the reference and status, but not resolve', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue([opened])
  show(['customers.kyc.read'])
  expect(await screen.findByText(opened.trackingReference)).toBeVisible()
  expect(screen.getByText('در انتظار رسیدگی')).toBeVisible()
  expect(screen.queryByRole('button', { name: resolveLabel })).not.toBeInTheDocument()
  expect(get).toHaveBeenCalledWith(path, expect.any(AbortSignal))
})

it('marks open follow-ups on the existing KYC queue row without requesting each application', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({ items: [
    { id: 'app-id', customerNumber: 'RY-OPEN', status: 'UnderReview', hasOpenFollowUp: true },
    { id: 'other-id', customerNumber: 'RY-CLOSED', status: 'UnderReview', hasOpenFollowUp: false },
  ], total: 2, page: 1, pageSize: 20 })
  show(['customers.kyc.read'], <Queue />)
  const openRow = await screen.findByRole('row', { name: /RY-OPEN/ })
  expect(within(openRow).getByText('پیگیری باز')).toBeVisible()
  expect(within(openRow).getByRole('link', { name: 'جزئیات' })).toHaveAttribute('href', '/kyc/app-id')
  expect(within(screen.getByRole('row', { name: /RY-CLOSED/ })).queryByText('پیگیری باز')).not.toBeInTheDocument()
  expect(get).toHaveBeenCalledExactlyOnceWith(`${admin}/kyc/applications?page=1&pageSize=20`, expect.any(AbortSignal))
})

it('shows the request but hides resolution when assigned to a different reviewer', async () => {
  vi.spyOn(api, 'get').mockResolvedValue([opened])
  show(['customers.kyc.read', 'customers.kyc.review'],
    <ReviewFollowUps applicationPath={applicationPath} assignedReviewerId="different-reviewer" />)
  expect(await screen.findByText(opened.trackingReference)).toBeVisible()
  expect(screen.queryByRole('button', { name: resolveLabel })).not.toBeInTheDocument()
})

it('confirms resolution independently of the existing KYC decision and refreshes the status', async () => {
  let items: object[] = [opened]
  const application: Application = {
    id: 'app-id', customerId: 'customer', customerNumber: 'RY-TEST', firstName: null, lastName: null,
    nationalId: null, birthDate: null, status: 'Submitted', version: 7, applicationVersion: 1,
    assignedReviewerId: null, internalReviewNotes: null, customerVisibleMessage: null,
    submittedAt: '2026-12-26T12:00:00Z', reviewedAt: null, decidedAt: null, documents: [], history: [],
  }
  vi.spyOn(api, 'get').mockImplementation(async (request) => {
    if (request === applicationPath) return application
    if (request === path) return items
    throw new Error(`unexpected GET ${request}`)
  })
  const post = vi.spyOn(api, 'post').mockImplementation(async () => {
    const resolved = { ...opened, status: 'Resolved', resolvedAt: '2026-12-27T08:00:00Z' }
    items = [resolved]
    return resolved
  })
  const user = userEvent.setup()
  show(['customers.kyc.read', 'customers.kyc.review'], <Review id={application.id} />)
  await user.click(await screen.findByRole('button', { name: resolveLabel }))
  expect(post).not.toHaveBeenCalled()
  const dialog = screen.getByRole('dialog', { name: resolveLabel })
  await user.click(within(dialog).getByRole('button', { name: 'تأیید' }))
  expect(await screen.findByText('رسیدگی‌شده')).toBeVisible()
  expect(post).toHaveBeenCalledExactlyOnceWith(`${path}/${opened.trackingReference}/resolve`)
  expect(screen.queryByRole('button', { name: resolveLabel })).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'شروع بررسی' })).toBeVisible()
  expect(screen.getByText('در انتظار بررسی')).toBeVisible()
})
