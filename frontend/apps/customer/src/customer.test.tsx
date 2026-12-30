// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, waitForElementToBeRemoved } from '@testing-library/react'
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
import { HomeFinances } from './HomeFinances'
import { Installments } from './Installments'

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

it('opens support from Profile without removing existing account actions', async () => {
  vi.mocked(api.get).mockImplementation(async path => {
    if (path === `${auth}/status`) return { authenticated: true }
    if (path === `${auth}/me`) return session
    if (path === me) return { ...profile, kycStatus: 'Approved', onboarding: { ...profile.onboarding, nextAction: 'Completed' } }
    if (path.startsWith(`${me}/support/conversations`)) return { items: [], page: 1, pageSize: 20, hasMore: false }
    throw new Error('unexpected GET')
  })
  show(<Account />, '/profile')
  const support = await screen.findByRole('link', { name: 'پشتیبانی' })
  expect(support).toHaveAttribute('href', '/profile/support')
  expect(screen.getByRole('link', { name: 'ویرایش اطلاعات' })).toHaveAttribute('href', '/profile/edit')
  expect(screen.getByRole('link', { name: 'نشست‌های فعال' })).toHaveAttribute('href', '/sessions')
  fireEvent.click(support)
  expect(await screen.findByRole('heading', { name: 'پشتیبانی' })).toBeVisible()
})

async function showLoadedHomeFinances() {
  show(<HomeFinances />)
  // Wait for the independent queries to render before looking up accessible names.
  await waitForElementToBeRemoved(() => screen.queryAllByText('در حال بارگذاری'))
}

it('links the oldest outstanding installment and a recent persisted purchase from home', async () => {
  vi.mocked(api.get).mockImplementation(async path => {
    if (path === `${me}/credit/products`) return []
    if (/\/credit\/(applications|facilities)\?/.test(path)) return { items: [] }
    if (path === `${me}/credit/summary`) return { creditLimitRial: '200000000', spendableRial: '110000000', utilizedAmountRial: '90000000', reservedAmountRial: '0' }
    if (path === `${me}/loans`) return [{ id: 'contract-1', outstandingRial: '90000000', installments: [
      { id: 'checkout', dueDate: '2026-10-25', remainingRial: '100', checkout: true, daysPastDue: 62 },
      { id: 'first', dueDate: '2026-11-25', remainingRial: '30000000', checkout: false, daysPastDue: 31 },
    ] }]
    if (path === `${me}/purchases?page=1`) return { items: [{ id: 'purchase-1', merchantName: 'پذیرنده آزمایشی', number: 'RY-ORD-1', grossRial: '120000000' }] }
    if (path === `${me}/notifications`) return [{ id: 'notice-1', kind: 'PurchaseConfirmed', reference: 'purchase-1', readAtUtc: null }]
    if (path === `${me}/merchant-directory?page=1`) return { items: [{ id: 'merchant-1', displayName: 'فروشگاه آزمایشی' }], hasNext: false }
    throw new Error('unexpected GET')
  })
  await showLoadedHomeFinances()
  expect(screen.getByRole('link', { name: 'استفاده از اعتبار' })).toHaveAttribute('href', '/stores')
  expect(screen.getByRole('link', { name: 'بررسی و پرداخت قسط' })).toHaveAttribute('href', '/installments?contract=contract-1')
  expect(screen.getByText(/^قدیمی‌ترین قسط معوق/)).toBeInTheDocument()
  expect(screen.getByRole('link', { name: /RY-ORD-1/ })).toHaveAttribute('href', '/purchases/purchase-1')
  expect(screen.getByRole('link', { name: 'خرید اعتباری تأیید شد' })).toHaveAttribute('href', '/purchases/purchase-1')
  expect(screen.getByText('فروشگاه آزمایشی')).toBeVisible()
})

