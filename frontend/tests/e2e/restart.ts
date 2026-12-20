import { expect, type APIRequestContext } from '@playwright/test'
import { spawnSync } from 'node:child_process'
import { api } from './browser'

export async function restartApi(request: APIRequestContext) {
  const restart = spawnSync('docker', ['compose', 'restart', 'api'], {
    stdio: 'ignore',
    timeout: 60000,
  })
  expect(restart.status).toBe(0)
  await expect
    .poll(
      async () => {
        try {
          return (await request.get(new URL('/health/ready', api).href, { timeout: 3000 })).ok()
        } catch {
          return false
        }
      },
      { timeout: 60000 },
    )
    .toBe(true)
}

export async function awaitPrivateApi(request: APIRequestContext, origin: string, path: string) {
  // Process readiness does not warm the authenticated EF query path on a cold container.
  await expect
    .poll(
      async () => {
        try {
          const response = await request.get(new URL(`/api/v1${path}`, api).href, {
            headers: { Origin: origin },
            timeout: 60000,
          })
          return response.status()
        } catch {
          return 0
        }
      },
      { timeout: 90000 },
    )
    .toBe(200)
}
