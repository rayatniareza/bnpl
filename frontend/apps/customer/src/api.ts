import { ApiError, appApiTarget, createSessionClient } from '@ry/api-client'
import { useQuery } from '@tanstack/react-query'

export const api = createSessionClient('customer', appApiTarget(import.meta.env))
export const auth = '/api/v1/auth/customer'
export const me = '/api/v1/customers/me'
export type Identity = { id: string; sessionId: string; expiresAt: string }
export type Session = {
  id: string
  current: boolean
  device: string
  ipAddress: string | null
  createdAt: string
  lastSeenAt: string
  expiresAt: string
}
export type Challenge = { challengeId: string; expiresAt: string; resendAfterSeconds: number; codeLength?: number; mockDelivery?: boolean }
export type NextAction = 'CompleteProfile' | 'StartKyc' | 'UploadDocuments' | 'Submit' | 'WaitForReview' | 'Revise' | 'Completed'
export type KycStatus = 'NotStarted' | 'Draft' | 'Submitted' | 'UnderReview' | 'Approved' | 'Rejected' | 'ChangesRequested'
export type Customer = {
  customerNumber: string
  mobile: string
  firstName: string | null
  lastName: string | null
  nationalId: string | null
  birthDate: string | null
  email: string | null
  province: string | null
  city: string | null
  address: string | null
  postalCode: string | null
  status: 'PendingOnboarding' | 'Active' | 'Suspended'
  kycStatus: KycStatus
  version: number
  onboarding: { percentage: number; nextAction: NextAction; missingFields: string[] }
}
export type Side = 'NationalCardFront' | 'NationalCardBack'
export type Evidence = {
  id: string
  documentType: Side
  reviewStatus: 'Pending' | 'Approved' | 'Rejected' | 'ReplacementRequested'
  reviewReason: string | null
  uploadedAt: string
  version: number
}
export type Application = {
  id: string | null
  status: KycStatus
  applicationVersion: number
  submittedAt: string | null
  decidedAt: string | null
  customerVisibleMessage: string | null
  documents: Evidence[]
}

export function usePrivate<T>(path: string) {
  return useQuery({
    queryKey: ['customer', path],
    queryFn: ({ signal }) => api.get<T>(path, signal),
    staleTime: 0,
    gcTime: 0,
    networkMode: 'always',
  })
}

const messages: Record<string, string> = {
  'otp.invalid': 'کد تأیید درست نیست یا دیگر قابل استفاده نیست.',
  'otp.expired': 'زمان اعتبار کد تمام شده است. کد تازه بگیرید.',
  'otp.unavailable': 'ارسال پیامک در حال حاضر امکان‌پذیر نیست.',
  'document.too_large': 'حجم تصویر بیش از حد مجاز است.',
  'document.invalid_image': 'تصویر خوانا نیست. یک تصویر سالم انتخاب کنید.',
  'document.invalid_file_name': 'نام فایل مجاز نیست. نام ساده‌تری انتخاب کنید.',
  'document.unsupported_type': 'تصویر باید با قالب JPEG یا PNG باشد.',
}
export function message(error: unknown) {
  if (error instanceof ApiError) {
    const known = messages[error.problem?.code ?? '']
    if (known) return known
    if (error.status === 429) return 'تعداد درخواست‌ها بیش از حد مجاز است. کمی صبر کنید.'
    if (error.status === 409) return 'اطلاعات تغییر کرده یا انجام این کار ممکن نیست. صفحه را تازه کنید.'
    if (error.status === 400) return 'اطلاعات واردشده را بررسی کنید و دوباره تلاش کنید.'
    if (error.status === 403) return 'اجازه انجام این کار را ندارید.'
    if (error.status === 413) return messages['document.too_large']!
    if (error.kind === 'network' || error.kind === 'timeout') return 'ارتباط با رای برقرار نشد. اتصال اینترنت را بررسی کنید.'
  }
  return 'درخواست انجام نشد. دوباره تلاش کنید.'
}
