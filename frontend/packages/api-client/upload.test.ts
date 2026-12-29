import { afterEach, expect, it, vi } from 'vitest'
import { createSessionClient } from './index'

class UploadRequest {
  static requests: UploadRequest[] = []
  upload: { onprogress?: (e: { lengthComputable: boolean; loaded: number; total: number }) => void } = {}
  open = vi.fn()
  setRequestHeader = vi.fn()
  send = vi.fn()
  abort = vi.fn(() => this.onabort?.())
  onabort?: () => void
  onerror?: () => void
  onload?: () => void
  constructor() { UploadRequest.requests.push(this) }
}

const path = '/api/v1/customers/me/documents'
function setup() {
  vi.stubGlobal('XMLHttpRequest', UploadRequest)
  const fetch = vi.fn().mockResolvedValue(Response.json({ token: 'test-csrf' }))
  vi.stubGlobal('fetch', fetch)
  return { api: createSessionClient('customer'), fetch }
}

afterEach(() => {
  UploadRequest.requests = []
  vi.unstubAllGlobals()
})

it('validates upload origin and app scope before fetching CSRF or creating a request', async () => {
  const { api, fetch } = setup()
  const body = new FormData()
  await expect(api.upload(`https://unrelated.invalid${path}`, body)).rejects.toThrow('Invalid session API path')
  await expect(api.upload('/api/v1/admin/documents', body)).rejects.toThrow('Invalid session API path')
  expect(fetch).not.toHaveBeenCalled()
  expect(UploadRequest.requests).toHaveLength(0)
})

it('sends one credentialed upload with CSRF and reports only measured bytes', async () => {
  const { api, fetch } = setup()
  const body = new FormData()
  const progress = vi.fn()
  const upload = api.upload(path, body, progress)
  const failure = expect(upload).rejects.toMatchObject({ kind: 'network' })
  await vi.waitFor(() => expect(UploadRequest.requests).toHaveLength(1))
  const request = UploadRequest.requests[0]!
  expect(fetch.mock.calls[0]?.[0].pathname).toBe('/api/v1/auth/customer/csrf')
  expect(fetch.mock.calls[0]?.[1]).toMatchObject({ credentials: 'include', cache: 'no-store', redirect: 'error' })
  expect(request.open).toHaveBeenCalledWith('POST', new URL(path, 'http://localhost:8080'))
  expect(request).toMatchObject({ withCredentials: true, timeout: 60000 })
  expect(request.setRequestHeader).toHaveBeenCalledWith('X-CSRF-TOKEN', 'test-csrf')
  expect(request.setRequestHeader).toHaveBeenCalledWith('X-Correlation-ID', expect.any(String))
  expect(request.send).toHaveBeenCalledExactlyOnceWith(body)

  request.upload.onprogress?.({ lengthComputable: false, loaded: 10, total: 0 })
  request.upload.onprogress?.({ lengthComputable: true, loaded: 0, total: 0 })
  expect(progress).not.toHaveBeenCalled()
  request.upload.onprogress?.({ lengthComputable: true, loaded: 999, total: 1000 })
  request.upload.onprogress?.({ lengthComputable: true, loaded: 1000, total: 1000 })
  expect(progress.mock.calls).toEqual([[99], [100]])
  request.onerror?.()
  await failure
  expect(fetch).toHaveBeenCalledTimes(1)
  expect(UploadRequest.requests).toHaveLength(1)
})

it('does not open a stale upload if cancelled while fetching antiforgery', async () => {
  const { api, fetch } = setup()
  let release!: (response: Response) => void
  fetch.mockImplementation(() => new Promise<Response>(resolve => { release = resolve }))
  const controller = new AbortController()
  const upload = api.upload(path, new FormData(), undefined, controller.signal)
  controller.abort()
  release(Response.json({ token: 'test-csrf' }))
  await expect(upload).rejects.toMatchObject({ kind: 'cancelled' })
  expect(fetch.mock.calls[0]?.[1].signal.aborted).toBe(true)
  expect(UploadRequest.requests).toHaveLength(0)
})

it('prefixes demo uploads and sends the browser marker', async () => {
  const { fetch } = setup()
  vi.stubGlobal('location', { origin: 'http://192.0.2.10:8090' })
  const api = createSessionClient('customer', { sameOriginBase: '/customer/' })
  const upload = api.upload(path, new FormData())
  const failure = expect(upload).rejects.toMatchObject({ kind: 'network' })
  await vi.waitFor(() => expect(UploadRequest.requests).toHaveLength(1))
  const request = UploadRequest.requests[0]!
  expect(fetch.mock.calls[0]?.[0].pathname).toBe('/customer/api/v1/auth/customer/csrf')
  expect(request.open).toHaveBeenCalledWith('POST', new URL(`/customer${path}`, 'http://192.0.2.10:8090'))
  expect(request.setRequestHeader).toHaveBeenCalledWith('X-RY-Demo-Browser', '1')
  request.onerror?.()
  await failure
})

it('aborts in-flight XHR and suppresses progress after cancellation', async () => {
  const { api } = setup()
  const controller = new AbortController()
  const progress = vi.fn()
  const upload = api.upload(path, new FormData(), progress, controller.signal)
  const cancelled = expect(upload).rejects.toMatchObject({ kind: 'cancelled' })
  await vi.waitFor(() => expect(UploadRequest.requests).toHaveLength(1))
  const request = UploadRequest.requests[0]!
  controller.abort()
  request.upload.onprogress?.({ lengthComputable: true, loaded: 1, total: 2 })
  await cancelled
  expect(request.abort).toHaveBeenCalledTimes(1)
  expect(progress).not.toHaveBeenCalled()
})
