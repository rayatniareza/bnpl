import type { ReactNode } from 'react'
import { Badge, ErrorState, Spinner } from '@ry/ui'
import { message } from './api'

const labels: Record<string, string> = {
  Active: 'فعال', Draft: 'پیش‌نویس', Suspended: 'تعلیق‌شده', Approved: 'تأییدشده', Rejected: 'ردشده',
  Expired: 'منقضی', Terminated: 'خاتمه‌یافته', Closed: 'بسته‌شده', PendingApproval: 'در انتظار تأیید',
  Pending: 'در انتظار بررسی', PendingReview: 'در انتظار بررسی', Individual: 'حقیقی', LegalEntity: 'حقوقی',
  Physical: 'حضوری', Online: 'آنلاین', Hybrid: 'ترکیبی', OnlineGateway: 'درگاه اینترنتی', PhysicalPOS: 'پایانه فروشگاهی',
  QR: 'رمزینه', PaymentLink: 'لینک پرداخت', API: 'رابط برنامه‌نویسی', Daily: 'روزانه', Weekly: 'هفتگی', Monthly: 'ماهانه',
  CustomDelay: 'با تأخیر سفارشی', CalendarDays: 'روز تقویمی', BusinessDays: 'روز کاری',
  Saturday: 'شنبه', Sunday: 'یکشنبه', Monday: 'دوشنبه', Tuesday: 'سه‌شنبه', Wednesday: 'چهارشنبه', Thursday: 'پنجشنبه', Friday: 'جمعه',
}
export const label = (value: string) => labels[value] ?? 'نامشخص'
export const Code = ({ children }: { children: ReactNode }) => <bdi dir="ltr">{children}</bdi>
export const Status = ({ value }: { value: string }) => <Badge tone={['Active', 'Approved'].includes(value) ? 'success' : ['Rejected', 'Suspended'].includes(value) ? 'danger' : 'neutral'}>{label(value)}</Badge>

export function Facts({ fields }: { fields: [string, ReactNode][] }) {
  return <dl className="details">{fields.map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value ?? 'ثبت نشده'}</dd></div>)}</dl>
}

export function QueryView<T>({ query, children }: { query: { data?: T; isPending: boolean; isError: boolean; error: unknown; refetch: () => unknown }; children: (data: T) => ReactNode }) {
  if (query.isPending) return <Spinner />
  if (query.isError) return <ErrorState message={message(query.error)} retry={query.refetch} />
  return query.data === undefined ? null : children(query.data)
}