it('does not present an unavailable line as usable or suggest opening another line', async () => {
  vi.mocked(api.get).mockImplementation(async path => {
    if (path === `${me}/credit/products`) return []
    if (/\/credit\/(applications|facilities)\?/.test(path)) return { items: [] }
    if (path === `${me}/credit/summary`) return { creditLimitRial: '200000000', spendableRial: '0', utilizedAmountRial: '0', reservedAmountRial: '0' }
    if (path === `${me}/loans`) return []
    if (path === `${me}/purchases?page=1`) return { items: [] }
    if (path === `${me}/notifications`) return []
    if (path === `${me}/merchant-directory?page=1`) return { items: [], hasNext: false }
    throw new Error('unexpected GET')
  })
  await showLoadedHomeFinances()
  expect(screen.getByText(/در حال حاضر اعتبار قابل استفاده نیست/)).toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'استفاده از اعتبار' })).not.toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'درخواست اعتبار' })).not.toBeInTheDocument()
})

it('lets the customer focus an existing facility and restore the full list', async () => {
  const personal = { id: 'personal', facilityType: 'Individual', status: 'Active', expiresAtUtc: null,
    creditLimitRial: '200000001', spendableRial: '200000001', utilizedAmountRial: '0', reservedAmountRial: '0', blockedAmountRial: '0' }
  const corporate = { ...personal, id: 'corporate', facilityType: 'Corporate', status: 'Frozen', spendableRial: '0' }
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => {
    if (path === `${me}/credit/facilities?page=1&pageSize=20`) return { items: [personal, corporate], total: 2, pageSize: 20 }
    return get(path, signal)
  })
  const user = userEvent.setup()
  await act(async () => { show(<Account />, '/credit') })
  const select = await screen.findByRole('combobox', { name: 'نمایش خط اعتباری' })
  expect(screen.getByTestId('credit-facility-personal')).toBeVisible()
  await user.selectOptions(select, 'corporate')
  expect(screen.queryByTestId('credit-facility-personal')).not.toBeInTheDocument()
  expect(screen.getByText('با این خط اعتباری فعلاً نمی‌توانید خرید جدید انجام دهید.')).toBeVisible()
  await user.selectOptions(select, '')
  expect(screen.getByTestId('credit-facility-personal')).toBeVisible()
  expect(screen.getByTestId('credit-facility-corporate')).toBeVisible()
})

