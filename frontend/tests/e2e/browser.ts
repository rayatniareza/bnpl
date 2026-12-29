import { expect, test as base, type Locator, type Page } from '@playwright/test'
import { spawnSync } from 'node:child_process'
import { randomBytes, randomInt } from 'node:crypto'
import { isIP } from 'node:net'
import { isAbsolute } from 'node:path'

export const apps = { customer: 5173, merchant: 5174, gateway: 5175, backoffice: 5176 }
export type App = keyof typeof apps
const httpOrigin = process.env.RY_E2E_HTTP_ORIGIN
if (httpOrigin) {
  const parsed = new URL(httpOrigin)
  const octets = parsed.hostname.split('.').map(Number)
  if (parsed.protocol !== 'http:' || isIP(parsed.hostname) !== 4 || octets[0] === 127 || octets[0] === 0 || !/^http:\/\/\d+\.\d+\.\d+\.\d+:\d+\/?$/.test(httpOrigin) || parsed.pathname !== '/' || parsed.search || parsed.hash)
    throw new Error('RY_E2E_HTTP_ORIGIN must be an HTTP non-loopback IPv4 origin with an explicit port')
  if (!/^ry-demo-http-verify(?:-[a-z0-9]+)*$/.test(process.env.RY_E2E_COMPOSE_PROJECT ?? '') || !process.env.RY_E2E_COMPOSE_ENV_FILE || !process.env.RY_E2E_COMPOSE_FILE || !isAbsolute(process.env.RY_E2E_COMPOSE_ENV_FILE) || !isAbsolute(process.env.RY_E2E_COMPOSE_FILE))
    throw new Error('HTTP E2E requires an isolated compose project and absolute compose/env file paths')
}
export const httpDemo = Boolean(httpOrigin)
const composeArgs = () => ['compose', '-p', process.env.RY_E2E_COMPOSE_PROJECT!, '--env-file', process.env.RY_E2E_COMPOSE_ENV_FILE!, '-f', process.env.RY_E2E_COMPOSE_FILE!]
export function restartHttpDemo() {
  if (!httpDemo) throw new Error('Restart is limited to the isolated HTTP demo')
  for (const args of [['restart', 'db', 'api', 'web'], ['up', '-d', '--wait', '--no-build', '--pull', 'never']]) {
    const result = spawnSync('docker', [...composeArgs(), ...args], { timeout: 90000, stdio: 'ignore' })
    if (result.status !== 0) throw new Error(`HTTP demo ${args[0]} failed (${result.status ?? result.signal ?? 'unavailable'})`)
  }
}
export const url = (app: App) =>
  httpOrigin ? `${new URL(httpOrigin).origin}/${app}` : `http://localhost:${process.env[app.toUpperCase() + '_PORT'] || apps[app]}`
export const api = process.env.VITE_API_URL || 'http://localhost:8080'
export const appPath = (app: App, path: string) => httpDemo ? `/${app}${path}` : path

export const test = base.extend({
  context: async ({ context }, run) => {
    const errors: string[] = []
    context.on('weberror', () => errors.push('uncaught exception'))
    context.on('console', (message) => {
      if (message.type() !== 'error') return
      errors.push('console error')
    })
    await run(context)
    expect(errors).toEqual([])
  },
})

export const widths = [360, 390, 768, 1024, 1440]
export const viewport = (width: number) => ({ width, height: width < 450 ? 844 : 960 })

export async function capture(page: Page, name: string, sizes = widths, phase = '002') {
  const original = page.viewportSize()
  const html = page.locator('html')
  await expect(html).toHaveAttribute('lang', 'fa-IR')
  await expect(html).toHaveAttribute('dir', 'rtl')
  for (const width of sizes) {
    await page.setViewportSize(viewport(width))
    await page.evaluate(() => document.fonts.ready.then(() => true))
    await expect.poll(() => html.evaluate((el) => el.scrollWidth)).toBeLessThanOrEqual(width)
    if (!httpDemo) await page.screenshot({
      path: `artifacts/screenshots/${name in apps ? '' : `RY-BNPL-${phase}/`}${name}-${width}.png`,
      fullPage: true,
      animations: 'disabled',
      mask: [
        page.locator(
          'input:is([type=password],[autocomplete=one-time-code],[data-testid=otp],[name*=password i],[data-testid*=password i]):visible',
        ),
      ],
    })
  }
  if (original) await page.setViewportSize(original)
}

