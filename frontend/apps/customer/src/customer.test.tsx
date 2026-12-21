// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { ApiError } from '@ry/api-client'
import { api, auth, me, type Customer } from './api'
import { Login } from './Login'
import { Account } from './Account'
import { EditProfile, validBirthDate, validNationalId } from './EditProfile'
import { Documents, fileError } from './Documents'
import { Status } from './Profile'

vi.hoisted(() => { vi.stubEnv('VITE_API_URL', 'http://localhost:8080') })

const profile: Customer = {
  customerNumber: 'RY-TEST', mobile: '+989100000000', firstName: null, lastName: null,
  nationalId: null, birthDate: null, email: null, address: null, city: null, province: null,
  postalCode: null, status: 'PendingOnboarding', kycStatus: 'NotStarted', version: 1,
  onboarding: { nextAction: 'CompleteProfile', percentage: 20, missingFields: ['firstName'] },
}
const challenge = () => ({ challengeId: 'test', expiresAt: new Date(Date.now() + 120000).toISOString(), resendAfterSeconds: 60 })
const session = { id: 'test', sessionId: 'first-session' }
const byId = (id: string) => screen.getByTestId(id)
const fill = (id: string, value: string) => fireEvent.change(byId(id), { target: { value } })

function show(element: React.ReactNode, path = '/') {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<MemoryRouter initialEntries={[path]}><QueryClientProvider client={cache}>{element}</QueryClientProvider></MemoryRouter>)
  return cache
}

beforeEach(() => {
  vi.stubGlobal('scrollTo', vi.fn())
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return session
    if (path === me) return profile
    throw new Error('unexpected GET')
  })
})
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
  vi.useRealTimers()
})

it('validates mobile locally and normalizes Persian mobile and pasted mixed digits before sending', async () => {
  const user = userEvent.setup()
  const post = vi.spyOn(api, 'post').mockResolvedValueOnce(challenge()).mockResolvedValueOnce(session)
  const login = vi.fn()
  render(<Login onLogin={login} />)
  fill('mobile', '۱۲۳')
  await user.click(byId('request-otp'))
  expect(byId('mobile')).toBeInvalid()
  expect(post).not.toHaveBeenCalled()
  fill('mobile', '۰۹۱۰ ۰۰۰ ۰۰۰۰')
  await user.click(byId('request-otp'))
  expect(post).toHaveBeenCalledWith(`${auth}/otp/request`, { mobile: profile.mobile })
  expect(byId('otp')).toHaveFocus()
  expect(byId('otp')).toHaveAttribute('autocomplete', 'one-time-code')
  await user.paste('۱۲۳-٤٥٦')
  await user.keyboard('{Enter}')
  expect(post).toHaveBeenLastCalledWith(`${auth}/otp/verify`, { challengeId: 'test', code: '123456' })
  expect(login).toHaveBeenCalledWith(session)
})

it('gates resend by the server countdown, renews the challenge and blocks expired verification', async () => {
  vi.useFakeTimers()
  const post = vi.spyOn(api, 'post').mockImplementation(async () => challenge())
  render(<Login onLogin={vi.fn()} />)
  fill('mobile', profile.mobile)
  await act(async () => { fireEvent.click(byId('request-otp')) })
  expect(byId('resend-otp')).toBeDisabled()
  await act(() => vi.advanceTimersByTimeAsync(60000))
  expect(byId('resend-otp')).toBeEnabled()
  await act(async () => { fireEvent.click(byId('resend-otp')) })
  expect(post).toHaveBeenLastCalledWith(`${auth}/otp/resend`, { challengeId: 'test' })
  expect(byId('resend-otp')).toBeDisabled()
  await act(() => vi.advanceTimersByTimeAsync(120000))
  expect(byId('verify-otp')).toBeDisabled()
  expect(screen.getByRole('alert')).toHaveTextContent('زمان اعتبار کد')
  fireEvent.click(byId('change-mobile'))
  expect(byId('mobile')).toHaveFocus()
})

it('reports invalid codes without surfacing raw server messages', async () => {
  const user = userEvent.setup()
  vi.spyOn(api, 'post').mockResolvedValueOnce(challenge()).mockRejectedValueOnce(new ApiError('http', 400, { title: 'server detail', code: 'otp.invalid' }))
  render(<Login onLogin={vi.fn()} />)
  fill('mobile', profile.mobile)
  await user.click(byId('request-otp'))
  fill('otp', '۰۰۰۰۰۰')
  await user.click(byId('verify-otp'))
  expect(screen.getByRole('alert')).toHaveTextContent('کد تأیید درست نیست')
  expect(screen.queryByText('server detail')).not.toBeInTheDocument()
})

