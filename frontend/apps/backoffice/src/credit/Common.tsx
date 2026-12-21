import { Link } from 'react-router'
import { Badge, Button, EmptyState, Input, Table, Textarea } from '@ry/ui'
import { latinDigits } from '@ry/localization'
import type { ReactNode } from 'react'
import { api, Confirm, FormValidation, useStaff } from '../common'
import { Amount, parseAmount } from '../finance/amount'

export const base = '/api/v1/admin/credit'
export const uuid = /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i
export const field = (form: FormData, name: string) => String(form.get(name) ?? '').trim()
export function rial(form: FormData, name: string, optional = false) {
  const raw = field(form, name)
  if (!raw && optional) return undefined
  const amount = parseAmount(raw, 'IRR')
  if (amount === null || amount <= 0n)
    throw new FormValidation('مبلغ مثبت و معتبر به ریال وارد کنید.')
  return amount.toString()
}
export const money = (value?: string | null) =>
  value == null ? '—' : <Amount value={value} unit="Toman" />
export const labels: Record<string, string> = {
  Draft: 'پیش‌نویس',
  Submitted: 'ثبت شده',
  Assessing: 'در حال ارزیابی',
  PendingReview: 'در انتظار بررسی',
  UnderReview: 'در دست بررسی',
  InformationRequested: 'نیازمند اصلاح',
  Approved: 'تأیید شده',
  Rejected: 'رد شده',
  Activated: 'فعال‌سازی شده',
  Cancelled: 'لغو شده',
  Active: 'فعال',
  Frozen: 'مسدود',
  Suspended: 'معلق',
  Expired: 'منقضی',
  Closed: 'بسته',
  PendingActivation: 'در انتظار فعال‌سازی',
  Retired: 'بازنشسته',
  Pending: 'در انتظار تأیید',
  PendingApproval: 'در انتظار تأیید',
  Captured: 'مصرف شده',
  Released: 'آزاد شده',
  PendingResolution: 'نیازمند بررسی',
  Individual: 'شخصی',
  Corporate: 'سازمانی',
  Welfare: 'رفاهی',
  Both: 'شخصی و سازمانی',
  IncreaseLimit: 'افزایش سقف',
  DecreaseLimit: 'کاهش سقف',
  PayInFour: 'چهار قسط',
  PayInTwo: 'دو قسط',
  PayLater: 'پرداخت بعدی',
  CustomInstallment: 'اقساط سفارشی',
  EligibleForReview: 'واجد شرایط بررسی',
  ManualReviewRequired: 'نیازمند بررسی کارشناس',
  AdditionalInformationRequired: 'نیازمند اطلاعات بیشتر',
  Ineligible: 'فاقد شرایط',
  Pass: 'پذیرفته',
  Fail: 'رد',
  RequiresReview: 'نیازمند بررسی',
  InsufficientData: 'داده ناکافی',
  NotApplicable: 'نامرتبط',
  Monthly: 'ماهانه',
  Weekly: 'هفتگی',
  AtPurchase: 'هنگام خرید',
  NextBillingDate: 'دوره بعد',
}
export const label = (value: string) => labels[value] ?? value
export function State({ value }: { value: string }) {
  return (
    <Badge
      tone={
        ['Active', 'Approved', 'Activated'].includes(value)
          ? 'success'
          : value === 'Rejected'
            ? 'danger'
            : 'neutral'
      }
    >
      {label(value)}
    </Badge>
  )
}
export function Open({ to }: { to: string }) {
  return (
    <Button asChild variant="outline">
      <Link to={to}>جزئیات</Link>
    </Button>
  )
}
export function Results({
  caption,
  headers,
  rows,
}: {
  caption: string
  headers: string[]
  rows: ReactNode[][]
}) {
  return rows.length ? (
    <Table caption={caption} headers={headers} rows={rows} />
  ) : (
    <EmptyState title="موردی پیدا نشد">هنوز داده‌ای برای این بخش ثبت نشده است.</EmptyState>
  )
}

export type CatalogItem = {
  id: string
  code: string
  displayName: string
  description: string
  status: string
}
export type Version = {
  id: string
  versionNumber: number
  status: string
  effectiveFrom: string
  effectiveTo?: string | null
  approvedAt?: string | null
  preparedBy?: string
  submittedBy?: string
}

