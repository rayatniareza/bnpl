import { expect, type Locator, type Page } from '@playwright/test'
import { randomBytes, randomInt } from 'node:crypto'
import { account, capture, secret, url } from './browser'
import { endpoint, get } from './onboarding'

export const merchant = url('merchant')
export const stamp = () => randomBytes(5).toString('hex')
export const evidence = (page: Page, name: string) => capture(page, name, [390, 1440], '003')
export type Account = ReturnType<typeof account>
export type Entity = { id: string; version: number; status: string }
export function identifier() {
  const prefix = String(randomInt(1000000000, 10000000000))
  const weights = [29, 27, 23, 19, 17]
  const tail = Number(prefix[9]) + 2
  const checksum = [...prefix].reduce(
    (sum, digit, index) => sum + (Number(digit) + tail) * weights[index % weights.length]!,
    0,
  )
  return prefix + ((checksum % 11) % 10)
}
const businessDate = new Intl.DateTimeFormat('sv-SE', {
  timeZone: 'Asia/Tehran',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
})
export const date = (days: number) => businessDate.format(Date.now() + days * 86_400_000)

export async function merchantLogin(
  page: Page,
  user: Account,
  firstLogin = false,
  screenshots = false,
) {
  await page.goto(`${merchant}/login`)
  const username = page.getByTestId('merchant-username')
  await expect(username).toBeVisible()
  if (screenshots) await evidence(page, 'merchant-login')
  await username.fill(user.username)
  await secret(page.getByTestId('merchant-password'), user.password)
  await page.getByTestId('merchant-login').click()
  if (firstLogin) {
    await expect(page).toHaveURL(`${merchant}/password`)
    await secret(page.getByTestId('merchant-current-password'), user.password)
    const nextPassword = account().password
    await secret(page.getByTestId('merchant-new-password'), nextPassword)
    await secret(page.getByTestId('merchant-confirm-password'), nextPassword)
    await page.getByTestId('merchant-change-password').click()
    await expect(page).toHaveURL(`${merchant}/`)
    user.password = nextPassword
  }
  await expect(page).toHaveURL(`${merchant}/`)
  expect((await (await get(page, '/auth/merchant/me')).json()).mustChangePassword).toBe(false)
}

export async function mutation<T>(
  page: Page,
  path: string,
  run: () => Promise<void>,
  method = 'POST',
): Promise<T> {
  const [response] = await Promise.all([
    page.waitForResponse(
      (response) => response.url() === endpoint(path) && response.request().method() === method,
    ),
    run(),
  ])
  expect(response.ok(), `${method} ${path}: ${response.status()}`).toBe(true)
  return (response.status() === 204 ? undefined : await response.json()) as T
}

export async function adminPost<T>(page: Page, path: string, data?: unknown): Promise<T> {
  const { token } = await (await get(page, '/auth/admin/csrf')).json()
  const response = await page.request.post(endpoint(path), {
    headers: { Origin: new URL(url('backoffice')).origin, 'X-CSRF-TOKEN': token },
    data,
  })
  expect(response.ok(), `POST ${path}: ${response.status()}`).toBe(true)
  return (response.status() === 204 ? undefined : await response.json()) as T
}

export async function fillForm(scope: Page | Locator, values: Record<string, string | boolean>) {
  for (const [name, value] of Object.entries(values)) {
    const input = scope.locator(`[name="${name}"]`)
    await input.waitFor({ state: 'visible' })
    if (typeof value === 'boolean') await input.setChecked(value)
    else if (name.toLowerCase().includes('password')) await secret(input, value)
    else if ((await input.evaluate((el) => el.tagName)) === 'SELECT')
      await input.selectOption(value)
    else await input.fill(value)
  }
}

export async function syntheticImage(page: Page, label: string) {
  const base64 = await page.evaluate((label) => {
    const canvas = document.createElement('canvas')
    canvas.width = 640
    canvas.height = 400
    const context = canvas.getContext('2d')!
    context.fillStyle = '#164875'
    context.fillRect(0, 0, canvas.width, canvas.height)
    context.fillStyle = '#fff'
    context.font = '32px sans-serif'
    context.fillText('SYNTHETIC DEVELOPMENT TEST', 40, 170)
    context.fillText(label, 40, 230)
    return canvas.toDataURL('image/png').split(',')[1]!
  }, label)
  return { name: `${label}.png`, mimeType: 'image/png', buffer: Buffer.from(base64, 'base64') }
}

export async function tab(page: Page, name: string) {
  await page.getByRole('tab', { name, exact: true }).click()
}

export async function create<T>(
  page: Page,
  action: string,
  path: string,
  values: Record<string, string | boolean>,
  { method = 'POST', keepOpen = false } = {},
): Promise<T> {
  await page.getByTestId(action).click()
  const dialog = page.getByRole('dialog')
  const form = dialog.locator('form')
  await fillForm(form, values)
  const result = await mutation<T>(
    page,
    path,
    () => form.locator('button[type=submit]').click(),
    method,
  )
  if (!keepOpen) await expect(dialog).toBeHidden()
  return result
}

export async function transition<T>(page: Page, trigger: Locator, path: string, reason?: string) {
  await trigger.click()
  const dialog = page.getByRole('dialog')
  if (reason) await dialog.locator('[name=reason]').fill(reason)
  const result = await mutation<T>(page, path, () =>
    dialog.getByRole('button', { name: 'تأیید', exact: true }).click(),
  )
  await expect(dialog).toBeHidden()
  return result
}
