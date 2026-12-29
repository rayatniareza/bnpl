import { ApiError, appApiTarget, createSessionClient } from '@ry/api-client'
import { createContext, useContext } from 'react'
import { useQuery } from '@tanstack/react-query'

export const api = createSessionClient('merchant', appApiTarget(import.meta.env))
export const auth = '/api/v1/auth/merchant'
export const root = '/api/v1/merchant'

export type Identity = { id: string; username: string; sessionId: string; expiresAt: string; mustChangePassword: boolean }
export type Session = { id: string; current: boolean; device: string; lastSeenAt: string; expiresAt: string; ipAddress: string | null }
export type Membership = { merchantId: string; merchantNumber: string; displayName: string; role: string; branchId: string | null; status: string; merchantStatus: string; permissions: string[] }
export type Profile = {
  id: string; legalName: string; displayName: string; merchantNumber: string; merchantType: string; businessChannel: string;
  status: string; verificationStatus: string; representativeName: string; representativeMobile: string;
  contactMobile: string | null; contactPhone: string | null; email: string | null; website: string | null;
  province: string; city: string; postalCode: string | null; address: string; version: number;
}
export type Branch = {
  id: string; branchCode: string; branchName: string; branchType: string; managerName: string | null; mobile: string | null;
  phone: string | null; province: string | null; city: string | null; address: string | null; postalCode: string | null;
  isMainBranch: boolean; status: string; version: number;
}
export type Terminal = { id: string; branchId: string; branchName?: string; terminalCode?: string; terminalNumber?: string; terminalName: string; terminalType: string; allowedOrigins: string[]; status: string }
export type MerchantDocument = { id: string; documentType: string; contentType: string; sizeBytes: number; uploadedAt: string; reviewStatus: string; version: number }
export type Contract = {
  id: string; contractNumber: string; status: string; effectiveFrom: string; effectiveTo: string | null;
  commissionPolicy: { percentageBasisPoints: number; fixedAmountRial: string; minimumCommissionRial: string | null; maximumCommissionRial: string | null };
  settlementPolicy: { settlementFrequency: string; settlementDelayDays: number | null; settlementDayOfWeek: number | string | null; settlementDayOfMonth: number | null; minimumSettlementAmountRial: string; settlementCalendarPolicy: string | null };
}
export type BankAccount = { id: string; accountHolderName: string; bankName: string; iban: string; accountNumber: string | null; verificationStatus: string; isPrimary: boolean; requestedPrimary: boolean; reviewedAt: string | null }
export type User = { id: string; identityId: string; role: string; branchId: string | null; status: string; version: number; username: string | null; displayName: string | null }

export const MerchantContext = createContext<Membership | null>(null)
export const useMerchant = () => useContext(MerchantContext)!
export const MerchantIdentityContext = createContext<Identity | null>(null)
export const useMerchantIdentity = () => useContext(MerchantIdentityContext)!
export const can = (membership: Membership, action: string) => membership.permissions.includes(`merchant.${action}`)
export const canWrite = (membership: Membership, action: string) => can(membership, action) && !['Suspended', 'Closed'].includes(membership.merchantStatus)
export const hasMerchantWideOwnership = (membership: Membership) => membership.role === 'MerchantOwner' && membership.branchId === null
export const canCreateOrder = (membership: Membership) => membership.merchantStatus === 'Active' && ['MerchantOwner', 'MerchantManager', 'BranchManager', 'Cashier'].includes(membership.role)

export function merchantPath(merchantId: string, resource: string, filters?: Record<string, string>) {
  return `${root}/${resource}?${new URLSearchParams({ ...filters, merchantId })}`
}

export function useMerchantQuery<T>(resource: string, enabled = true, filters?: Record<string, string>) {
  const { merchantId } = useMerchant()
  const path = merchantPath(merchantId, resource, filters)
  return useQuery({ queryKey: [path], queryFn: ({ signal }) => api.get<T>(path, signal), enabled })
}

export function message(error: unknown) {
  if (error instanceof ApiError) {
    if (error.kind === 'network' || error.kind === 'timeout') return 'ارتباط با رای برقرار نشد. اتصال اینترنت خود را بررسی کنید.'
    if (error.status === 401) return 'نام کاربری یا رمز عبور درست نیست یا نشست پایان یافته است.'
    if (error.status === 403) return 'اجازه دسترسی به این بخش را ندارید.'
    if (error.status === 404) return 'اطلاعات درخواستی در دسترس نیست.'
    if (error.status === 409) return 'اطلاعات تغییر کرده یا انجام این کار ممکن نیست. پس از تازه‌سازی دوباره تلاش کنید.'
    if (error.status === 429) return 'تعداد تلاش‌ها بیش از حد مجاز است. کمی صبر کنید و دوباره تلاش کنید.'
    if (error.status === 413 || error.problem?.code === 'document.too_large') return 'حجم تصویر بیش از حد مجاز است.'
    if (error.problem?.code === 'document.invalid_image' || error.problem?.code === 'document.unsupported_type') return 'تصویر باید سالم و در قالب JPEG یا PNG باشد.'
    if (error.problem?.code === 'identity.password_invalid') return 'رمز تازه باید شرایط اعلام‌شده را داشته باشد.'
    if (error.status === 400) return 'اطلاعات واردشده را بررسی کنید و دوباره تلاش کنید.'
  }
  return 'درخواست انجام نشد. دوباره تلاش کنید.'
}
