import { latinDigits } from '@ry/localization'
import { priorities, statuses } from './shared'

export type InboxView = 'all' | 'mine' | 'unassigned'
export const pageSize = 20
export const lastPage = 1000
export const dateFilters = ['createdFrom', 'createdTo', 'activityFrom', 'activityTo'] as const
const tehranDay = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Tehran', year: 'numeric', month: '2-digit', day: '2-digit' })
const dayMs = 86_400_000

export function exactId(value: string) {
  const id = latinDigits(value.trim()).toLowerCase()
  return /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/.test(id) && id !== '00000000-0000-0000-0000-000000000000' ? id : ''
}

function exactDate(value: string) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value) || value < '1900-01-01' || value > '9998-12-31') return ''
  const date = new Date(`${value}T00:00:00Z`)
  return Number.isFinite(date.getTime()) && date.toISOString().slice(0, 10) === value ? value : ''
}

const pick = (value: string, choices: string[]) => choices.find((choice) => choice.toLowerCase() === value.toLowerCase()) ?? ''

export function canonicalFilters(source: URLSearchParams, view: InboxView) {
  const result = new URLSearchParams()
  const read = (key: string) => latinDigits((source.get(key) ?? '').trim())
  const add = (key: string, value: string) => { if (value) result.set(key, value) }
  const reference = read('reference').toUpperCase()
  const number = reference.slice(4)
  if (/^TKT-\d{8,19}$/.test(reference) && BigInt(number) > 0n && BigInt(number) <= 9223372036854775807n && BigInt(number).toString().padStart(8, '0') === number)
    add('reference', reference)
  add('customerId', exactId(read('customerId')))
  add('status', pick(read('status'), statuses))
  add('priority', pick(read('priority'), priorities))
  const category = read('category').toLowerCase()
  if (/^[a-z0-9][a-z0-9_-]{0,49}$/.test(category)) add('category', category)
  if (view === 'all') {
    const assignment = pick(read('assignment'), ['assigned', 'unassigned'])
    add('assignment', assignment)
    if (assignment !== 'unassigned') add('assigneeId', exactId(read('assigneeId')))
  }
  for (const [fromKey, toKey] of [['createdFrom', 'createdTo'], ['activityFrom', 'activityTo']] as const) {
    const from = exactDate(read(fromKey))
    const to = exactDate(read(toKey))
    if (from && to && from > to) continue
    add(fromKey, from)
    add(toKey, to)
  }
  const page = read('page')
  if (/^[1-9]\d{0,3}$/.test(page) && Number(page) > 1 && Number(page) <= lastPage) add('page', page)
  return result
}

function businessDateBoundary(value: string, end: boolean) {
  const approximate = Date.parse(`${value}T00:00:00Z`) + (end ? dayMs : 0)
  const date = new Date(approximate).toISOString().slice(0, 10)
  let low = approximate - dayMs
  let high = approximate + dayMs
  // Find the local midnight (or the first instant of the day when midnight was skipped by DST).
  while (low < high) {
    const midpoint = Math.floor((low + high) / 2)
    if (tehranDay.format(midpoint) < date) low = midpoint + 1
    else high = midpoint
  }
  const utc = new Date(low - (end ? 1 : 0)).toISOString()
  return end ? utc.replace(/Z$/, '9999Z') : utc
}

export function ticketQuery(filters: URLSearchParams, view: InboxView) {
  const query = new URLSearchParams(filters)
  // Date-only inputs represent inclusive Tehran business dates; API ranges are instants.
  for (const key of dateFilters) {
    const value = query.get(key)
    if (value) query.set(key, businessDateBoundary(value, key.endsWith('To')))
  }
  if (view === 'mine') query.set('mine', 'true')
  if (view === 'unassigned') query.set('assignment', 'unassigned')
  query.set('page', filters.get('page') ?? '1')
  query.set('pageSize', String(pageSize))
  return query
}
