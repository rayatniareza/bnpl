// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import { api, Staff, type Session } from '../common'
import { TicketDetail } from './TicketDetail'
import { supportBase, type Ticket } from './shared'

const id = '11111111-2222-4333-8444-555555555555'
const actor = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee'
const other = 'bbbbbbbb-cccc-4ddd-8eee-ffffffffffff'
const customer = '99999999-8888-4777-8666-555555555555'
const path = `${supportBase}/tickets/${id}`
const now = '2026-12-29T10:00:00Z'
const ticket: Ticket = { id, customerId: customer, reference: 'TKT-00000001', subject: 'درخواست نمونه',
  categoryCode: 'technical', priority: 'Normal', status: 'New', assigneeId: null,
  createdAt: now, updatedAt: now, version: 1, source: 'Backoffice' }
const page = { items: [], page: 1, pageSize: 20, hasMore: false }
const receipt = { id, reference: ticket.reference, version: 2 }

afterEach(() => { cleanup(); vi.restoreAllMocks() })

function show(grants: string[]) {
  const client = new QueryClient()
  function tree(sessionId: string, operator = actor) {
    const staff: Session = { id: operator, username: 'operator', sessionId,
      permissions: ['read', ...grants].map((grant) => `crm.tickets.${grant}`), roles: [],
      expiresAt: now, mustChangePassword: false }
    return <QueryClientProvider client={client}><Staff.Provider value={staff}>
      <MemoryRouter initialEntries={[`/crm/tickets/${id}`]}><Routes>
        <Route path="/crm/tickets/:id" element={<TicketDetail />} />
      </Routes></MemoryRouter>
    </Staff.Provider></QueryClientProvider>
  }
  const view = render(tree('initial'))
  return { switchSession: () => view.rerender(tree('next', other)) }
}

function field(name: string) { return screen.getByLabelText(name, { exact: true }) }
function change(name: string, value: string) { fireEvent.change(field(name), { target: { value } }) }
function button(name: string) { return screen.getByRole('button', { name }) }
const replyButton = 'ارسال پاسخ عمومی'

it('allows note writing without reading notes, history, assignment options, or owner records', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async (url) => url === path ? ticket : page)
  const post = vi.spyOn(api, 'post').mockResolvedValue(receipt)
  show(['internal_write'])
  await screen.findByRole('heading', { name: ticket.subject })
  expect(screen.queryByLabelText('پاسخ عمومی')).not.toBeInTheDocument()
  expect(screen.queryByRole('region', { name: 'تاریخچه' })).not.toBeInTheDocument()
  expect(screen.queryByRole('link', { name: customer })).not.toBeInTheDocument()
  change('یادداشت داخلی', 'یادداشت محرمانه')
  fireEvent.click(button('ثبت یادداشت داخلی'))
  await waitFor(() => expect(field('یادداشت داخلی')).toHaveValue(''))
  expect(post.mock.calls[0]?.slice(0, 3)).toEqual([`${path}/internal-notes`, { body: 'یادداشت محرمانه', version: 1 }, expect.any(String)])
  expect(get.mock.calls.every(([url]) => url === path || url.startsWith(`${path}/messages?`))).toBe(true)
})

