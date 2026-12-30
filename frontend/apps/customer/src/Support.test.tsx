// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router'
import { ApiError } from '@ry/api-client'
import { afterEach, expect, it, vi } from 'vitest'
import { api, me } from './api'
import { SupportCenter } from './Support'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

const root = '/profile/support'
const base = `${me}/support`
const conversations = `${base}/conversations`
const summary = {
  id: '9547735e-b80c-42d2-ac6c-73ae9fa9828b', title: 'پیگیری خرید', reference: 'TKT-00000001',
  updatedAt: '2026-12-27T06:00:00Z', status: 'awaiting_you', canReply: true,
}
const detail = `${conversations}/${summary.id}`
const threadPath = `${detail}/messages`
const entry = { id: 'm1', sender: 'Support', body: 'پاسخ جدید', createdAt: summary.updatedAt }
const composerLabel = 'پیام شما'
const sendLabel = 'ارسال پیام'

function show(path = root) {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<MemoryRouter initialEntries={[path]}><QueryClientProvider client={cache}>
    <Routes>
      <Route path={root} element={<SupportCenter />} />
      <Route path={`${root}/new`} element={<SupportCenter />} />
      <Route path={`${root}/:id`} element={<SupportCenter />} />
    </Routes>
  </QueryClientProvider></MemoryRouter>)
}

