// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ApiError } from '@ry/api-client'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { api, me, usePrivate, type Application, type Customer, type Evidence, type Side } from './api'
import { Documents } from './Documents'

vi.hoisted(() => { vi.stubEnv('VITE_API_URL', 'http://localhost:8080') })

const front = 'NationalCardFront'
const back = 'NationalCardBack'
const document = (id: string, documentType: Side, version = 1): Evidence => ({
  id, documentType, reviewStatus: 'Pending', reviewReason: null, uploadedAt: '2026-12-27T00:00:00Z', version,
})
const image = (name: string) => new File(['synthetic'], name, { type: 'image/png' })
const profile: Customer = {
  customerNumber: 'RY-TEST', mobile: '+989100000000', firstName: 'آزمایشی', lastName: 'نمونه',
  nationalId: null, birthDate: null, email: null, address: null, city: null, province: null,
  postalCode: null, status: 'PendingOnboarding', kycStatus: 'Draft', version: 1,
  onboarding: { nextAction: 'UploadDocuments', percentage: 80, missingFields: [] },
}
const draft = (documents: Evidence[]): Application => ({
  id: 'draft', status: 'Draft', applicationVersion: 1, submittedAt: null, decidedAt: null,
  customerVisibleMessage: null, documents,
})
const select = (side: Side, file: File) => fireEvent.change(screen.getByTestId(side), { target: { files: [file] } })