it('keeps internal messages out of the public thread and separates drafts on a version conflict', async () => {
  let version = 1
  vi.spyOn(api, 'get').mockImplementation(async (url) => {
    if (url === path) return { ...ticket, version }
    if (url.startsWith(`${path}/internal-notes?`)) return { ...page, items: [{ id: 'secret', body: 'متن فقط داخلی', createdAt: now, authorKind: 'Operator' }] }
    return page
  })
  const post = vi.spyOn(api, 'post').mockImplementationOnce(async () => {
    version = 2
    throw new ApiError('http', 409, { title: 'conflict', code: 'crm.ticket_version_conflict' })
  }).mockResolvedValue(receipt)
  show(['internal_read', 'internal_write', 'reply'])
  const notes = await screen.findByRole('region', { name: 'یادداشت‌های داخلی' })
  const conversation = screen.getByRole('region', { name: 'گفت‌وگوی عمومی' })
  expect(await within(notes).findByText('متن فقط داخلی')).toBeVisible()
  expect(within(conversation).queryByText('متن فقط داخلی')).not.toBeInTheDocument()
  change('پاسخ عمومی', 'پاسخ آماده')
  change('یادداشت داخلی', 'پیش‌نویس داخلی')
  fireEvent.click(button(replyButton))
  await screen.findByRole('alert')
  await waitFor(() => expect(button(replyButton)).toBeEnabled())
  expect(field('پاسخ عمومی')).toHaveValue('پاسخ آماده')
  expect(field('یادداشت داخلی')).toHaveValue('پیش‌نویس داخلی')
  expect(post).toHaveBeenCalledTimes(1)
  fireEvent.click(button(replyButton))
  await waitFor(() => expect(field('پاسخ عمومی')).toHaveValue(''))
  expect(field('یادداشت داخلی')).toHaveValue('پیش‌نویس داخلی')
  expect(post.mock.calls[1]?.slice(0, 2)).toEqual([`${path}/messages`, { body: 'پاسخ آماده', version: 2 }])
  expect(post.mock.calls[1]?.[2]).not.toBe(post.mock.calls[0]?.[2])
})

it('replays an uncertain command only by explicit action using the original version and key', async () => {
  vi.spyOn(api, 'get').mockImplementation(async (url) => url === path ? ticket : page)
  const post = vi.spyOn(api, 'post').mockRejectedValueOnce(new ApiError('network')).mockResolvedValue(receipt)
  show(['reply', 'assign_self'])
  await screen.findByLabelText('پاسخ عمومی')
  change('پاسخ عمومی', 'پاسخ آماده')
  fireEvent.click(button(replyButton))
  const retry = await screen.findByRole('button', { name: 'ارسال دوباره همان درخواست' })
  expect(field('پاسخ عمومی')).toBeDisabled()
  expect(button('برداشتن تیکت')).toBeDisabled()
  expect(post).toHaveBeenCalledTimes(1)
  fireEvent.click(retry)
  await waitFor(() => expect(field('پاسخ عمومی')).toHaveValue(''))
  expect(post.mock.calls[1]?.slice(0, 3)).toEqual(post.mock.calls[0]?.slice(0, 3))
})

it('resets drafts on a session change and ignores a late completion from the previous session', async () => {
  vi.spyOn(api, 'get').mockImplementation(async (url) => url === path ? ticket : page)
  let finish!: (value: typeof receipt) => void
  vi.spyOn(api, 'post').mockImplementation(() => new Promise((resolve) => { finish = resolve }))
  const { switchSession } = show(['reply', 'internal_write'])
  await screen.findByLabelText('پاسخ عمومی')
  change('پاسخ عمومی', 'پیش‌نویس نشست اول')
  change('یادداشت داخلی', 'یادداشت نشست اول')
  fireEvent.click(button(replyButton))
  switchSession()
  expect(await screen.findByLabelText('پاسخ عمومی')).toHaveValue('')
  expect(field('یادداشت داخلی')).toHaveValue('')
  change('پاسخ عمومی', 'پیش‌نویس نشست دوم')
  await act(async () => finish(receipt))
  expect(field('پاسخ عمومی')).toHaveValue('پیش‌نویس نشست دوم')
  expect(screen.queryByText('تغییر ثبت شد.')).not.toBeInTheDocument()
})

it('uses only scoped assignee options and sends a priority-only classification with PUT', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async (url) => {
    if (url === path) return { ...ticket, status: 'InProgress', assigneeId: actor }
    if (url === `${path}/assignee-options`) return [{ id: other, label: 'کارشناس نمونه' }]
    return page
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue(receipt)
  const put = vi.spyOn(api, 'put').mockResolvedValue(receipt)
  show(['assign', 'priority'])
  expect(await screen.findByRole('option', { name: 'کارشناس نمونه' }, { timeout: 5000 })).toBeVisible()
  expect(screen.queryByRole('button', { name: 'لغو واگذاری' })).not.toBeInTheDocument()
  expect(screen.queryByLabelText('دسته‌بندی')).not.toBeInTheDocument()
  change('مسئول رسیدگی', other)
  change('دلیل واگذاری', 'ارجاع تخصصی')
  fireEvent.click(button('واگذاری'))
  await waitFor(() => expect(field('دلیل واگذاری')).toHaveValue(''))
  expect(post.mock.calls[0]?.slice(0, 2)).toEqual([`${path}/assignment`, { operation: 'assign', assigneeId: other, reason: 'ارجاع تخصصی', version: 1 }])
  await waitFor(() => expect(field('اولویت')).toBeEnabled())
  change('اولویت', 'High')
  fireEvent.click(button('ذخیره طبقه‌بندی'))
  await waitFor(() => expect(put.mock.calls[0]?.slice(0, 2)).toEqual([`${path}/classification`, { priority: 'High', version: 1 }]))
  expect(get.mock.calls.some(([url]) => url === `${supportBase}/categories`)).toBe(false)
})

