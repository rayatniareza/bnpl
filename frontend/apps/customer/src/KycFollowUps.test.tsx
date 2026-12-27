// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import { api, me, type Customer } from './api'
import { Kyc } from './Kyc'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

const applicationPath = `${me}/kyc`
const followUpsPath = `${applicationPath}/follow-ups`
const requestLabel = 'ثبت درخواست پیگیری'
const application = {
  id: 'kyc-id', status: 'UnderReview', version: 7, applicationVersion: 1,
  submittedAt: '2026-12-26T12:00:00Z', decidedAt: null, documents: [],
}
const profile: Customer = {
  customerNumber: 'RY-TEST', mobile: '+989100000000', firstName: 'آزمایشی', lastName: 'آزمایشی',
  nationalId: null, birthDate: null, email: null, address: null, city: null, province: null,
  postalCode: null, status: 'PendingOnboarding', kycStatus: 'UnderReview', version: 1,
  onboarding: { nextAction: 'WaitForReview', percentage: 80, missingFields: [] },
}
const opened = {
  trackingReference: '1770b896-5579-4f4f-8607-2295ebfdb127', applicationId: application.id,
  version: application.version, status: 'Open', createdAt: '2026-12-27T06:00:00Z', resolvedAt: null,
}

function show() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<MemoryRouter><QueryClientProvider client={client}>
    <Kyc customer={profile} />
  </QueryClientProvider></MemoryRouter>)
}

it('registers only on the explicit action and restores the server tracking reference on remount', async () => {
  let items: object[] = []
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === applicationPath) return application
    if (path === `${applicationPath}/history`) return [application]
    if (path === followUpsPath) return items
    throw new Error(`unexpected GET ${path}`)
  })
  const post = vi.spyOn(api, 'post').mockImplementation(async () => {
    items = [opened]
    return opened
  })
  const user = userEvent.setup()
  const firstView = show()
  const request = await screen.findByRole('button', { name: requestLabel })
  expect(post).not.toHaveBeenCalled()
  await user.click(request)
  expect(await screen.findByText(opened.trackingReference)).toBeVisible()
  expect(screen.getByText('در انتظار رسیدگی')).toBeVisible()
  expect(screen.queryByRole('button', { name: requestLabel })).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledExactlyOnceWith(followUpsPath, { applicationId: application.id, version: 7 })

  firstView.unmount()
  show()
  expect(await screen.findByText(opened.trackingReference)).toBeVisible()
  expect(screen.queryByRole('button', { name: requestLabel })).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledTimes(1)
})

it('recovers the existing reference when another session creates the follow-up first', async () => {
  let reads = 0
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === applicationPath) return application
    if (path === `${applicationPath}/history`) return []
    if (path === followUpsPath) return reads++ ? [opened] : []
    throw new Error(`unexpected GET ${path}`)
  })
  const post = vi.spyOn(api, 'post').mockRejectedValue(new ApiError('http', 409, {
    title: 'Conflict', code: 'kyc.follow_up_open',
  }))
  show()
  await userEvent.click(await screen.findByRole('button', { name: requestLabel }))
  const section = screen.getByRole('region', { name: 'پیگیری احراز هویت' })
  expect(await within(section).findByText(opened.trackingReference)).toBeVisible()
  expect(within(section).queryByRole('button', { name: requestLabel })).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledTimes(1)
})

it.each([['UnderReview', true], ['Approved', false]])('shows the resolved reference for %s and offers a new request only when eligible', async (status, canRequest) => {
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === applicationPath) return { ...application, status }
    if (path === `${applicationPath}/history`) return []
    if (path === followUpsPath) return [{ ...opened, status: 'Resolved', resolvedAt: '2026-12-27T08:00:00Z' }]
    throw new Error(`unexpected GET ${path}`)
  })
  show()
  expect(await screen.findByText(opened.trackingReference)).toBeVisible()
  expect(screen.getByText('رسیدگی‌شده')).toBeVisible()
  expect(Boolean(screen.queryByRole('button', { name: requestLabel }))).toBe(canRequest)
})

it('keeps earlier references visible in a new draft and only blocks a follow-up for the current case', async () => {
  const earlierOpen = { ...opened, applicationId: 'earlier-case', trackingReference: 'earlier-open-reference' }
  const earlierResolved = {
    ...earlierOpen, trackingReference: 'earlier-resolved-reference', status: 'Resolved', resolvedAt: '2026-12-27T07:00:00Z',
  }
  let current = { ...application, status: 'Draft', applicationVersion: 2, submittedAt: '' }
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === applicationPath) return current
    if (path === `${applicationPath}/history`) return []
    if (path === followUpsPath) return [earlierOpen, earlierResolved]
    throw new Error(`unexpected GET ${path}`)
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue(opened)
  const draftView = show()
  expect(await screen.findByText(earlierOpen.trackingReference)).toBeVisible()
  expect(screen.getByText(earlierResolved.trackingReference)).toBeVisible()
  expect(screen.getByText('در انتظار رسیدگی')).toBeVisible()
  expect(screen.getByText('رسیدگی‌شده')).toBeVisible()
  expect(screen.queryByRole('button', { name: requestLabel })).not.toBeInTheDocument()

  draftView.unmount()
  current = { ...current, status: 'Submitted', submittedAt: application.submittedAt }
  show()
  const request = await screen.findByRole('button', { name: requestLabel })
  expect(screen.getByText(earlierOpen.trackingReference)).toBeVisible()
  expect(post).not.toHaveBeenCalled()
  await userEvent.click(request)
  expect(await screen.findByText(opened.trackingReference)).toBeVisible()
  expect(screen.getByText(earlierResolved.trackingReference)).toBeVisible()
  expect(screen.queryByRole('button', { name: requestLabel })).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledExactlyOnceWith(followUpsPath, { applicationId: application.id, version: application.version })
})
