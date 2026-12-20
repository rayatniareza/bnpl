import { useEffect, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { latinDigits } from '@ry/localization'
import {
  Alert,
  Badge,
  Button,
  Card,
  Checkbox,
  EmptyState,
  Input,
  MoneyDisplay,
  Select,
  Table,
  Textarea,
} from '@ry/ui'
import { z } from 'zod'
import {
  admin,
  api,
  Confirm,
  date,
  errorText,
  FormValidation,
  Listing,
  Resource,
  useStaff,
  type Page,
} from './common'

export const statusLabels: Record<string, string> = {
  Active: 'فعال',
  Draft: 'پیش‌نویس',
  Suspended: 'تعلیق شده',
  Rejected: 'رد شده',
  Pending: 'در انتظار بررسی',
  PendingVerification: 'در انتظار اعتبارسنجی',
  Submitted: 'ارسال شده',
  Verified: 'اعتبارسنجی شده',
  Approved: 'تأیید شده',
  Expired: 'منقضی',
  Terminated: 'خاتمه‌یافته',
  Replaced: 'جایگزین شده',
  PendingReview: 'در انتظار بررسی',
  PendingConfirmation: 'در انتظار تأیید',
  Confirmed: 'تأیید شده',
  Declined: 'نپذیرفته',
  Disputed: 'مغایرت‌دار',
  Inactive: 'غیرفعال',
  Ended: 'خاتمه‌یافته',
  Preview: 'پیش‌نمایش',
  Linked: 'متصل',
  Unlinked: 'بدون اتصال',
  Individual: 'شخص حقیقی',
  LegalEntity: 'شخص حقوقی',
  Physical: 'حضوری',
  Online: 'آنلاین',
  Hybrid: 'ترکیبی',
  Daily: 'روزانه',
  Weekly: 'هفتگی',
  Monthly: 'ماهانه',
  PendingApproval: 'در انتظار تأیید',
  Closed: 'بسته‌شده',
  Invited: 'دعوت‌شده',
  PendingCustomerConfirmation: 'در انتظار تأیید مشتری',
  Conflict: 'مغایرت‌دار',
}
export function Status({ value }: { value?: string }) {
  if (!value) return '—'
  const tone = ['Active', 'Approved', 'Verified', 'Confirmed'].includes(value)
    ? 'success'
    : ['Rejected', 'Suspended', 'Disputed', 'Declined'].includes(value)
      ? 'danger'
      : 'neutral'
  return (
    <Badge tone={tone}>
      <bdi>{statusLabels[value] ?? value}</bdi>
    </Badge>
  )
}
export function price(value?: string | null) {
  return value == null ? '—' : <MoneyDisplay value={{ amountRial: value, currency: 'IRR' }} />
}
export function DetailLink({ path, id }: { path: string; id: string }) {
  return (
    <Button variant="outline" asChild>
      <Link to={`/${path}/${id}`}>جزئیات</Link>
    </Button>
  )
}
export function Options({ options }: { options: readonly (string | [string, string])[] }) {
  return options.map((option) => {
    const [value, label] =
      typeof option === 'string' ? [option, statusLabels[option] ?? option] : option
    return (
      <option key={value} value={value}>
        {label}
      </option>
    )
  })
}
export function Filters({
  statuses,
  sorts = [['createdAt', 'تاریخ ثبت']],
}: {
  statuses: string[]
  sorts?: [string, string][]
}) {
  return (
    <>
      {!!statuses.length && (
        <Select name="status" label="وضعیت">
          <option value="">همه</option>
          <Options options={statuses} />
        </Select>
      )}
      <Select name="sort" label="مرتب‌سازی">
        <Options options={sorts} />
      </Select>
      <Select name="direction" label="ترتیب">
        <option value="desc">نزولی</option>
        <option value="asc">صعودی</option>
      </Select>
    </>
  )
}
export type Entity = { id: string; status?: string; version?: string | number; createdAt?: string }
export type RecordView = Entity & Record<string, unknown>
export const text = (value: unknown) =>
  typeof value === 'string' || typeof value === 'number' ? String(value) : ''
export const field = (
  name: string,
  label: string,
  required = false,
  kind?: Field['kind'],
): Field => ({ name, label, required, kind })
export const choice = (
  name: string,
  label: string,
  options: Field['options'],
  required = true,
): Field => ({ name, label, options, required })
export const refs = (items: RecordView[], label: string): [string, string][] =>
  items.map((item) => [item.id, text(item[label])])
export function WithOptions({
  path,
  name,
  children,
}: {
  path: string
  name: string
  children: (options: [string, string][]) => ReactNode
}) {
  return (
    <Resource<RecordView[] | Page<RecordView>> path={path}>
      {(data) => children(refs(Array.isArray(data) ? data : data.items, name))}
    </Resource>
  )
}
export type Field = {
  name: string
  label: string
  kind?: 'text' | 'date' | 'integer' | 'rial' | 'email' | 'url' | 'password' | 'check' | 'long'
  options?: (string | [string, string])[]
  required?: boolean
  length?: number
  placeholder?: string
}
type Values = Record<string, unknown>
const integer = z
  .string()
  .regex(/^\d+$/)
  .transform(Number)
  .pipe(z.number().int().nonnegative().max(2147483647))
const rial = z
  .string()
  .regex(/^\d{1,19}$/)
  .transform(BigInt)
  .pipe(z.bigint().max(9223372036854775807n))
  .transform(String)
export function fieldValues(fields: Field[], form: FormData) {
  return Object.fromEntries(
    fields.map(({ name, label, kind, required }) => {
      if (kind === 'check') return [name, form.has(name)]
      const raw = String(form.get(name) ?? '').trim()
      if (!raw && !required) return [name, null]
      if (kind === 'integer' || kind === 'rial') {
        const parsed = (kind === 'integer' ? integer : rial).safeParse(latinDigits(raw))
        if (!parsed.success)
          throw new FormValidation(`مقدار «${label}» باید یک عدد صحیح معتبر باشد.`)
        return [name, parsed.data]
      }
      return [name, kind === 'password' ? form.get(name) : raw]
    }),
  )
}
export function Fields({ fields, values = {} }: { fields: Field[]; values?: Values }) {
  return (
    <div className="bo-fields">
      {fields.map(({ name, label, kind = 'text', options, required, length, placeholder }) => {
        const value =
          typeof values[name] === 'string' || typeof values[name] === 'number'
            ? String(values[name])
            : ''
        if (kind === 'check')
          return (
            <Checkbox key={name} name={name} label={label} defaultChecked={values[name] === true} />
          )
        if (options)
          return (
            <Select key={name} name={name} label={label} required={required} defaultValue={value}>
              <option value="">انتخاب کنید</option>
              <Options options={options} />
            </Select>
          )
        if (kind === 'long')
          return (
            <Textarea
              key={name}
              name={name}
              label={label}
              required={required}
              maxLength={length ?? 500}
              defaultValue={value}
            />
          )
        return (
          <Input
            key={name}
            name={name}
            label={kind === 'rial' ? `${label} (ریال)` : label}
            type={['date', 'email', 'url', 'password'].includes(kind) ? kind : 'text'}
            dir={
              ['date', 'email', 'url', 'password', 'integer', 'rial'].includes(kind)
                ? 'ltr'
                : undefined
            }
            inputMode={['integer', 'rial'].includes(kind) ? 'numeric' : undefined}
            autoComplete={kind === 'password' ? 'new-password' : 'off'}
            required={required}
            minLength={kind === 'password' ? 12 : undefined}
            maxLength={length ?? 200}
            placeholder={placeholder}
            defaultValue={kind === 'date' ? value.slice(0, 10) : value}
          />
        )
      })}
    </div>
  )
}
export function Editor({
  title,
  testId,
  fields,
  values,
  path,
  item,
  encode,
  reason,
  children,
}: {
  title: string
  testId?: string
  fields: Field[]
  values?: Values
  path: string
  item?: Entity
  encode?: (value: Values, form: FormData) => Values
  reason?: boolean
  children?: ReactNode
}) {
  return (
    <Confirm
      testId={testId}
      title={title}
      reason={reason}
      run={(form) => {
        const raw = fieldValues(fields, form)
        const body = {
          ...(encode ? encode(raw, form) : raw),
          ...(item ? { version: item.version } : {}),
          ...(reason ? { reason: form.get('reason') } : {}),
        }
        return item ? api.put(`${path}/${item.id}`, body) : api.post(path, body)
      }}
    >
      <Fields fields={fields} values={values ?? item} />
      {children}
    </Confirm>
  )
}

export type Transition = {
  action: string
  label: string
  permission: string
  from?: string[]
  reason?: boolean
  testId?: string
}
export function Actions({
  path,
  item,
  transitions,
}: {
  path: string
  item: Entity
  transitions: Transition[]
}) {
  const { can } = useStaff()
  return transitions
    .filter(
      ({ permission, from }) => can(permission) && (!from || from.includes(item.status ?? '')),
    )
    .map(({ action, label, reason, testId }) => (
      <Confirm
        key={action}
        testId={testId}
        title={label}
        reason={reason}
        danger={reason}
        run={(form) =>
          api.post(`${path}/${action}`, {
            reason: reason ? String(form.get('reason')).trim() : undefined,
            version: item.version,
          })
        }
      />
    ))
}

export function ChildListing<T extends Entity>({
  path,
  title,
  headers,
  cells,
  extra,
  status = (item) => item.status,
  label,
  statuses = [],
  paged = false,
  sorts,
}: {
  path: string
  title: string
  headers: string[]
  cells: (item: T) => ReactNode[]
  extra?: ReactNode
  status?: (item: T) => string | undefined
  label: (item: T) => string
  statuses?: string[]
  paged?: boolean
  sorts?: [string, string][]
}) {
  if (paged)
    return (
      <Listing<T>
        path={path}
        caption={title}
        headers={headers}
        row={cells}
        extra={extra}
        filters={<Filters statuses={statuses} sorts={sorts} />}
      />
    )
  return (
    <Listing<T>
      path={path}
      caption={title}
      headers={headers}
      row={cells}
      extra={extra}
      filters={
        <Filters
          statuses={statuses}
          sorts={[
            ['name', 'نام / شناسه'],
            ['createdAt', 'تاریخ ثبت'],
          ]}
        />
      }
      submit={async (params, page) => {
        const data = await api.get<T[] | Page<T>>(path)
        const terms = params.search?.toLocaleLowerCase('fa-IR') ?? ''
        const items = (Array.isArray(data) ? data : data.items)
          .filter(
            (item) =>
              (!params.status || status(item) === params.status) &&
              latinDigits(label(item)).toLocaleLowerCase('fa-IR').includes(terms),
          )
          .sort((a, b) => {
            const order =
              (params.sort === 'createdAt'
                ? (a.createdAt ?? '').localeCompare(b.createdAt ?? '')
                : label(a).localeCompare(label(b), 'fa-IR')) || a.id.localeCompare(b.id)
            return params.direction === 'desc' ? -order : order
          })
        return {
          items: items.slice((page - 1) * 20, page * 20),
          total: items.length,
          page,
          pageSize: 20,
        }
      }}
    />
  )
}

export function MetricsGrid({ path, metrics }: { path: string; metrics: [string, string][] }) {
  return (
    <Resource<Record<string, number>> path={path}>
      {(data) => (
        <div className="bo-metrics">
          {metrics.map(([key, title]) => (
            <Card key={key} className="stack">
              <span>{title}</span>
              <strong>{data[key]?.toLocaleString('fa-IR') ?? '—'}</strong>
            </Card>
          ))}
        </div>
      )}
    </Resource>
  )
}

type AuditEntry = Entity & {
  occurredAt?: string
  occurredAtUtc?: string
  action: string
  actorType?: string
  actorId?: string
  reasonCode?: string
  outcome?: string
}
export function ActivityLog({ id, module, path }: { id: string; module: string; path?: string }) {
  const { can } = useStaff()
  const [page, setPage] = useState(1)
  if (!path && !can('audit.read')) return <Alert>اجازه مشاهده تاریخچه را ندارید.</Alert>
  const params = new URLSearchParams({ module, targetId: id, page: String(page), pageSize: '20' })
  return (
    <Resource<Page<AuditEntry> | AuditEntry[]>
      path={path ? `${path}?page=${page}&pageSize=20` : `${admin}/audit-events?${params}`}
    >
      {(result) => {
        const items = Array.isArray(result) ? result : result.items
        return (
          <Card className="stack">
            {items.length ? (
              <Table
                caption="تاریخچه فعالیت‌ها"
                headers={['زمان', 'رویداد', 'عامل', 'نتیجه', 'کد دلیل']}
                rows={items.map((entry) => [
                  date(entry.occurredAt ?? entry.occurredAtUtc),
                  <bdi>{entry.action}</bdi>,
                  <bdi>{entry.actorType ?? entry.actorId ?? '—'}</bdi>,
                  <bdi>{entry.outcome ?? '—'}</bdi>,
                  <bdi>{entry.reasonCode ?? '—'}</bdi>,
                ])}
              />
            ) : (
              <EmptyState title="رویدادی ثبت نشده است">
                فعالیت‌های ثبت‌شده در این بخش نمایش داده می‌شوند.
              </EmptyState>
            )}
            {!Array.isArray(result) && (
              <div className="between">
                <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
                  قبلی
                </Button>
                <Button
                  variant="outline"
                  disabled={page * result.pageSize >= result.total}
                  onClick={() => setPage(page + 1)}
                >
                  بعدی
                </Button>
              </div>
            )}
          </Card>
        )
      }}
    </Resource>
  )
}

export function PrivateBlob({
  path,
  filename,
  label,
  testId,
}: {
  path: string
  filename?: string
  label: string
  testId?: string
}) {
  const [preview, setPreview] = useState<Blob>()
  const [url, setUrl] = useState<string>()
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    if (!preview) return
    const objectUrl = URL.createObjectURL(preview)
    setUrl(objectUrl)
    return () => URL.revokeObjectURL(objectUrl)
  }, [preview])
  return (
    <div className="stack">
      <Button
        data-testid={testId}
        variant="outline"
        disabled={busy}
        onClick={async () => {
          if (preview) {
            setPreview(undefined)
            setUrl(undefined)
            return
          }
          setBusy(true)
          setError('')
          try {
            const blob = await api.blob(path)
            if (!filename) {
              if (!['image/png', 'image/jpeg'].includes(blob.type))
                throw new Error('Unsupported document type')
              setPreview(blob)
            } else {
              const href = URL.createObjectURL(blob)
              const link = document.createElement('a')
              link.href = href
              link.download = filename
              link.click()
              setTimeout(() => URL.revokeObjectURL(href), 1000)
            }
          } catch (e) {
            setError(errorText(e))
          } finally {
            setBusy(false)
          }
        }}
      >
        {busy ? 'در حال دریافت…' : preview ? 'بستن تصویر' : label}
      </Button>
      {url && <img className="bo-document" src={url} alt={label} />}
      {error && <Alert tone="danger">{error}</Alert>}
    </div>
  )
}