it('honors the server retry delay on throttled requests', async () => {
  vi.useFakeTimers()
  vi.spyOn(api, 'post').mockRejectedValueOnce(new ApiError('http', 429, undefined, 7))
  render(<Login onLogin={vi.fn()} />)
  fill('mobile', profile.mobile)
  await act(async () => { fireEvent.click(byId('request-otp')) })
  expect(screen.getByRole('alert')).toHaveTextContent('تعداد درخواست‌ها')
  expect(byId('request-otp')).toBeDisabled()
  await act(() => vi.advanceTimersByTimeAsync(7000))
  expect(byId('request-otp')).toBeEnabled()
})

it('does not request private profile data for an anonymous deep link', async () => {
  vi.mocked(api.get).mockResolvedValueOnce({ authenticated: false })
  show(<Account services={null} />, '/documents')
  expect(await screen.findByTestId('mobile')).toBeVisible()
  expect(api.get).toHaveBeenCalledTimes(1)
})

const organizationsPath = `${me}/organizations`
const invitationsPath = `${me}/organization-invitations`
const invitation = {
  id: 'invitation', organizationName: 'سازمان آزمایشی', organizationNumber: 'RY-ORG', employeeNumber: '0001',
  membershipStatus: 'Active', linkingStatus: 'PendingCustomerConfirmation', programName: null,
  employmentStartDate: null, employmentEndDate: null, version: 3,
}

it.each(['confirm', 'decline', 'dispute'] as const)('reviews an eligible invitation and sends the version on %s', async action => {
  let answered = false
  vi.mocked(api.get).mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return session
    if (path === me) return { ...profile, status: 'Active', kycStatus: 'Approved' }
    if (path === invitationsPath) return answered ? [] : [invitation]
    if (path === organizationsPath) return answered && action === 'confirm' ? [{ ...invitation, linkingStatus: 'Linked', programName: 'طرح آزمایشی' }] : []
    throw new Error('unexpected GET')
  })
  const post = vi.spyOn(api, 'post').mockImplementation(async () => { answered = true; return invitation })
  show(<Account services={null} />, '/profile')
  fireEvent.click(await screen.findByTestId('customer-organizations'))
  fireEvent.click(await screen.findByTestId('organization-membership-invitation'))
  expect(await screen.findByText('0001')).toBeVisible()
  fireEvent.click(await screen.findByTestId(`organization-${action}`))
  expect(post).not.toHaveBeenCalled()
  fireEvent.click(await screen.findByTestId('organization-submit'))
  const outcome = { confirm: 'طرح آزمایشی', decline: 'دعوت‌نامه رد شد.', dispute: 'گزارش مغایرت برای بررسی ثبت شد.' }[action]
  await waitFor(() => expect(screen.getByText(outcome)).toBeVisible())
  expect(post).toHaveBeenCalledWith(`${invitationsPath}/invitation/${action}`, { version: 3 })
  if (action === 'confirm') expect(screen.getByText(/تخصیص اعتبار پس از بررسی شرایط/)).toBeVisible()
})

it('explains required verification and does not offer organization decisions before KYC', async () => {
  vi.mocked(api.get).mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return session
    if (path === me) return profile
    if (path === invitationsPath || path === organizationsPath) return []
    throw new Error('unexpected GET')
  })
  show(<Account services={null} />, '/organizations/invitation')
  expect(await screen.findByRole('link', { name: 'پیگیری احراز هویت' })).toHaveAttribute('href', '/kyc')
  expect(await screen.findByText('عضویت یا دعوت‌نامه در دسترس نیست')).toBeVisible()
  expect(screen.queryByTestId('organization-confirm')).not.toBeInTheDocument()
  expect(screen.queryByTestId('organization-dispute')).not.toBeInTheDocument()
})

it.each(['logout', 'logout-all', 'expired'])('removes private account data after %s', async mode => {
  const post = vi.spyOn(api, 'post').mockResolvedValue(undefined)
  const cache = show(<Account services={null} />, '/profile')
  expect(await screen.findByTestId('customer-number')).toHaveTextContent(profile.customerNumber)
  if (mode === 'expired') {
    act(() => { window.dispatchEvent(new Event('ry:expired')) })
  } else {
    fireEvent.click(byId(mode))
    await waitFor(() => expect(post).toHaveBeenCalledWith(`${auth}/${mode}`))
  }
  expect(await screen.findByTestId('mobile')).toBeVisible()
  expect(screen.queryByTestId('customer-number')).not.toBeInTheDocument()
  expect(cache.getQueryData(['customer-session'])).toBeNull()
})

