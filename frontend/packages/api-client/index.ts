import { z } from 'zod'
import { secureUuid } from './secureUuid'
export { secureUuid } from './secureUuid'
const health = z.object({ status: z.string() })
const system = health.extend({
  product: z.string(),
  version: z.string(),
  environment: z.string(),
  serverTimeUtc: z.iso.datetime({ offset: true }),
})
const modules = z.array(z.object({ name: z.string(), schema: z.string(), status: z.string() }))
const problem = z.object({
  title: z.string(),
  status: z.number().optional(),
  type: z.string().optional(),
  code: z.string().optional(),
  traceId: z.string().optional(),
  detail: z.string().optional(),
  errors: z.record(z.string(), z.array(z.string())).optional(),
})
export type ProblemDetails = z.infer<typeof problem>
export class ApiError extends Error {
  constructor(
    readonly kind: 'http' | 'timeout' | 'network' | 'invalid' | 'cancelled',
    readonly status?: number,
    readonly problem?: ProblemDetails,
    readonly retryAfter?: number,
  ) {
    super(kind)
  }
}
type Options = {
  signal?: AbortSignal
  timeout?: number
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE' | 'PATCH'
  body?: unknown
  csrf?: string
  idempotencyKey?: string
}
type ApiTarget = string | { sameOriginBase: string }
export function appApiTarget(env: {
  RY_HTTP_DEMO?: string
  BASE_URL: string
  VITE_API_URL?: string
}): ApiTarget | undefined {
  return env.RY_HTTP_DEMO === '1' ? { sameOriginBase: env.BASE_URL } : env.VITE_API_URL
}

const demoApiPath = /^\/(?:api\/v1|health)\//
function transport(target: ApiTarget) {
  const demo = typeof target !== 'string'
  const origin = new URL(demo ? location.origin : target)
  const prefix = demo ? target.sameOriginBase.slice(0, -1) : ''
  if (!['http:', 'https:'].includes(origin.protocol) || origin.href !== origin.origin + '/')
    throw new Error('VITE_API_URL must be an HTTP(S) origin')
  if (demo && !/^\/[a-z]+\/$/.test(target.sameOriginBase))
    throw new Error('Invalid demo API base')
  return {
    endpoint(path: string, allowed?: (pathname: string) => boolean) {
      const url = new URL(path, origin)
      if (
        url.origin !== origin.origin ||
        (demo && (!demoApiPath.test(path) || !demoApiPath.test(url.pathname) || /%2f|%5c/i.test(url.pathname))) ||
        (allowed && !allowed(url.pathname))
      )
        throw new Error(allowed ? 'Invalid session API path' : 'Invalid API path')
      url.pathname = prefix + url.pathname
      return url
    },
    headers() {
      const headers: Record<string, string> = { 'X-Correlation-ID': secureUuid() }
      if (demo) headers['X-RY-Demo-Browser'] = '1'
      return headers
    },
  }
}

export function createClient(
  target: ApiTarget = 'http://localhost:8080',
  credentials: RequestCredentials = 'omit',
) {
  const http = transport(target)
  async function request<T>(
    path: string,
    schema: z.ZodType<T>,
    { signal, timeout = 8000, method = 'GET', body, csrf, idempotencyKey }: Options = {},
  ) {
    const url = http.endpoint(path)
    const deadline = AbortSignal.timeout(timeout)
    const combined = signal ? AbortSignal.any([signal, deadline]) : deadline
    const headers = new Headers(http.headers())
    headers.set('Accept', 'application/json, application/problem+json')
    if (body !== undefined) headers.set('Content-Type', 'application/json')
    if (csrf) headers.set('X-CSRF-TOKEN', csrf)
    if (idempotencyKey) headers.set('Idempotency-Key', idempotencyKey)
    const serialized = JSON.stringify(body)
    try {
      const response = await fetch(url, {
        headers,
        credentials,
        signal: combined,
        method,
        body: serialized,
        redirect: 'error',
        cache: 'no-store',
      })
      const text = await response.text()
      let json: unknown
      try {
        if (text) json = JSON.parse(text)
      } catch {
        throw new ApiError(response.ok ? 'invalid' : 'http', response.status)
      }
      if (!response.ok)
        throw new ApiError(
          'http',
          response.status,
          problem.safeParse(json).data,
          Number(response.headers.get('Retry-After')) || undefined,
        )
      const result = schema.safeParse(json)
      if (!result.success) throw new ApiError('invalid', response.status)
      return result.data
    } catch (error) {
      if (error instanceof ApiError) throw error
      throw new ApiError(signal?.aborted ? 'cancelled' : deadline.aborted ? 'timeout' : 'network')
    }
  }
  return {
    request,
    info: (signal?: AbortSignal) => request('/api/v1/system/info', system, { signal }),
    modules: (signal?: AbortSignal) => request('/api/v1/system/modules', modules, { signal }),
    live: (signal?: AbortSignal) => request('/health/live', health, { signal }),
    ready: (signal?: AbortSignal) => request('/health/ready', health, { signal }),
  }
}