function show(initial: Evidence[] = []) {
  let latest = initial
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${me}/kyc`) return draft(latest)
    if (path === me) return { ...profile, onboarding: { ...profile.onboarding, nextAction: latest.length === 2 ? 'Submit' : 'UploadDocuments' } }
    throw new Error('unexpected GET')
  })
  const blob = vi.spyOn(api, 'blob').mockImplementation(async path => new Blob([path], { type: 'image/png' }))
  const post = vi.spyOn(api, 'post').mockResolvedValue(draft(initial))
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: 3 } } })
  function Page() {
    const customer = usePrivate<Customer>(me)
    return customer.data && <Documents customer={customer.data} />
  }
  const view = render(<MemoryRouter><QueryClientProvider client={cache}><Page /></QueryClientProvider></MemoryRouter>)
  return { ...view, save: (doc: Evidence) => { latest = [...latest.filter(item => item.documentType !== doc.documentType), doc] }, get, blob, post }
}

const createUrl = vi.fn<(blob: Blob) => string>()
const revokeUrl = vi.fn()
beforeEach(() => {
  createUrl.mockClear()
  createUrl.mockImplementation(value => value instanceof File ? `blob:${value.name}` : `blob:saved-${createUrl.mock.calls.length}`)
  revokeUrl.mockClear()
  vi.stubGlobal('URL', Object.assign(class extends URL {}, { createObjectURL: createUrl, revokeObjectURL: revokeUrl }))
})
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('uploads on selection, shows measured progress, refreshes the replaced preview, and submits only after confirmation', async () => {
  const user = userEvent.setup()
  const { get, blob, post, save } = show([document('old-front', front), document('back', back)])
  const replacement = document('new-front', front, 2)
  let acknowledge!: (doc: Evidence) => void
  const upload = vi.spyOn(api, 'upload').mockImplementation(() => new Promise(resolve => { acknowledge = resolve }))
  await screen.findByTestId(`preview-${front}`)
  const oldUrl = screen.getByTestId(`preview-${front}`).getAttribute('src')
  const file = image('replacement.png')
  select(front, file)
  expect(upload).toHaveBeenCalledTimes(1)
  expect(upload.mock.calls[0]?.[0]).toBe(`${me}/documents`)
  expect(upload.mock.calls[0]?.[1].get('documentType')).toBe(front)
  expect(upload.mock.calls[0]?.[1].get('file')).toBe(file)
  expect(screen.getByTestId(`local-${front}`)).toHaveAttribute('src', 'blob:replacement.png')
  expect(screen.getByTestId(`upload-progress-${front}`)).not.toHaveAttribute('value')
  expect(screen.getByTestId(back)).toBeDisabled()
  expect(screen.getByTestId('submit-kyc')).toBeDisabled()
  expect(screen.queryByTestId(`upload-${front}`)).not.toBeInTheDocument()
  select(front, image('another.png'))
  expect(upload).toHaveBeenCalledTimes(1)

  act(() => upload.mock.calls[0]?.[2]?.(37))
  expect(screen.getByTestId(`upload-progress-${front}`)).toHaveAttribute('value', '37')
  expect(screen.getByText('در حال بارگذاری ۳۷٪')).toBeVisible()
  act(() => upload.mock.calls[0]?.[2]?.(100))
  expect(screen.getByTestId('submit-kyc')).toBeDisabled()
  expect(post).not.toHaveBeenCalled()

  const previousGet = get.getMockImplementation()!
  let releaseRefresh!: () => void
  const refresh = new Promise<void>(resolve => { releaseRefresh = resolve })
  get.mockImplementation(async (path, signal) => {
    if (path === `${me}/kyc`) await refresh
    return previousGet(path, signal)
  })
  save(replacement)
  await act(async () => acknowledge(replacement))
  expect(screen.getByTestId(`local-${front}`)).toBeVisible()
  expect(screen.getByTestId('submit-kyc')).toBeDisabled()
  expect(blob).not.toHaveBeenCalledWith(`${me}/documents/new-front`, expect.anything())
  await act(async () => releaseRefresh())
  expect(await screen.findByTestId(`preview-${front}`)).not.toHaveAttribute('src', oldUrl)
  expect(blob).toHaveBeenCalledWith(`${me}/documents/new-front`, expect.any(AbortSignal))
  expect(revokeUrl).toHaveBeenCalledWith('blob:replacement.png')
  expect(screen.getByTestId(front)).toHaveAccessibleName('جایگزینی تصویر')
  expect(post).not.toHaveBeenCalled()
  await user.click(screen.getByTestId('submit-kyc'))
  expect(screen.getByRole('dialog')).toBeVisible()
  expect(post).not.toHaveBeenCalled()
  await user.click(screen.getByTestId('confirm-submit'))
  expect(post).toHaveBeenCalledExactlyOnceWith(`${me}/kyc/submit`)
})

it('rejects invalid selection without sending and retries the failed side only on explicit request', async () => {
  const { save, post } = show()
  const evidence = document('front', front)
  const upload = vi.spyOn(api, 'upload').mockRejectedValueOnce(new ApiError('network')).mockImplementationOnce(async () => {
    save(evidence)
    return evidence
  })
  await screen.findByTestId(front)
  select(front, image('wrong-extension.jpg'))
  expect(screen.getByText('تصویر JPEG یا PNG انتخاب کنید.')).toBeVisible()
  expect(upload).not.toHaveBeenCalled()
  const file = image('front.png')
  select(front, file)
  expect(await screen.findByText(/اتصال اینترنت/)).toBeVisible()
  expect(upload).toHaveBeenCalledTimes(1)
  expect(screen.getByTestId(`local-${front}`)).toHaveAttribute('src', 'blob:front.png')
  expect(screen.queryByTestId(`upload-${back}`)).not.toBeInTheDocument()
  expect(screen.getByTestId('submit-kyc')).toBeDisabled()

  fireEvent.click(screen.getByTestId(`upload-${front}`))
  expect(await screen.findByTestId(`preview-${front}`)).toBeVisible()
  expect(upload).toHaveBeenCalledTimes(2)
  expect(upload.mock.calls[1]?.[1].get('file')).toBe(file)
  expect(screen.queryByTestId(`upload-${front}`)).not.toBeInTheDocument()
  expect(screen.getByTestId('submit-kyc')).toBeDisabled()
  expect(post).not.toHaveBeenCalled()
})

it('aborts on leaving and never applies a late success or progress to a new view', async () => {
  const { unmount } = show()
  let acknowledge!: (doc: Evidence) => void
  const upload = vi.spyOn(api, 'upload').mockImplementation(() => new Promise(resolve => { acknowledge = resolve }))
  await screen.findByTestId(front)
  select(front, image('private.png'))
  const [,, progress, signal] = upload.mock.calls[0]!
  expect(signal?.aborted).toBe(false)
  unmount()
  expect(signal?.aborted).toBe(true)
  expect(revokeUrl).toHaveBeenCalledWith('blob:private.png')

  const { get } = show()
  await screen.findByTestId(front)
  const reads = get.mock.calls.length
  await act(async () => {
    progress?.(99)
    acknowledge(document('stale', front))
  })
  expect(screen.queryByRole('progressbar')).not.toBeInTheDocument()
  expect(screen.queryByTestId(`preview-${front}`)).not.toBeInTheDocument()
  expect(get).toHaveBeenCalledTimes(reads)
})