function cli(script: string, argument: string, input?: string) {
  const shell = process.platform === 'win32' ? process.env.RY_BASH ?? 'C:/Program Files/Git/bin/bash.exe' : 'bash'
  const command = httpDemo ? 'docker' : shell
  const args = httpDemo
    ? [...composeArgs(), 'exec', '-T', '-e', 'Logging__LogLevel__Default=Critical', 'api', 'dotnet', 'RY.Api.dll', `--${script}`, argument]
    : [`./scripts/${script}.sh`, argument]
  const result = spawnSync(command, args, {
    input,
    encoding: 'utf8',
    timeout: 90000,
    stdio: ['pipe', 'pipe', 'ignore'],
  })
  if (result.status !== 0)
    throw new Error(`Development CLI failed: ${script} (${result.error?.message.includes('ETIMEDOUT') ? 'timed out' : result.status ?? result.signal ?? 'unavailable'})`)
  return result.stdout.trim()
}

// Never include a Playwright fill call log containing a password or OTP in a failure.
export async function secret(field: Locator, value: string) {
  await expect(field).toBeEditable()
  await field.fill(value).catch(() => {
    throw new Error('Credential entry failed')
  })
}

export const mobileNumber = () => `091${randomInt(10000000, 100000000)}`

export function developmentOtp(challengeId: string) {
  if (!/^[a-f0-9-]{36}$/i.test(challengeId)) throw new Error('Missing OTP challenge')
  const code = cli('dev-otp', challengeId)
  if (!/^\d{6}$/.test(code)) throw new Error('Invalid development OTP output')
  return code
}

export async function customerLogin(page: Page, mobile: string, screenshots = false) {
  await page.goto(`${url('customer')}/login`)
  await expect(page.getByTestId('mobile')).toBeVisible()
  if (screenshots) await capture(page, 'customer-login')
  await page.getByTestId('mobile').fill(mobile)
  const request = page.waitForResponse(
    (r) => r.request().method() === 'POST' && r.url().endsWith('/auth/customer/otp/request'),
  )
  await page.getByTestId('request-otp').click()
  const response = await request
  expect(response.ok(), `OTP request: ${response.status()}`).toBe(true)
  const { challengeId, resendAfterSeconds } = await response.json()
  const nextRequest = Date.now() + (resendAfterSeconds + 1) * 1000
  await expect(page.getByTestId('otp')).toBeVisible()
  const code = developmentOtp(challengeId)
  if (screenshots) await capture(page, 'customer-otp', [390])
  await secret(page.getByTestId('otp'), code)
  const verified = page.waitForResponse(
    (r) => r.request().method() === 'POST' && r.url().endsWith('/auth/customer/otp/verify'),
  )
  await page.getByTestId('verify-otp').click()
  expect((await verified).ok()).toBe(true)
  await expect(page.getByTestId('customer-number')).toBeVisible()
  return nextRequest
}

const password = () => randomBytes(18).toString('hex') + 'Az7!'
export const account = () => ({
  username: 'test' + randomBytes(7).toString('hex'),
  password: password(),
})
export const field = (page: Page, name: string) => page.locator(`[name="${name}"]`)
export const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })

// Reuse only the generated credential within a worker, never cookies or browser state.
let owner: ReturnType<typeof account> | undefined
export async function adminLogin(
  page: Page,
  staff?: ReturnType<typeof account>,
  screenshots = false,
  freshOwner = false,
) {
  if (freshOwner) owner = undefined
  const user = staff ?? owner ?? account()
  if (!staff && !owner) cli('create-dev-admin', user.username, user.password + '\n')
  await page.goto(url('backoffice'))
  await expect(field(page, 'username')).toBeVisible()
  if (screenshots) await capture(page, 'backoffice-login')
  await field(page, 'username').fill(user.username)
  await secret(field(page, 'password'), user.password)
  await button(page, 'ورود').click()
  if (staff || !owner) {
    await secret(field(page, 'currentPassword'), user.password)
    const next = password()
    await secret(field(page, 'newPassword'), next)
    await secret(field(page, 'confirmPassword'), next)
    await button(page, 'تغییر رمز عبور').click()
    if (!staff) owner = { username: user.username, password: next }
  }
  await expect(page).toHaveURL(`${url('backoffice')}/`)
  await expect(button(page, 'خروج')).toBeVisible()
  return user.username
}