it('reviews consecutive installment amounts before sending one canonical repayment command', async () => {
  const loans = `${me}/loans`
  const repayments = `${loans}/contract/repayments`
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => {
    if (path === loans) return [{ id: 'contract', number: 'RY-LN-1', outstandingRial: '100000003', installments: [
      { id: 'first', number: 2, dueDate: '2026-11-25', remainingRial: '30000001', originalRial: '30000001', status: 'Overdue', checkout: false },
      { id: 'second', number: 3, dueDate: '2026-12-25', remainingRial: '30000002', originalRial: '30000002', status: 'Due', checkout: false },
      { id: 'third', number: 4, dueDate: '2027-01-25', remainingRial: '40000000', originalRial: '40000000', status: 'Scheduled', checkout: false },
    ] }]
    if (path === repayments) return []
    return get(path, signal)
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue({ id: 'payment', status: 'Pending' })
  const user = userEvent.setup()
  await act(async () => { show(<Installments />, '/installments') })
  const multiple = await screen.findByRole('button', { name: 'پرداخت چند قسط' })
  await waitFor(() => expect(multiple).toBeEnabled())
  await user.click(multiple)
  expect(screen.getByRole('heading', { name: 'بازبینی پرداخت آزمایشی' })).toBeVisible()
  expect(post).not.toHaveBeenCalled()
  await user.click(screen.getByRole('button', { name: 'تأیید مبلغ و پرداخت آزمایشی' }))
  expect(post).toHaveBeenCalledExactlyOnceWith(repayments, { amountRial: '60000003', mode: 'Multiple' }, expect.any(String))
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

it('honors a failed SMS resend cooldown and allows a fresh request afterward', async () => {
  vi.useFakeTimers()
  const post = vi.spyOn(api, 'post').mockResolvedValueOnce({ ...challenge(), codeLength: 8, mockDelivery: false })
    .mockRejectedValueOnce(new ApiError('http', 503, { title: 'provider detail', code: 'otp.unavailable' }, 10))
  render(<Login onLogin={vi.fn()} />)
  fill('mobile', profile.mobile)
  await act(async () => { fireEvent.click(byId('request-otp')) })
  expect(screen.getByText(/کد ۸ رقمی/)).toBeVisible()
  expect(screen.queryByText(/شناسه درخواست آزمایشی/)).not.toBeInTheDocument()
  await act(() => vi.advanceTimersByTimeAsync(60000))
  await act(async () => { fireEvent.click(byId('resend-otp')) })
  expect(screen.getByRole('alert')).toHaveTextContent('ارسال پیامک در حال حاضر امکان‌پذیر نیست.')
  expect(screen.queryByText('provider detail')).not.toBeInTheDocument()
  expect(byId('request-otp')).toBeDisabled()
  await act(() => vi.advanceTimersByTimeAsync(10000))
  expect(byId('request-otp')).toBeEnabled()
  expect(post).toHaveBeenCalledTimes(2)
})

it('does not request private profile data for an anonymous deep link', async () => {
  vi.mocked(api.get).mockResolvedValueOnce({ authenticated: false })
  show(<Account />, '/documents')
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
  show(<Account />, '/profile')
  expect(await screen.findByRole('link', { name: 'درباره برنامه' })).toHaveAttribute('href', '/info')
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
  show(<Account />, '/organizations/invitation')
  expect(await screen.findByRole('link', { name: 'پیگیری احراز هویت' })).toHaveAttribute('href', '/kyc')
  expect(await screen.findByText('عضویت یا دعوت‌نامه در دسترس نیست')).toBeVisible()
  expect(screen.queryByTestId('organization-confirm')).not.toBeInTheDocument()
  expect(screen.queryByTestId('organization-dispute')).not.toBeInTheDocument()
})

it.each(['logout', 'logout-all', 'expired'])('removes private account data after %s', async mode => {
  const post = vi.spyOn(api, 'post').mockResolvedValue(undefined)
  const cache = show(<Account />, '/profile')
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
  show(<Account />)
  const banner = await screen.findByTestId('home-kyc-banner')
  expect(banner).toHaveAttribute('href', '/profile')
  expect(screen.getByRole('progressbar')).toHaveAttribute('value', '20')
  expect(screen.getByText('۰۹۱۰••••۰۰۰')).toBeVisible()
  expect(screen.queryByText(profile.mobile)).not.toBeInTheDocument()
  await userEvent.click(banner)
  expect(await screen.findByTestId('next-action')).toHaveAttribute('href', '/profile/edit')
})

it('shows the financial overview without an approved identity banner', async () => {
  const get = vi.mocked(api.get).getMockImplementation()!
  const eligible = { productId: 'product', productVersionId: 'individual', displayName: 'طرح فروشگاهی', applicationType: 'Individual', eligible: true, reasonCodes: [], installmentCount: 4, minimumCreditLimitRial: '1001', maximumCreditLimitRial: '9001', maximumEligibleAmountRial: '5001' }
  vi.mocked(api.get).mockImplementation(async (path, signal) => {
    if (path === me) return { ...profile, status: 'Active', kycStatus: 'Approved', onboarding: { ...profile.onboarding, nextAction: 'Completed', percentage: 100 } }
    if (path === `${me}/credit/summary`) return { creditLimitRial: '1001', spendableRial: '1001', utilizedAmountRial: '0', reservedAmountRial: '0' }
    if (path === `${me}/loans` || path === `${me}/notifications`) return []
    if (path === `${me}/credit/products`) return [eligible, { ...eligible, eligible: false, productVersionId: 'blocked' }, { ...eligible, maximumEligibleAmountRial: null, productVersionId: 'no-amount' }]
    if (path === `${me}/credit/applications?page=1&pageSize=20`) return { items: [] }
    if (path === `${me}/credit/facilities?page=1&pageSize=20`) return { items: [{ id: 'restricted', facilityType: 'Corporate', status: 'Frozen', creditLimitRial: '1001', spendableRial: '0', utilizedAmountRial: '0' }] }
    if (path === `${me}/purchases?page=1`) return { items: [], hasNext: false }
    if (path === `${me}/merchant-directory?page=1`) return { items: [{ id: 'm', displayName: 'پذیرنده آزمایشی' }], hasNext: false }
    return get(path, signal)
  })
  show(<Account />)
  expect(await screen.findByRole('region', { name: 'خلاصه مالی' })).toBeVisible()
  expect(screen.queryByTestId('home-kyc-banner')).not.toBeInTheDocument()
  const restricted = await screen.findByTestId('credit-facility-restricted')
  expect(restricted).toHaveAttribute('data-status', 'Frozen')
  expect(restricted.querySelector('a')).toHaveAttribute('href', '/credit/facilities/restricted')
  expect(await screen.findByRole('heading', { name: 'اعتبار شما' })).toBeVisible()
  expect(screen.queryByRole('progressbar')).not.toBeInTheDocument()
  expect(screen.queryByRole('list', { name: 'مراحل احراز هویت' })).not.toBeInTheDocument()
  expect(screen.queryByTestId('next-action')).not.toBeInTheDocument()
  expect(api.get).toHaveBeenCalledWith(`${me}/credit/summary`, expect.anything())
  expect(await screen.findByTestId('home-credit-offer-individual')).toHaveAttribute('href', '/credit/products/individual')
  expect(screen.queryByTestId('home-credit-offer-blocked')).not.toBeInTheDocument()
  expect(screen.queryByTestId('home-credit-offer-no-amount')).not.toBeInTheDocument()
  expect(await screen.findByText('پذیرنده آزمایشی')).toBeVisible()
  await waitFor(() => {
    expect(screen.queryByRole('heading', { name: 'خریدهای اخیر' })).not.toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'اقساط پیش رو و معوق' })).not.toBeInTheDocument()
    expect(screen.queryByText(/مانده اصل بدهی/)).not.toBeInTheDocument()
  })
  const services = screen.getByRole('region', { name: 'خدمات سریع' })
  expect(Array.from(services.querySelectorAll('a'), link => link.getAttribute('href'))).toEqual(['/purchases', '/notifications'])
})

