import type { Request as BrowserRequest } from '@playwright/test'
import { customer, customerDetails, id, instant, me } from './responses'

export const kycPath = `${me}/kyc`
export const followUpPath = `${kycPath}/follow-ups`
const documentsPath = `${me}/documents`
const csrfPath = '/api/v1/auth/customer/csrf'
const csrf = 'visual-kyc-synthetic-only'
const mimeType = 'image/png'

// Small abstract 120×72 PNGs generated for this suite (no camera image or actual document).
export const front = { side: 'NationalCardFront', name: 'synthetic-front.png', mimeType, buffer: Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAHgAAABICAIAAACyfKYoAAAA3ElEQVR4nO3WsQ3CMBRF0WxCzQopqZGYgIYtMwFLsAMrsAAURla+/XKkO4D/Kay3nM4X7dBS/oKDBBp0VqBBZwUadFY/obf3S38EGnRWoEFnBRp0VqBBZwUadFagQWfVH3q9PbtUTgN6ykCDrqYBPWWgQbeccX3cawMN2tcBGvTEgQZdTQP6S1YH6Czo8QMNupoG9JSBBt1yhtUBOgt6/ECDrqYBPWWgQbecYXWAzoIeP9Cgq2lGhxZo0AcINOisQIPOCjTorECDzqoZWn0DDTor0KCzAg06K9A79QGp45XAWfKYjgAAAABJRU5ErkJggg==', 'base64'), id: id(51) }
export const back = { side: 'NationalCardBack', name: 'synthetic-back.png', mimeType, buffer: Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAHgAAABICAIAAACyfKYoAAAA20lEQVR4nO3WsQ3CMBRF0WxCQ5M1qNkA0dBnQHZhB1ZgASiMrHz75Uh3AP9TWG85rRft0FL+goMEGnRWoEFnBRp0Vj+hn++X/gg06KxAg84KNOisQIPOCjTorECDzqo/9Hm7damcBvSUgQZdTQN6ykCDbjnj+rjXBhq0rwM06IkDDbqaBvSXrA7QWdDjBxp0NQ3oKQMNuuUMqwN0FvT4gQZdTQN6ykCDbjnD6gCdBT1+oEFX04wOLdCgDxBo0FmBBp0VaNBZgQadVTO0+gYadFagQWcFGnRWoHfqA6oyabH6Ok7xAAAAAElFTkSuQmCC', 'base64'), id: id(52) }
export const replacement = { side: front.side, name: 'synthetic-front-replacement.png', mimeType, buffer: Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAHgAAABICAIAAACyfKYoAAAA2klEQVR4nO3WsQ3CMBRF0WxCzRqp6aloWJA6s8AOrMACUBhZ+fbLke4A/qew3nI6r9qhpfwFBwk06KxAg84KNOisfkJv75f+CDTorECDzgo06KxAg84KNOisQIPOqj/083HtUjkN6CkDDbqaBvSUgQbdcsblfqsNNGhfB2jQEwcadDUN6C9ZHaCzoMcPNOhqGtBTBhp0yxlWB+gs6PEDDbqaBvSUgQbdcobVAToLevxAg66mGR1aoEEfINCgswINOivQoLMCDTqrZmj1DTTorECDzgo06KxA79QHRglI3lTFBAMAAAAASUVORK5CYII=', 'base64'), id: id(53) }

const samples = [front, back, replacement]
type Sample = typeof front
const application = { id: id(50), applicationVersion: 1, version: 3, customerVisibleMessage: null, decidedAt: null }
const submitted = { ...application, status: 'UnderReview', submittedAt: '2026-12-26T06:00:00Z', documents: [] }
export const followUpReference = id(55)
const previous = { trackingReference: id(54), applicationId: application.id, version: application.version,
  status: 'Resolved', createdAt: '2026-12-26T07:00:00Z', resolvedAt: '2026-12-26T09:00:00Z' }
const created = { ...previous, trackingReference: followUpReference, status: 'Open', createdAt: instant, resolvedAt: null }

async function selectedSample(request: BrowserRequest) {
  const contentType = request.headers()['content-type']
  const bytes = request.postDataBuffer()
  if (!contentType?.startsWith('multipart/form-data; boundary=') || !bytes || bytes.length > 4096) return
  try {
    const form = await new Request(request.url(), { method: 'POST', headers: { 'content-type': contentType },
      body: Uint8Array.from(bytes) }).formData()
    const file = form.get('file')
    if ([...form.keys()].length !== 2 || !(file instanceof File) || file.type !== mimeType) return
    const sample = samples.find(item => item.side === form.get('documentType') && item.name === file.name)
    return sample && sample.buffer.equals(Buffer.from(await file.arrayBuffer())) ? sample : undefined
  } catch {
    return undefined
  }
}

export function kycFixture(scenario: 'upload' | 'follow-up') {
  const isUpload = scenario === 'upload'
  const accepted: Sample[] = []
  const uploaded = new Set<Sample>()
  const attempts: string[] = []
  let followUpCreated = false
  let releaseFirstUpload = () => {}
  const gate = new Promise<void>(resolve => { releaseFirstUpload = resolve })
  const evidence = (sample: Sample) => ({ id: sample.id, documentType: sample.side, reviewStatus: 'Pending',
    reviewReason: null, uploadedAt: instant, version: 1 })

  return {
    responses: customer(false),
    attempts,
    releaseFirstUpload,
    allowsPost: (endpoint: string) => endpoint === (isUpload ? documentsPath : followUpPath),
    read(endpoint: string) {
      if (endpoint === csrfPath) return { json: { token: csrf } }
      if (endpoint === me) return { json: { ...customerDetails(false), kycStatus: isUpload ? 'Draft' : 'UnderReview',
        onboarding: { percentage: isUpload ? (accepted.length === 2 ? 80 : 60) : 90,
          nextAction: isUpload ? (accepted.length === 2 ? 'Submit' : 'UploadDocuments') : 'WaitForReview', missingFields: [] } } }
      if (endpoint === kycPath) return { json: isUpload ? { ...application, status: 'Draft', submittedAt: null,
        documents: accepted.map(evidence) } : submitted }
      if (!isUpload && endpoint === `${kycPath}/history`) return { json: [submitted] }
      if (!isUpload && endpoint === followUpPath) return { json: followUpCreated ? [created, previous] : [previous] }
      // Old preview reads may overlap a replacement while the application refreshes.
      const sample = [...uploaded].find(item => endpoint === `${documentsPath}/${item.id}`)
      if (sample) return { body: sample.buffer, contentType: mimeType }
    },
    async post(endpoint: string, request: BrowserRequest) {
      if (request.headers()['x-csrf-token'] !== csrf) return
      if (isUpload && endpoint === documentsPath) {
        const sample = await selectedSample(request)
        if (!sample) return
        attempts.push(sample.name)
        if (attempts.length === 1 && sample === front) {
          await gate
          return { status: 400, json: { code: 'document.invalid_image' } }
        }
        const index = accepted.findIndex(item => item.side === sample.side)
        if (index >= 0) accepted.splice(index, 1, sample)
        else accepted.push(sample)
        uploaded.add(sample)
        return { status: 201, json: evidence(sample) }
      }
      if (!isUpload && endpoint === followUpPath) {
        try {
          const payload = JSON.parse(request.postData() ?? '')
          if (!payload || Object.keys(payload).length !== 2 || payload.applicationId !== application.id ||
            payload.version !== application.version) return
          if (followUpCreated) return { status: 409, json: { code: 'kyc.follow_up_open' } }
          followUpCreated = true
          return { status: 201, json: created }
        } catch { return undefined }
      }
    },
  }
}

export type KycFixture = ReturnType<typeof kycFixture>