it('pages the conversation list with customer-safe links and no unread or attachment actions', async () => {
  const later = { ...summary, id: 'a2762134-7c5e-4318-8ee8-ab2e164a2dcd', title: 'گفت‌وگوی پیشین', status: 'ended' }
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${conversations}?page=1&pageSize=20`) {
      return { items: [{ ...summary, preview: 'یک پیام عمومی', internalNotes: 'محرمانه' }], page: 1, hasMore: true }
    }
    if (path === `${conversations}?page=2&pageSize=20`) return { items: [later], page: 2, hasMore: false }
    throw new Error(`unexpected GET ${path}`)
  })
  show()
  expect(await screen.findByText('منتظر پاسخ شما')).toBeVisible()
  expect(screen.getByRole('link', { name: /پیگیری خرید/ })).toHaveAttribute('href', `${root}/${summary.id}`)
  expect(screen.getByRole('link', { name: 'گفت‌وگوی جدید' })).toHaveAttribute('href', `${root}/new`)
  expect(screen.getByText(summary.reference)).toHaveAttribute('dir', 'ltr')
  expect(screen.getByText('یک پیام عمومی')).toBeVisible()
  expect(screen.queryByText(/محرمانه|خوانده نشده|پیوست/)).not.toBeInTheDocument()
  await userEvent.click(screen.getByRole('button', { name: 'نمایش گفت‌وگوهای بیشتر' }))
  expect(await screen.findByText(later.title)).toBeVisible()
  expect(get).toHaveBeenLastCalledWith(`${conversations}?page=2&pageSize=20`, expect.any(AbortSignal))
})

it('retains the exact create payload and UUID across a timeout and navigates only on an acknowledged result', async () => {
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === `${base}/categories`) return [{ code: 'purchase', label: 'خرید' }]
    if (path === detail) return summary
    if (path === `${threadPath}?pageSize=20`) return { items: [], hasMore: false }
    throw new Error(`unexpected GET ${path}`)
  })
  const post = vi.spyOn(api, 'post').mockRejectedValueOnce(new ApiError('timeout')).mockResolvedValueOnce(summary)
  const user = userEvent.setup()
  show(`${root}/new`)
  const textbox = screen.getByRole('textbox', { name: composerLabel })
  expect(screen.getByRole('button', { name: sendLabel })).toBeDisabled()
  await user.click(await screen.findByRole('button', { name: 'خرید' }))
  await user.type(textbox, '  وضعیت خرید چیست؟  ')
  await user.click(screen.getByRole('button', { name: sendLabel }))
  const retry = await screen.findByRole('button', { name: 'تلاش دوباره برای ارسال' })
  expect(textbox).toHaveValue('  وضعیت خرید چیست؟  ')
  expect(textbox).toHaveAttribute('readonly')
  expect(screen.queryByText(summary.reference)).not.toBeInTheDocument()
  expect(post).toHaveBeenCalledTimes(1)
  await user.click(retry)
  const operationKey = post.mock.calls[0]?.[2]
  expect(operationKey).toMatch(/^[a-f0-9-]{36}$/)
  for (const n of [1, 2]) expect(post).toHaveBeenNthCalledWith(n, conversations,
    { body: 'وضعیت خرید چیست؟', categoryCode: 'purchase' }, operationKey, expect.any(AbortSignal))
  expect(await screen.findByText(summary.reference)).toBeVisible()
})

it('can create without categories when the suggestions read fails', async () => {
  vi.spyOn(api, 'get').mockRejectedValue(new ApiError('network'))
  const post = vi.spyOn(api, 'post').mockRejectedValue(new ApiError('http', 400))
  show(`${root}/new`)
  const user = userEvent.setup()
  expect(await screen.findByText(/بدون انتخاب موضوع/)).toBeVisible()
  const textbox = screen.getByRole('textbox', { name: composerLabel })
  await user.type(textbox, 'درخواست راهنمایی')
  await user.click(screen.getByRole('button', { name: sendLabel }))
  expect(await screen.findByRole('alert')).toBeVisible()
  expect(textbox).toHaveValue('درخواست راهنمایی')
  expect(textbox).not.toHaveAttribute('readonly')
  expect(post).toHaveBeenCalledExactlyOnceWith(conversations, { body: 'درخواست راهنمایی' }, expect.any(String), expect.any(AbortSignal))
})

it('prepends opaque-cursor history in server order and remains read-only when ended', async () => {
  const cursor = 'opaque+/=='
  const get = vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === detail) return { ...summary, status: 'ended' }
    if (path === `${threadPath}?pageSize=20`) return { items: [entry], hasMore: true, nextCursor: cursor }
    if (path === `${threadPath}?pageSize=20&before=${encodeURIComponent(cursor)}`) {
      return { items: [{ ...entry, id: 'm0', sender: 'Customer', body: 'پیام قدیمی' }], hasMore: false }
    }
    throw new Error(`unexpected GET ${path}`)
  })
  show(`${root}/${summary.id}`)
  const history = await screen.findByRole('region', { name: 'پیام‌های گفت‌وگو' })
  expect(await within(history).findByText(entry.body)).toBeVisible()
  expect(screen.getByText('این گفت‌وگو پایان یافته است.')).toBeVisible()
  expect(screen.queryByRole('textbox', { name: composerLabel })).not.toBeInTheDocument()
  await userEvent.click(within(history).getByRole('button', { name: 'نمایش پیام‌های قدیمی‌تر' }))
  expect(await within(history).findByText('پیام قدیمی')).toBeVisible()
  expect(within(history).getAllByRole('listitem').flatMap(item => Array.from(item.querySelectorAll('p'), body => body.textContent)))
    .toEqual(['پیام قدیمی', entry.body])
  expect(get).toHaveBeenLastCalledWith(`${threadPath}?pageSize=20&before=${encodeURIComponent(cursor)}`, expect.any(AbortSignal))
})

it.each([403, 404])('shows the same safe unavailable state for %d', async status => {
  vi.spyOn(api, 'get').mockRejectedValue(new ApiError('http', status, { title: 'internal details' }))
  show(`${root}/${summary.id}`)
  expect(await screen.findByText('این گفت‌وگو در دسترس نیست.')).toBeVisible()
  expect(screen.queryByText('internal details')).not.toBeInTheDocument()
  expect(screen.queryByRole('textbox', { name: composerLabel })).not.toBeInTheDocument()
})

it('refreshes after a conflict, preserves the draft, and shows persisted data after a confirmed reply', async () => {
  let entries = [entry]
  let detailReads = 0
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === detail) { detailReads++; return summary }
    return { items: entries, hasMore: false }
  })
  const reply = { ...entry, id: 'm2', sender: 'Customer', body: 'پاسخ آزمایشی' }
  const post = vi.spyOn(api, 'post').mockRejectedValueOnce(new ApiError('http', 409)).mockImplementationOnce(async () => {
    entries = [entry, reply]
    return reply
  })
  show(`${root}/${summary.id}`)
  const textbox = await screen.findByRole('textbox', { name: composerLabel })
  const send = screen.getByRole('button', { name: sendLabel })
  const user = userEvent.setup()
  await user.type(textbox, reply.body)
  await waitFor(() => expect(send).toBeEnabled())
  await user.click(send)
  expect(await screen.findByText(/وضعیت تغییر کرده است/)).toBeVisible()
  expect(detailReads).toBeGreaterThan(1)
  expect(textbox).toHaveValue(reply.body)
  expect(screen.queryByText(reply.body, { selector: 'p' })).not.toBeInTheDocument()
  await waitFor(() => expect(send).toBeEnabled())
  await user.click(send)
  expect(await screen.findByText(reply.body, { selector: 'p' })).toBeVisible()
  expect(textbox).toHaveValue('')
  expect(post.mock.calls[0]?.[2]).not.toBe(post.mock.calls[1]?.[2])
})

it('aborts on route departure and ignores a late create receipt', async () => {
  vi.spyOn(api, 'get').mockImplementation(async path => path === `${base}/categories` ? [] : { items: [], hasMore: false })
  let resolve!: (value: typeof summary) => void
  const post = vi.spyOn(api, 'post').mockImplementation(() => new Promise(next => { resolve = next }))
  show(`${root}/new`)
  const user = userEvent.setup()
  await user.type(screen.getByRole('textbox', { name: composerLabel }), 'پیش‌نویس این نشست')
  await user.click(screen.getByRole('button', { name: sendLabel }))
  const signal = post.mock.calls[0]?.[3]
  expect(signal?.aborted).toBe(false)
  await user.click(screen.getByRole('link', { name: 'بازگشت به پشتیبانی' }))
  expect(signal?.aborted).toBe(true)
  await act(async () => resolve(summary))
  expect(screen.getByRole('heading', { name: 'پشتیبانی' })).toBeVisible()
  await user.click(screen.getByRole('link', { name: 'گفت‌وگوی جدید' }))
  expect(screen.getByRole('textbox', { name: composerLabel })).toHaveValue('')
})