it('pages history and switches filters without carrying an old page to classification', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async (url) => {
    if (url === path) return ticket
    if (url.includes('kind=classification')) return { ...page, items: [{ kind: 'classification', version: 4, actorId: actor, createdAt: now,
      fromCategoryCode: 'identity', toCategoryCode: 'technical', fromPriority: 'Normal', toPriority: 'High' }] }
    return { ...page, hasMore: url.includes('kind=status') && url.includes('page=1&') }
  })
  show(['history'])
  fireEvent.click(await screen.findByRole('button', { name: 'صفحه بعد' }))
  await waitFor(() => expect(get.mock.calls.some(([url]) => url === `${path}/history?page=2&pageSize=20&kind=status`)).toBe(true))
  change('نوع تاریخچه', 'classification')
  const history = screen.getByRole('region', { name: 'تاریخچه' })
  expect(await within(history).findByText('identity')).toBeVisible()
  expect(get.mock.calls.some(([url]) => url === `${path}/history?page=1&pageSize=20&kind=classification`)).toBe(true)
})

it('requires a public resolution message and code, sends only the selected action, then displays the refreshed state', async () => {
  let state = { ...ticket, assigneeId: actor, status: 'InProgress' }
  vi.spyOn(api, 'get').mockImplementation(async (url) => url === path ? state : page)
  const post = vi.spyOn(api, 'post').mockImplementation(async () => {
    state = { ...state, status: 'Resolved', version: 2 }
    return receipt
  })
  show(['resolve', 'reply', 'close'])
  await screen.findByLabelText('اقدام وضعیت')
  change('اقدام وضعیت', 'resolve')
  change('پیام عمومی تغییر وضعیت', 'متن نتیجه')
  expect(button('ثبت تغییر وضعیت')).toBeDisabled()
  change('کد نتیجه', 'solved')
  fireEvent.click(button('ثبت تغییر وضعیت'))
  await screen.findByText('حل‌شده')
  expect(post.mock.calls[0]?.slice(0, 2)).toEqual([`${path}/transitions`, {
    action: 'resolve', body: 'متن نتیجه', resolutionCode: 'solved', version: 1,
  }])
  expect(screen.queryByLabelText('پاسخ عمومی')).not.toBeInTheDocument()
  expect(screen.getByRole('option', { name: 'بستن درخواست' })).toBeVisible()
})

it.each([
  ['Open', null, ['manage'], []],
  ['Open', other, ['manage'], []],
  ['Open', other, ['manage', 'supervise'], ['start', 'cancel']],
  ['InProgress', actor, ['manage', 'resolve'], ['wait_internal']],
  ['InProgress', actor, ['resolve', 'reply'], ['resolve']],
  ['Resolved', actor, ['manage', 'supervise', 'close', 'reply'], ['close']],
  ['Closed', actor, ['manage', 'supervise', 'close', 'reply'], []],
] as const)('offers exact allowed transitions when %s with assignee %s', async (status, assigneeId, grants, actions) => {
  vi.spyOn(api, 'get').mockImplementation(async (url) => url === path ? { ...ticket, status, assigneeId } : page)
  show([...grants])
  await screen.findByRole('heading', { name: ticket.subject })
  const select = screen.queryByLabelText('اقدام وضعیت') as HTMLSelectElement | null
  expect(select ? [...select.options].map((option) => option.value).filter(Boolean) : []).toEqual(actions)
})
