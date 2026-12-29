import { expect, it, vi } from 'vitest'
import { z } from 'zod'
import { appApiTarget, createClient, secureUuid } from './index'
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

it('uses the origin at runtime and prefixes both API and health paths only for HTTP demo', async () => {
  vi.stubGlobal('location', { origin: 'http://192.0.2.10:8090' })
  const fetch = vi.fn().mockImplementation(async () => Response.json({ status: 'Healthy' }))
  vi.stubGlobal('fetch', fetch)
  const env = { BASE_URL: '/gateway/', VITE_API_URL: 'https://legacy.example' }
  const demo = createClient(appApiTarget({ ...env, RY_HTTP_DEMO: '1' }))
  await demo.live()
  await demo.request('/api/v1/checkout/sessions?state=active', z.unknown())
  await createClient(appApiTarget(env)).ready()

  expect(fetch.mock.calls.map(([url]) => url.href)).toEqual([
    'http://192.0.2.10:8090/gateway/health/live',
    'http://192.0.2.10:8090/gateway/api/v1/checkout/sessions?state=active',
    'https://legacy.example/health/ready',
  ])
  expect(fetch.mock.calls.map(([, options]) => options.headers.get('X-RY-Demo-Browser'))).toEqual(['1', '1', null])
  await expect(demo.request('/api/v1/../../merchant/orders', z.unknown())).rejects.toThrow('Invalid API path')
  await expect(demo.request('//192.0.2.10:8090/api/v1/system/info', z.unknown())).rejects.toThrow('Invalid API path')
  expect(fetch).toHaveBeenCalledTimes(3)
})

it('generates a v4 UUID with the bound getRandomValues method when randomUUID is unavailable', () => {
  const crypto = { getRandomValues: vi.fn((bytes: Uint8Array) => bytes.fill(255)) }
  vi.stubGlobal('crypto', crypto)
  expect(secureUuid()).toBe('ffffffff-ffff-4fff-bfff-ffffffffffff')
  expect(crypto.getRandomValues.mock.contexts[0]).toBe(crypto)
})

it('does not send requests without secure randomness', async () => {
  vi.stubGlobal('crypto', {})
  const fetch = vi.fn()
  vi.stubGlobal('fetch', fetch)
  await expect(client.live()).rejects.toThrow('Secure randomness is unavailable')
  expect(fetch).not.toHaveBeenCalled()
})