it.each([
  ['CompleteProfile', 'تکمیل اطلاعات فردی', '/profile/edit'],
  ['StartKyc', 'شروع احراز هویت', '/kyc'],
  ['UploadDocuments', 'بارگذاری مدارک', '/documents'],
  ['Submit', 'ارسال درخواست احراز هویت', '/documents'],
  ['WaitForReview', 'پیگیری درخواست', '/kyc'],
  ['Revise', 'مشاهده نتیجه و اصلاح درخواست', '/kyc'],
] as const)('keeps the %s next action and does not fetch approved-only home data', async (nextAction, label, href) => {
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => path === me
    ? { ...profile, onboarding: { ...profile.onboarding, nextAction } }
    : get(path, signal))
  show(<Account />)
  const banner = await screen.findByTestId('home-kyc-banner')
  expect(banner).toHaveAttribute('href', '/profile')
  expect(banner).toHaveTextContent(label)
  expect(screen.getByRole('progressbar')).toHaveAttribute('value', '20')
  await userEvent.click(banner)
  const action = await screen.findByTestId('next-action')
  expect(action).toHaveTextContent(label)
  expect(action).toHaveAttribute('href', href)
  expect(screen.queryByRole('region', { name: 'خلاصه مالی' })).not.toBeInTheDocument()
  const requested = vi.mocked(api.get).mock.calls.map(([path]) => path)
  for (const path of [`${me}/credit/summary`, `${me}/credit/products`, `${me}/loans`, `${me}/purchases?page=1`, `${me}/notifications`, `${me}/merchant-directory?page=1`]) {
    expect(requested).not.toContain(path)
  }
})