export function createSessionClient(
  context: 'customer' | 'admin' | 'merchant',
  target: ApiTarget = 'http://localhost:8080',
) {
  const client = createClient(target, 'include')
  const http = transport(target)
  const auth = `/api/v1/auth/${context}`
  const root = {
    admin: '/api/v1/admin/',
    customer: '/api/v1/customers/',
    merchant: '/api/v1/merchant/',
  }[context]
  function endpoint(path: string) {
    return http.endpoint(path, pathname => pathname.startsWith(root) || pathname.startsWith(`${auth}/`))
  }
  async function token(signal?: AbortSignal) {
    const result = await client.request(`${auth}/csrf`, z.object({ token: z.string().min(1) }), { signal })
    return result.token
  }
  function expired(path: string, status?: number) {
    if (
      status === 401 &&
      ![`${auth}/login`, `${auth}/me`].includes(path) &&
      !path.startsWith(`${auth}/otp/`)
    )
      window.dispatchEvent(new Event('ry:expired'))
  }
  async function send<T>(
    method: Options['method'],
    path: string,
    body?: unknown,
    signal?: AbortSignal,
    idempotencyKey?: string,
  ): Promise<T> {
    endpoint(path)
    try {
      const csrf = method === 'GET' ? undefined : await token(signal)
      return (await client.request(path, z.unknown(), {
        method,
        signal,
        body,
        csrf,
        idempotencyKey,
        timeout: 30000,
      })) as T
    } catch (error) {
      if (error instanceof ApiError && error.problem?.code !== 'auth.invalid_credentials')
        expired(path, error.status)
      throw error
    }
  }
  return {
    get: <T>(path: string, signal?: AbortSignal) => send<T>('GET', path, undefined, signal),
    post: <T>(path: string, body?: unknown, idempotencyKey?: string, signal?: AbortSignal) =>
      send<T>('POST', path, body, signal, idempotencyKey),
    put: <T>(path: string, body: unknown, idempotencyKey?: string, signal?: AbortSignal) =>
      send<T>('PUT', path, body, signal, idempotencyKey),
    delete: <T = void>(path: string) => send<T>('DELETE', path),
    async blob(path: string, signal?: AbortSignal) {
      const response = await fetch(endpoint(path), {
        credentials: 'include',
        cache: 'no-store',
        redirect: 'error',
        headers: http.headers(),
        signal: AbortSignal.any([AbortSignal.timeout(30000), ...(signal ? [signal] : [])]),
      })
      if (!response.ok) {
        expired(path, response.status)
        throw new ApiError('http', response.status)
      }
      return response.blob()
    },
    async upload<T>(
      path: string,
      data: FormData,
      progress?: (percent: number) => void,
      signal?: AbortSignal,
    ): Promise<T> {
      const url = endpoint(path)
      try {
        if (signal?.aborted) throw new ApiError('cancelled')
        const csrf = await token(signal)
        if (signal?.aborted) throw new ApiError('cancelled')
        const headers = http.headers()
        const xhr = new XMLHttpRequest()
        const abort = () => xhr.abort()
        return await new Promise<T>((resolve, reject) => {
          xhr.open('POST', url)
          xhr.timeout = 60000
          xhr.withCredentials = true
          xhr.responseType = 'json'
          xhr.setRequestHeader('X-CSRF-TOKEN', csrf)
          for (const [name, value] of Object.entries(headers)) xhr.setRequestHeader(name, value)
          xhr.upload.onprogress = (e) => {
            if (!signal?.aborted && e.lengthComputable && e.total > 0) {
              progress?.(Math.min(100, Math.floor((100 * e.loaded) / e.total)))
            }
          }
          xhr.onerror = () => reject(new ApiError('network'))
          xhr.ontimeout = () => reject(new ApiError('timeout'))
          xhr.onabort = () => reject(new ApiError('cancelled'))
          xhr.onload = () => {
            if (xhr.status >= 200 && xhr.status < 300) resolve(xhr.response as T)
            else reject(new ApiError('http', xhr.status, problem.safeParse(xhr.response).data))
          }
          signal?.addEventListener('abort', abort, { once: true })
          xhr.send(data)
        }).finally(() => signal?.removeEventListener('abort', abort))
      } catch (error) {
        if (signal?.aborted) throw new ApiError('cancelled')
        if (error instanceof ApiError) expired(path, error.status)
        throw error
      }
    },
  }
}
