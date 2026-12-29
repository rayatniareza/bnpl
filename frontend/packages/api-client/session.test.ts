import { describe, expect, it, vi } from 'vitest'
import { createSessionClient } from './index'

describe('first-party session transport', () => {
  it('sends the caller key only on the command and never replays an unknown outcome', async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json({ token: 'csrf' }))
      .mockRejectedValueOnce(new TypeError('connection closed'))
    vi.stubGlobal('fetch', fetch)
    const api = createSessionClient('admin')
    await expect(
      api.post('/api/v1/admin/finance/journals/1/approve', { version: 2 }, 'approval-1'),
    ).rejects.toBeDefined()
    expect(fetch).toHaveBeenCalledTimes(2)
    expect(fetch.mock.calls[0]?.[1].headers.has('Idempotency-Key')).toBe(false)
    expect(fetch.mock.calls[1]?.[1].headers.get('Idempotency-Key')).toBe('approval-1')
  })

  it('refuses another app context or an external origin before fetching', async () => {
    const fetch = vi.fn()
    vi.stubGlobal('fetch', fetch)
    const api = createSessionClient('customer')
    await expect(api.get('/api/v1/admin/users')).rejects.toThrow()
    await expect(api.post('https://example.invalid/api/v1/customers/me')).rejects.toThrow()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('uses the merchant antiforgery endpoint without admitting other session contexts', async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json({ token: 'merchant-token' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetch)
    const api = createSessionClient('merchant')
    await expect(api.get('/api/v1/auth/admin/me')).rejects.toThrow()
    await expect(api.get('/api/v1/customers/me')).rejects.toThrow()
    await api.post('/api/v1/auth/merchant/logout')
    expect(fetch).toHaveBeenCalledTimes(2)
    expect(fetch.mock.calls[0]?.[0].pathname).toBe('/api/v1/auth/merchant/csrf')
    expect(fetch.mock.calls[1]?.[1].headers.get('X-CSRF-TOKEN')).toBe('merchant-token')
  })

  it('prefixes session commands, antiforgery and downloads while preserving scope checks', async () => {
    vi.stubGlobal('location', { origin: 'http://192.0.2.10:8090' })
    const fetch = vi.fn()
      .mockResolvedValueOnce(Response.json({ token: 'csrf' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(new Response('document'))
    vi.stubGlobal('fetch', fetch)
    const api = createSessionClient('customer', { sameOriginBase: '/gateway/' })
    await expect(api.get('/api/v1/admin/users')).rejects.toThrow('Invalid session API path')
    await api.post('/api/v1/auth/customer/logout')
    await expect(api.blob('/api/v1/customers/me/documents/file')).resolves.toBeInstanceOf(Blob)
    expect(fetch.mock.calls.map(([url]) => url.pathname)).toEqual([
      '/gateway/api/v1/auth/customer/csrf',
      '/gateway/api/v1/auth/customer/logout',
      '/gateway/api/v1/customers/me/documents/file',
    ])
    for (const [, options] of fetch.mock.calls) {
      expect(options.credentials).toBe('include')
      expect(new Headers(options.headers).get('X-RY-Demo-Browser')).toBe('1')
    }
  })

  it('refreshes antiforgery on each write, sends credentials and never retries a 429', async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json({ token: 'first' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(Response.json({ token: 'second' }))
      .mockResolvedValueOnce(
        Response.json(
          { code: 'otp.rate_limited' },
          { status: 429, headers: { 'Retry-After': '60' } },
        ),
      )
    vi.stubGlobal('fetch', fetch)
    const api = createSessionClient('customer')
    await api.post('/api/v1/auth/customer/logout')
    await expect(api.post('/api/v1/auth/customer/otp/request')).rejects.toMatchObject({
      status: 429,
      retryAfter: 60,
    })
    expect(fetch).toHaveBeenCalledTimes(4)
    expect(fetch.mock.calls[1]?.[1].headers.get('X-CSRF-TOKEN')).toBe('first')
    expect(fetch.mock.calls[3]?.[1].headers.get('X-CSRF-TOKEN')).toBe('second')
    expect(fetch.mock.calls[3]?.[1].credentials).toBe('include')
  })
})
