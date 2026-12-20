import { expect, it, vi } from 'vitest'
import { z } from 'zod'
import { createClient } from './index'
const client = createClient()
it('preserves Problem Details on failed readiness', async () => {
  const problem = { status: 503, code: 'NOT_READY', traceId: 'abc', title: 'Unavailable' }
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json(problem, { status: 503 })))
  await expect(client.ready()).rejects.toMatchObject({ kind: 'http', status: 503, problem })
})
it('classifies network failures without retrying mutations', async () => {
  const fetch = vi.fn().mockRejectedValue(new Error('offline'))
  vi.stubGlobal('fetch', fetch)
  await expect(
    client.request('/sample', z.string(), { method: 'POST', body: { id: 1 } }),
  ).rejects.toMatchObject({ kind: 'network' })
  expect(fetch).toHaveBeenCalledOnce()
  expect(fetch.mock.calls[0]?.[1].body).toBe('{"id":1}')
  expect(fetch.mock.calls[0]?.[1].headers.get('X-Correlation-ID')).toBeTruthy()
})
it('rejects invalid successful responses', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json({})))
  await expect(client.info()).rejects.toMatchObject({ kind: 'invalid' })
})
it('supports caller cancellation', async () => {
  const controller = new AbortController()
  controller.abort()
  await expect(client.live(controller.signal)).rejects.toMatchObject({ kind: 'cancelled' })
})
it('rejects off-origin requests', async () => {
  await expect(client.request('//other.invalid', z.string())).rejects.toThrow('Invalid API path')
})