it('filters credit plans and saves their exact policy-aware maximum before explicit submission', async () => {
  const root = `${me}/credit`
  const id = '11111111-1111-1111-1111-111111111111'
  const offer = { productId: 'product', productVersionId: 'personal', displayName: 'طرح شخصی', applicationType: 'Individual', eligible: true, reasonCodes: [], installmentCount: 4, initialPaymentBasisPoints: 0, minimumCreditLimitRial: '9007199254740993', maximumCreditLimitRial: '9007199254741003', maximumEligibleAmountRial: '9007199254740995' }
  const blocked = { ...offer, productVersionId: 'blocked', displayName: 'طرح غیرمجاز', eligible: false, reasonCodes: ['VERIFIED_KYC_REQUIRED'] }
  const corporate = { ...offer, productVersionId: 'corporate', displayName: 'طرح سازمانی', applicationType: 'Corporate', organizationId: 'org', organizationName: 'سازمان نمونه', employeeMembershipId: 'member', organizationProgramId: 'program' }
  const draft = { ...offer, id, applicationNumber: 'RY-APPLICATION', status: 'Draft', submittedAtUtc: null, requestedAmountRial: offer.maximumEligibleAmountRial, requiresMaximumEligibleAmount: true, approvedAmountRial: null, customerVisibleMessage: null, version: 3 }
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => {
    if (path === `${root}/products`) return [offer, blocked, corporate]
    if (path === `${root}/applications/${id}/offer`) return offer
    if (path === `${root}/applications/${id}`) return draft
    return get(path, signal)
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue(draft)
  const user = userEvent.setup()
  show(<Account />, '/credit/products')
  expect(await screen.findByTestId('credit-product-blocked')).toBeDisabled()
  expect(screen.getByText('احراز هویت باید تأیید شود.')).toBeVisible()
  expect(screen.queryByTestId('credit-product-corporate')).not.toBeInTheDocument()
  await user.selectOptions(screen.getByRole('combobox', { name: 'انتخاب نوع اعتبار' }), 'Corporate')
  expect(screen.getByTestId('credit-product-corporate')).toHaveAttribute('href', '/credit/products/corporate~org~member~program')
  await user.selectOptions(screen.getByRole('combobox', { name: 'انتخاب سازمان' }), 'org')
  expect(screen.getByTestId('credit-product-corporate')).toBeVisible()
  await user.selectOptions(screen.getByRole('combobox', { name: 'انتخاب نوع اعتبار' }), 'Individual')
  await user.click(screen.getByTestId('credit-product-personal'))
  expect(await screen.findByTestId('credit-amount')).toHaveAttribute('data-rial', offer.maximumEligibleAmountRial)
  expect(screen.getByRole('heading', { name: offer.displayName })).toHaveFocus()
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
  expect(screen.queryByTestId('credit-submit')).not.toBeInTheDocument()
  expect(post).not.toHaveBeenCalled()
  await user.click(screen.getByTestId('credit-save-draft'))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(`${root}/applications`, expect.objectContaining({ productId: 'product', productVersionId: 'personal', applicationType: 'Individual', requestedAmountRial: offer.maximumEligibleAmountRial, requireMaximumEligibleAmount: true })))
  expect(await screen.findByTestId('credit-submit')).toBeDisabled()
  expect(post).toHaveBeenCalledTimes(1)
  await user.click(screen.getByTestId('credit-accept-terms'))
  expect(screen.getByTestId('credit-submit')).toBeEnabled()
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
  await user.click(screen.getByTestId('credit-submit'))
  await waitFor(() => expect(post).toHaveBeenCalledWith(`${root}/applications/${id}/submit`, { version: 3, acceptTerms: true, requireCurrentEligibility: true }))
})

it.each([false, true])('blocks a direct offer without a policy quote (catalog eligible: %s)', async eligible => {
  const offer = { productId: 'product', productVersionId: 'blocked', displayName: 'طرح غیرمجاز', applicationType: 'Individual', eligible, reasonCodes: [], installmentCount: 4, initialPaymentBasisPoints: 0, minimumCreditLimitRial: '1', maximumCreditLimitRial: '999999999', maximumEligibleAmountRial: null }
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => path === `${me}/credit/products` ? [offer] : get(path, signal))
  const post = vi.spyOn(api, 'post')
  show(<Account />, '/credit/products/blocked')
  expect(await screen.findByText('در حال حاضر امکان درخواست اعتبار برای این طرح وجود ندارد.')).toBeVisible()
  expect(screen.queryByTestId('credit-amount')).not.toBeInTheDocument()
  expect(screen.queryByTestId('credit-save-draft')).not.toBeInTheDocument()
  expect(post).not.toHaveBeenCalled()
})