it('renders server progress, a masked number and the next onboarding route', async () => {
  show(<Account services={null} />)
  expect(await screen.findByTestId('next-action')).toHaveAttribute('href', '/profile/edit')
  expect(screen.getByRole('progressbar')).toHaveAttribute('value', '20')
  expect(screen.getByText('۰۹۱۰••••۰۰۰')).toBeVisible()
  expect(screen.queryByText(profile.mobile)).not.toBeInTheDocument()
})

it('starts with an empty private cache on account change', async () => {
  const cache = show(<Account services={null} />)
  expect(await screen.findByTestId('customer-number')).toHaveTextContent(profile.customerNumber)
  vi.mocked(api.get).mockResolvedValueOnce({ ...profile, customerNumber: 'RY-SECOND' })
  act(() => { cache.setQueryData(['customer-session'], { id: 'other', sessionId: 'other-session' }) })
  expect(await screen.findByText('RY-SECOND')).toBeVisible()
  expect(screen.queryByText(profile.customerNumber)).not.toBeInTheDocument()
})

it('validates national ID checksum, leading zeros and leap-day boundaries', () => {
  expect(validNationalId('0013546783')).toBe(true)
  expect(validNationalId('0013546784')).toBe(false)
  expect(validNationalId('1111111111')).toBe(false)
  expect(validBirthDate('1399/12/30')).toBe(true)
  expect(validBirthDate('1400/12/30')).toBe(false)
  expect(validBirthDate('1499/01/01')).toBe(false)
})

it('requires identity fields, preserves the verified mobile and submits the Jalali date', async () => {
  const put = vi.spyOn(api, 'put').mockResolvedValue(profile)
  show(<EditProfile customer={profile} />)
  expect(screen.getByLabelText('شماره همراه تأییدشده')).toHaveAttribute('readonly')
  fireEvent.click(byId('save-profile'))
  await waitFor(() => expect(byId('firstName')).toBeInvalid())
  expect(put).not.toHaveBeenCalled()
  fill('firstName', 'نگار')
  fill('lastName', 'آزمایشی')
  fill('nationalId', '۰۰۱۳۵۴۶۷۸۳')
  fill('birthDateJalali', '۱۳۷۰/۰۱/۰۱')
  fireEvent.click(byId('save-profile'))
  await waitFor(() => expect(put).toHaveBeenCalledWith(`${me}/profile`, expect.objectContaining({ nationalId: '0013546783', birthDateJalali: '1370/01/01', version: 1 })))
  expect(put.mock.calls[0]?.[1]).not.toHaveProperty('mobile')
})

it('distinguishes development approval from a correction request', () => {
  const view = render(<Status status="Approved" />)
  expect(byId('kyc-status')).toHaveTextContent('آزمایشی')
  view.rerender(<Status status="ChangesRequested" />)
  expect(byId('kyc-status')).toHaveTextContent('نیاز به اصلاح')
})

it('rejects mismatched, empty and oversized documents', () => {
  expect(fileError(new File(['x'], 'image.jpg', { type: 'image/png' }))).toBeTruthy()
  expect(fileError(new File([], 'image.png', { type: 'image/png' }))).toBeTruthy()
  expect(fileError(new File([new Uint8Array(5242881)], 'image.png', { type: 'image/png' }))).toBeTruthy()
})

it('retains the selected file on network failure, permits retry and revokes its preview', async () => {
  const revoke = vi.fn()
  vi.stubGlobal('URL', Object.assign(class extends URL {}, { createObjectURL: () => 'blob:local', revokeObjectURL: revoke }))
  vi.mocked(api.get).mockResolvedValue({ status: 'Draft', documents: [] })
  const upload = vi.spyOn(api, 'upload').mockRejectedValueOnce(new ApiError('network')).mockResolvedValueOnce({})
  show(<Documents customer={profile} />)
  const file = new File(['image'], 'front.png', { type: 'image/png' })
  fireEvent.change(await screen.findByTestId('NationalCardFront'), { target: { files: [file] } })
  expect(byId('local-NationalCardFront')).toHaveAttribute('src', 'blob:local')
  fireEvent.click(byId('upload-NationalCardFront'))
  expect(await screen.findByText(/اتصال اینترنت/)).toBeVisible()
  expect(byId('submit-kyc')).toBeDisabled()
  fireEvent.click(byId('upload-NationalCardFront'))
  await waitFor(() => expect(revoke).toHaveBeenCalledWith('blob:local'))
  expect(upload).toHaveBeenCalledTimes(2)
  expect(upload.mock.calls[1]?.[1].get('documentType')).toBe('NationalCardFront')
})
