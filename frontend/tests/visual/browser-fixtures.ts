import { expect, test as base, type Locator, type Request } from '@playwright/test'
import { fileURLToPath } from 'node:url'
import type { KycFixture } from './kyc-fixtures'
import { apiOrigin, previewOrigin, type App } from './settings'
import { checkoutCsrf, checkoutPath, checkoutToken, checkoutView, instant, type Responses } from './responses'

const screenshotDir = new URL('../../../artifacts/screenshots/RY-BNPL-009.3/fixtures/', import.meta.url)

function inspection(request: Request) {
  // The actual built Gateway inspects via POST. Reject every other body, including actions.
  const body = request.postData()
  if (!body || request.headers()['x-csrf-token'] !== checkoutCsrf) return false
  try {
    const payload: unknown = JSON.parse(body)
    return !!payload && typeof payload === 'object' && Object.keys(payload).length === 1 &&
      'token' in payload && payload.token === checkoutToken
  } catch {
    return false
  }
}

type Open = (app: App, responses: Responses, path?: string, options?: { kyc?: KycFixture }) => Promise<void>

export const test = base.extend<{ open: Open; capture: (name: string, region?: Locator) => Promise<void> }>({
  open: async ({ context, page }, provide) => {
    const unexpected: string[] = []
    const errors: string[] = []
    const onPageError = (error: Error) => errors.push(error.message)
    page.on('pageerror', onPageError)
    await context.routeWebSocket('**/*', socket => {
      unexpected.push(`WebSocket ${socket.url()}`)
      socket.close()
    })
    try {
      await provide(async (app, responses, path = '/', options) => {
        const origin = previewOrigin(app)
        const kyc = app === 'customer' ? options?.kyc : undefined
        await context.route('**/*', async route => {
          const request = route.request()
          const url = new URL(request.url())
          const method = request.method()
          const endpoint = url.pathname + url.search
          if (url.origin === apiOrigin) {
            const syntheticRead = kyc?.read(endpoint)
            const read = !!syntheticRead || Object.hasOwn(responses, endpoint)
            const checkout = app === 'gateway' && endpoint === checkoutPath
            const kycPost = kyc?.allowsPost(endpoint)
            const headers = {
              'access-control-allow-origin': origin,
              'access-control-allow-credentials': 'true',
              'cache-control': 'no-store',
            }
            if (method === 'GET' && read) return route.fulfill({ ...(syntheticRead ?? { json: responses[endpoint] }), headers })
            if (method === 'POST' && checkout && inspection(request))
              return route.fulfill({ json: checkoutView, headers })
            if (method === 'POST' && kycPost && kyc) {
              const syntheticWrite = await kyc.post(endpoint, request)
              if (syntheticWrite) return route.fulfill({ ...syntheticWrite, headers })
            }
            if (method === 'OPTIONS') {
              const req = request.headers()
              const requested = req['access-control-request-method']
              if (req.origin === origin && ((read && requested === 'GET') || ((checkout || kycPost) && requested === 'POST')))
                return route.fulfill({ status: 204, headers: {
                  ...headers, 'access-control-allow-methods': requested,
                  'access-control-allow-headers': 'content-type, x-correlation-id, x-csrf-token',
                } })
            }
          }
          // Allow only real built documents and static assets on this test's preview origin.
          if (url.origin === origin && method === 'GET' && (
            (endpoint === path && request.resourceType() === 'document') ||
            /^\/assets\/[\w.-]+\.(?:js|css|woff2?|svg)$/.test(endpoint) ||
            (app === 'customer' && (endpoint === '/manifest.webmanifest' || endpoint === '/ry.svg'))
          )) {
            // Never follow a redirect outside this preview server.
            const response = await route.fetch({ maxRedirects: 0 })
            if (response.ok()) return route.fulfill({ response })
          }
          unexpected.push(`${method} ${url.origin}${endpoint}`)
          await route.abort('blockedbyclient')
        })
        await page.clock.setFixedTime(new Date(instant))
        await page.goto(`${origin}${path}`)
      })
    } finally {
      // Stop new page traffic, then let in-flight static asset routes finish before context disposal.
      await page.close()
      await context.unrouteAll({ behavior: 'wait' })
      page.off('pageerror', onPageError)
      expect.soft(unexpected, 'All non-preview requests must be explicitly fulfilled by fixtures').toEqual([])
      expect.soft(errors, 'The built app must not throw an uncaught page error').toEqual([])
    }
  },
  capture: async ({ page }, provide) => {
    await provide(async (name, region) => {
      await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
      await expect(page.locator('main')).toHaveCSS('direction', 'rtl')
      await page.evaluate(async () => {
        await document.fonts.ready
        window.scrollTo(0, 0)
      })
      const { width } = page.viewportSize()!
      const layout = await page.evaluate(() => {
        const { clientWidth, scrollWidth } = document.documentElement
        return { width: window.innerWidth, overflow: Math.max(scrollWidth, document.body.scrollWidth) - clientWidth }
      })
      expect(layout.width).toBe(width)
      expect(layout.overflow, `${name}: horizontal document overflow at ${width}px`).toBeLessThanOrEqual(0)
      const options = {
        path: fileURLToPath(new URL(`${name}-${width}px.png`, screenshotDir)),
        animations: 'disabled', caret: 'hide',
      } as const
      if (region) await region.screenshot(options)
      else await page.screenshot({ ...options, fullPage: true })
    })
  },
})