it('requires a draft to update to the current maximum and obtain fresh consent', async () => {
  const root = `${me}/credit`
  const id = '11111111-1111-1111-1111-111111111111'
  const offer = { productId: 'product', productVersionId: 'personal', displayName: 'طرح شخصی', applicationType: 'Individual', eligible: true, reasonCodes: [], installmentCount: 4, initialPaymentBasisPoints: 0, minimumCreditLimitRial: '1', maximumCreditLimitRial: '9007199254741003', maximumEligibleAmountRial: '9007199254740995' }
  let draft = { ...offer, id, applicationNumber: 'RY-DRAFT', status: 'Draft', submittedAtUtc: null, requestedAmountRial: '9007199254741003', requiresMaximumEligibleAmount: true, approvedAmountRial: null, customerVisibleMessage: null, version: 3 }
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => {
    if (path === `${root}/applications/${id}/offer`) return offer
    if (path === `${root}/applications/${id}`) return draft
    return get(path, signal)
  })
  const put = vi.spyOn(api, 'put').mockImplementation(async <T,>() => {
    draft = { ...draft, requestedAmountRial: offer.maximumEligibleAmountRial, version: 4 }
    return draft as T
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue(draft)
  const user = userEvent.setup()
  show(<Account />, `/credit/applications/${id}`)
  expect(await screen.findByTestId('credit-submit')).toBeDisabled()
  expect(screen.getByTestId('credit-accept-terms')).toBeDisabled()
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
  await user.click(screen.getByTestId('credit-update-draft'))
  await waitFor(() => expect(screen.getByTestId('credit-accept-terms')).toBeEnabled())
  expect(put).toHaveBeenCalledExactlyOnceWith(`${root}/applications/${id}`, expect.objectContaining({ version: 3, requestedAmountRial: offer.maximumEligibleAmountRial, requireMaximumEligibleAmount: true }))
  expect(screen.getByTestId('credit-submit')).toBeDisabled()
  expect(post).not.toHaveBeenCalled()
  await user.click(screen.getByTestId('credit-accept-terms'))
  await user.click(screen.getByTestId('credit-submit'))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(`${root}/applications/${id}/submit`, { version: 4, acceptTerms: true, requireCurrentEligibility: true }))
})

it.each(['Draft', 'InformationRequested'])('allows a legacy %s application below the maximum to submit the saved amount', async status => {
  const root = `${me}/credit`
  const id = '11111111-1111-1111-1111-111111111111'
  const application = { id, applicationNumber: 'RY-RETURNED', applicationType: 'Individual', status, requestedAmountRial: '100000007', requiresMaximumEligibleAmount: false, approvedAmountRial: null, version: 4, productVersionId: 'original', customerVisibleMessage: 'اطلاعات پروفایل را بررسی کنید.' }
  const get = vi.mocked(api.get).getMockImplementation()!
  vi.mocked(api.get).mockImplementation(async (path, signal) => {
    if (path === `${root}/applications/${id}`) return application
    if (path === `${root}/applications/${id}/offer`) return { displayName: 'طرح اصلی', eligible: true, installmentCount: 4, initialPaymentBasisPoints: 0, minimumCreditLimitRial: '100000000', maximumEligibleAmountRial: '200000007' }
    return get(path, signal)
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue(application)
  const user = userEvent.setup()
  show(<Account />, `/credit/applications/${id}`)
  expect(await screen.findByText(application.customerVisibleMessage)).toBeVisible()
  expect(screen.queryByRole('textbox', { name: 'اصلاح مبلغ درخواستی (ریال)' })).not.toBeInTheDocument()
  expect(screen.queryByTestId('credit-update-draft')).not.toBeInTheDocument()
  expect(await screen.findByTestId('credit-submit')).toBeDisabled()
  await user.click(await screen.findByTestId('credit-accept-terms'))
  await user.click(screen.getByTestId('credit-submit'))
  await waitFor(() => expect(post).toHaveBeenCalledExactlyOnceWith(`${root}/applications/${id}/submit`, { version: 4, acceptTerms: true, requireCurrentEligibility: true }))
})

it('starts with an empty private cache on account change', async () => {
  const cache = show(<Account />)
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
  expect(await screen.findByText(/اتصال اینترنت/)).toBeVisible()
  expect(upload).toHaveBeenCalledTimes(1)
  expect(byId('submit-kyc')).toBeDisabled()
  fireEvent.click(byId('upload-NationalCardFront'))
  await waitFor(() => expect(revoke).toHaveBeenCalledWith('blob:local'))
  expect(upload).toHaveBeenCalledTimes(2)
  expect(upload.mock.calls[1]?.[1].get('documentType')).toBe('NationalCardFront')
})
