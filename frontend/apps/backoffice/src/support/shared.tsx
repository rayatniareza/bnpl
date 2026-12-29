import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiError, secureUuid } from '@ry/api-client'
import { api, errorText, useStaff } from '../common'

export const supportBase = '/api/v1/admin/crm'
export const ticketsPath = '/crm/tickets'
export const ticketStatus: Record<string, string> = {
  New: 'جدید', Open: 'باز', InProgress: 'در حال رسیدگی', WaitingForCustomer: 'در انتظار مشتری',
  WaitingForInternal: 'در انتظار پیگیری داخلی', Resolved: 'حل‌شده', Closed: 'بسته', Cancelled: 'لغوشده',
}
export const ticketPriority: Record<string, string> = { Low: 'کم', Normal: 'عادی', High: 'زیاد', Urgent: 'فوری' }
export const statuses = Object.keys(ticketStatus)
export const priorities = Object.keys(ticketPriority)
export type Ticket = {
  id: string; reference: string; customerId: string; subject: string; categoryCode: string; categoryLabel?: string;
  status: string; priority: string; assigneeId: string | null; createdAt: string; updatedAt: string; version: number;
  source: string; resolvedAt?: string | null; closedAt?: string | null; resolutionCode?: string | null;
}
export type Page<T> = { items: T[]; page: number; pageSize: number; hasMore: boolean }
export type Receipt = { id: string; reference: string; version: number }
export type Category = { id: string; code: string; label: string; isActive: boolean; sortOrder: number }

export function useSupportQuery<T>(path: string | null) {
  const { id, sessionId, permissions } = useStaff()
  const query = useQuery({
    queryKey: ['support', id, sessionId, permissions, path], enabled: Boolean(path),
    queryFn: ({ signal }) => api.get<T>(path!, signal),
    gcTime: 0, retry: false, staleTime: 0, refetchOnWindowFocus: true,
  })
  return { data: path && !query.isError ? query.data : undefined, error: query.error, loading: Boolean(path) && query.isPending, refresh: query.refetch }
}

type Options = {
  method?: 'POST' | 'PUT';
  onSuccess?: (receipt: Receipt) => void;
  onConflict?: () => void;
}

export function useTicketMutation() {
  const active = useRef(false)
  const pending = useRef(false)
  const request = useRef<AbortController | null>(null)
  const attempt = useRef<{ fingerprint: string; key: string } | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [uncertain, setUncertain] = useState(false)

  useEffect(() => {
    active.current = true
    return () => { active.current = false; attempt.current = null; request.current?.abort() }
  }, [])

  function reset() {
    if (pending.current) return
    attempt.current = null
    setError(null)
    setUncertain(false)
  }

  async function submit(path: string, body: unknown, { method = 'POST', onSuccess, onConflict }: Options = {}) {
    if (pending.current) return
    const fingerprint = JSON.stringify([method, path, body])
    if (attempt.current && attempt.current.fingerprint !== fingerprint) {
      setError('نتیجه ارسال قبلی مشخص نیست. همان درخواست را دوباره ارسال کنید یا ابتدا وضعیت را بررسی کنید.')
      return
    }
    const key = attempt.current?.key ?? secureUuid()
    attempt.current = { fingerprint, key }
    pending.current = true
    const controller = new AbortController()
    request.current = controller
    setBusy(true)
    setError(null)
    let receipt: Receipt
    try {
      receipt = method === 'PUT' ? await api.put<Receipt>(path, body, key, controller.signal) : await api.post<Receipt>(path, body, key, controller.signal)
    } catch (failure) {
      if (!active.current) return
      const status = failure instanceof ApiError ? failure.status : undefined
      const unknown = status === undefined || status >= 500
      if (!unknown) attempt.current = null
      setUncertain(unknown)
      setError(unknown ? 'نتیجه ارسال مشخص نیست. همان درخواست را بدون تغییر دوباره ارسال کنید.' : errorText(failure))
      if (status === 409 || status === 401 || status === 403 || status === 404) onConflict?.()
      return
    } finally {
      pending.current = false
      request.current = null
      if (active.current) setBusy(false)
    }
    if (!active.current) return
    attempt.current = null
    setUncertain(false)
    onSuccess?.(receipt)
    return receipt
  }

  return { submit, busy, error, uncertain, reset }
}