export function CatalogFields() {
  return (
    <>
      <Input
        name="code"
        label="کد"
        dir="ltr"
        required
        minLength={2}
        maxLength={40}
        pattern={'[A-Za-z0-9][A-Za-z0-9\\-]{1,39}'}
      />
      <Input name="displayName" label="نام نمایشی" required maxLength={120} />
      <Textarea name="description" label="شرح" maxLength={600} />
    </>
  )
}
export function catalogFields(form: FormData) {
  return {
    code: field(form, 'code'),
    displayName: field(form, 'displayName'),
    description: field(form, 'description'),
  }
}

export function EffectiveFields({ version }: { version?: Version }) {
  const utc = (value: string) => new Date(value).toISOString().slice(0, 23)
  return (
    <>
      <Input
        type="datetime-local"
        step="0.001"
        name="effectiveFrom"
        label="آغاز اعتبار (UTC)"
        dir="ltr"
        required
        defaultValue={utc(version?.effectiveFrom ?? new Date().toISOString())}
      />
      <Input
        type="datetime-local"
        step="0.001"
        name="effectiveTo"
        label="پایان اعتبار (UTC، اختیاری)"
        dir="ltr"
        defaultValue={version?.effectiveTo ? utc(version.effectiveTo) : undefined}
      />
    </>
  )
}
export function effectiveFields(form: FormData) {
  const start = new Date(`${field(form, 'effectiveFrom')}Z`)
  const end = field(form, 'effectiveTo') ? new Date(`${field(form, 'effectiveTo')}Z`) : null
  if (!Number.isFinite(+start) || (end && (!Number.isFinite(+end) || end <= start))) {
    throw new FormValidation('زمان پایان باید پس از آغاز اعتبار باشد.')
  }
  return { effectiveFrom: start.toISOString(), effectiveTo: end?.toISOString() ?? null }
}
export function integer(form: FormData, name: string, min: number, max: number) {
  const raw = latinDigits(field(form, name))
  const value = Number(raw)
  if (!/^\d+$/.test(raw) || !Number.isSafeInteger(value) || value < min || value > max) {
    throw new FormValidation('مقادیر عددی را در محدوده مجاز وارد کنید.')
  }
  return value
}

export function identifier(form: FormData, name: string) {
  const id = field(form, name)
  if (!uuid.test(id) || id === '00000000-0000-0000-0000-000000000000')
    throw new FormValidation('شناسه معتبر وارد کنید.')
  return id
}

const actionLabels = {
  submit: 'ارسال برای تأیید',
  approve: 'تأیید نسخه',
  suspend: 'تعلیق',
  resume: 'رفع تعلیق',
  retire: 'بازنشسته کردن',
  expire: 'پایان اعتبار',
}
type CatalogAction = keyof typeof actionLabels

export function CatalogActions({
  path,
  prefix,
  item,
  version,
  allowExpiry,
}: {
  path: string
  prefix: 'product' | 'risk-policy'
  item: CatalogItem
  version?: Version
  allowExpiry?: boolean
}) {
  const staff = useStaff()
  const permission = prefix === 'product' ? 'products' : 'risk.policies'
  const status = version?.status ?? item.status
  const actions: CatalogAction[] = []
  if (version && ['Retired', 'Expired'].includes(item.status)) return null
  if (version && status === 'Draft' && staff.can(`${permission}.manage`)) actions.push('submit')
  if (staff.can(`${permission}.approve`)) {
    if (
      version &&
      status === 'PendingApproval' &&
      version.preparedBy !== staff.id &&
      version.submittedBy !== staff.id
    )
      actions.push('approve')
    if (status === 'Active') actions.push('suspend')
    if (status === 'Suspended') actions.push('resume')
    if (!version && allowExpiry && ['Active', 'Suspended'].includes(status)) actions.push('expire')
    if (
      ['Active', 'Suspended'].includes(status) ||
      (!version && ['Draft', 'PendingApproval', 'Expired'].includes(status))
    )
      actions.push('retire')
  }
  return actions.map((action) => (
    <Confirm
      key={action}
      title={actionLabels[action]}
      testId={version ? `${prefix}-version-${action}-${version.id}` : undefined}
      danger={['suspend', 'retire', 'expire'].includes(action)}
      run={() => api.post(`${path}/${action}`)}
    />
  ))
}
