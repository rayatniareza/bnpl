// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { beforeEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import { formatToman } from '@ry/localization'
import { Payment } from './Payment'

const client = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('@ry/api-client', async (original) => ({
  ...(await original<typeof import('@ry/api-client')>()),
  createSessionClient: () => client,
}))

beforeEach(() => {
  client.get.mockReset()
  client.post.mockReset()
})

it('sends the complete mobile number and limits the OTP field to six digits', async () => {
  client.get.mockResolvedValue({ authenticated: false })
  client.post.mockResolvedValueOnce({ challengeId: 'synthetic-challenge' })
  const cache = new QueryClient()
  const page = render(<QueryClientProvider client={cache}><Payment token={'A'.repeat(64)} /></QueryClientProvider>)
  try {
    const user = userEvent.setup()
    const mobile = await screen.findByLabelText('شماره موبایل')
    await user.type(mobile, '09123456789')
    expect(mobile).toHaveValue('09123456789')
    await user.click(screen.getByRole('button', { name: 'دریافت کد تأیید' }))
    const code = await screen.findByLabelText('کد تأیید')
    expect(client.post).toHaveBeenLastCalledWith('/api/v1/auth/customer/otp/request', { mobile: '+989123456789' })
    await user.type(code, '1234567')
    expect(code).toHaveValue('123456')
  } finally { page.unmount(); cache.clear() }
})

it('previews exact credit and blocks a second payment when the response is lost', async () => {
  client.get.mockResolvedValue({ authenticated: true })
  const view = { merchantName: 'پذیرنده آزمایشی', number: 'RY-ORD-1', grossRial: '120000000', status: 'AwaitingCustomer', initialRial: null, principalRial: null, options: [
    { facilityId: 'line', productVersionId: 'version', productName: 'اعتبار شخصی', availableRial: '200000001', initialRial: '30000000', principalRial: '90000000', futureRial: ['30000000', '30000000', '30000000'], dueDates: ['2027-01-20', '2027-02-19', '2027-03-21'] },
  ] }
  const reserved = { ...view, status: 'AwaitingInitialPayment', options: [], initialRial: '30000000', principalRial: '90000000' }
  let accepted = false
  client.post.mockImplementation(async (_path, input: { action?: string }) => {
    if (input.action === 'accept') { accepted = true; return reserved }
    if (input.action === 'pay') throw new ApiError('network')
    return accepted ? reserved : view
  })
  const cache = new QueryClient()
  const page = render(<QueryClientProvider client={cache}><Payment token={'A'.repeat(64)} /></QueryClientProvider>)
  try {
    fireEvent.click(await screen.findByRole('radio', { name: /اعتبار شخصی/ }))
    const preview = screen.getByRole('region', { name: 'برنامه پرداخت' })
    expect(within(preview).getByText(formatToman({ amountRial: '110000001', currency: 'IRR' }))).toBeVisible()
    expect(within(preview).getAllByRole('listitem')).toHaveLength(3)
    const accept = screen.getByRole('button', { name: 'تأیید و رزرو اعتبار' })
    expect(accept).toBeDisabled()
    fireEvent.click(screen.getByRole('checkbox'))
    fireEvent.click(accept)
    const pay = await screen.findByRole('button', { name: 'پرداخت آزمایشی' })
    fireEvent.click(pay)
    expect(await screen.findByText(/پاسخ پرداخت دریافت نشد/)).toBeVisible()
    expect(pay).toBeDisabled()
    expect(screen.getByRole('button', { name: 'بررسی وضعیت پرداخت' })).toBeEnabled()
    expect(client.post.mock.calls.filter(([, input]) => input.action === 'pay')).toHaveLength(1)
  } finally { page.unmount(); cache.clear() }
})
