// @vitest-environment jsdom
import { act, renderHook } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from '@ry/api-client'
import { api } from '../common'
import { useTicketMutation } from './shared'

afterEach(() => vi.restoreAllMocks())
const path = '/api/v1/admin/crm/tickets/fixture/messages'
const body = { body: 'Synthetic reply', version: 3 }
const receipt = { id: 'fixture', reference: 'TKT-00000001', version: 4 }

it('holds one in-flight request and reuses the key only for an exact retry', async () => {
  let reject!: (error: Error) => void
  const post = vi.spyOn(api, 'post').mockImplementationOnce(() => new Promise((_, no) => { reject = no })).mockResolvedValue(receipt)
  const { result } = renderHook(useTicketMutation)
  await act(async () => {
    const first = result.current.submit(path, body)
    await result.current.submit(path, body)
    expect(post).toHaveBeenCalledTimes(1)
    reject(new ApiError('timeout'))
    await first
  })
  expect(result.current.uncertain).toBe(true)
  await act(async () => { await result.current.submit(path, { ...body, version: 4 }) })
  expect(post).toHaveBeenCalledTimes(1)
  await act(async () => { await result.current.submit(path, body) })
  expect(post.mock.calls[0]?.[2]).toBeTruthy()
  expect(post.mock.calls[1]?.[2]).toBe(post.mock.calls[0]?.[2])
  expect(result.current.uncertain).toBe(false)
})

it('refreshes after a conflict without replaying and passes operation keys to PUT', async () => {
  const put = vi.spyOn(api, 'put').mockRejectedValueOnce(new ApiError('http', 409)).mockResolvedValue(receipt)
  const refresh = vi.fn()
  const { result } = renderHook(useTicketMutation)
  await act(async () => { await result.current.submit('/classification', body, { method: 'PUT', onConflict: refresh }) })
  expect(refresh).toHaveBeenCalledOnce()
  expect(put).toHaveBeenCalledTimes(1)
  await act(async () => { await result.current.submit('/classification', { ...body, version: 4 }, { method: 'PUT' }) })
  expect(put.mock.calls[1]?.[2]).not.toBe(put.mock.calls[0]?.[2])
})
