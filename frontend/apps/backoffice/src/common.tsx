import { createContext, useContext, useState, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, appApiTarget, createSessionClient } from '@ry/api-client'
import { jalali, latinDigits } from '@ry/localization'
import {
  Alert,
  Button,
  Card,
  Dialog,
  EmptyState,
  ErrorState,
  Input,
  Spinner,
  Table,
  Textarea,
} from '@ry/ui'

export const api = createSessionClient('admin', appApiTarget(import.meta.env))
export const admin = '/api/v1/admin'
export const auth = '/api/v1/auth/admin'
export type Session = {
  id: string
  username: string
  sessionId: string
  permissions: string[]
  roles: string[]
  mustChangePassword: boolean
  expiresAt: string
}
export const Staff = createContext<Session | null>(null)
export function useStaff() {
  const staff = useContext(Staff)!
  return { ...staff, can: (permission: string) => staff.permissions.includes(permission) }
}
export class FormValidation extends Error {}
export function errorText(error: unknown) {
  if (error instanceof FormValidation) return error.message
  if (error instanceof ApiError) {
    if (error.problem?.code === 'identity.last_super_admin')
      return 'حساب آخرین مدیر کل فعال را نمی‌توان غیرفعال کرد.'
    if (error.problem?.code === 'identity.password_invalid')
      return 'رمز عبور با الزامات امنیتی سازگار نیست.'
    if (error.problem?.code === 'kyc.identity_conflict')
      return 'این هویت قبلاً برای حساب دیگری تأیید شده است.'
    switch (error.status) {
      case 400:
        return 'اطلاعات واردشده معتبر نیست. موارد خواسته‌شده را بررسی کنید.'
      case 401:
        return 'نشست شما پایان یافته است. دوباره وارد شوید.'
      case 403:
        return 'اجازه دسترسی به این بخش را ندارید.'
      case 404:
        return 'موردی با این شناسه پیدا نشد.'
      case 409:
        return 'اطلاعات تغییر کرده یا این عملیات مجاز نیست. صفحه را تازه کنید.'
      case 410:
        return 'مهلت پیش‌نمایش پایان یافته است. فایل را دوباره بارگذاری کنید.'
      case 413:
        return 'اندازه فایل بیش از حد مجاز است.'
      case 429:
        return 'تعداد تلاش‌ها بیش از حد مجاز است. کمی بعد دوباره تلاش کنید.'
    }
  }
  return 'ارتباط با سامانه برقرار نشد. دوباره تلاش کنید.'
}
export function date(value?: string | null) {
  if (!value) return '—'
  const d = new Date(value)
  return (
    jalali(d) +
    (value.includes('T')
      ? '، ' +
        d.toLocaleTimeString('fa-IR', {
          timeZone: 'Asia/Tehran',
          hour: '2-digit',
          minute: '2-digit',
        })
      : '')
  )
}
export function Facts({ values }: { values: Record<string, ReactNode> }) {
  return (
    <dl className="details">
      {Object.entries(values).map(([label, value]) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>
            <bdi>{value || '—'}</bdi>
          </dd>
        </div>
      ))}
    </dl>
  )
}
export function Resource<T>({
  path,
  children,
  load,
  revision,
}: {
  path: string
  children: (data: T) => ReactNode
  load?: () => Promise<T>
  revision?: number
}) {
  const { sessionId } = useStaff()
  const query = useQuery({
    queryKey: ['private', sessionId, path, revision],
    queryFn: ({ signal }) => (load ? load() : api.get<T>(path, signal)),
    retry: false,
    staleTime: 0,
    gcTime: 0,
    refetchOnWindowFocus: false,
  })
  if (query.isPending) return <Spinner />
  if (query.isError) return <ErrorState message={errorText(query.error)} retry={query.refetch} />
  return children(query.data)
}
export type Page<T> = { items: T[]; page: number; pageSize: number; total: number }
export function Listing<T>({
  path,
  caption,
  filters,
  headers,
  row,
  search,
  submit,
  extra,
}: {
  path: string
  caption: string
  filters?: ReactNode
  headers: string[]
  row: (item: T) => ReactNode[]
  search?: string | false
  submit?: (params: Record<string, string>, page: number) => Promise<Page<T>>
  extra?: ReactNode
}) {
  const [params, setParams] = useState<Record<string, string>>({})
  const [page, setPage] = useState(1)
  const [revision, update] = useState(0)
  const query = new URLSearchParams({ ...params, page: String(page), pageSize: '20' })
  return (
    <>
      {(search !== false || filters) && (
        <Card>
          <form
            className="bo-fields"
            autoComplete="off"
            onSubmit={(event) => {
              event.preventDefault()
              const entries: Record<string, string> = {}
              new FormData(event.currentTarget).forEach((value, key) => {
                const text = String(value).trim()
                if (text) entries[key] = latinDigits(text)
              })
              setPage(1)
              setParams(entries)
              update((v) => v + 1)
            }}
          >
            {search !== false && (
              <Input name="search" label={search ?? 'جست‌وجو'} maxLength={100} />
            )}
            {filters}
            <Button type="submit">جست‌وجو</Button>
          </form>
        </Card>
      )}
      {extra}
      <Resource<Page<T>>
        path={`${path}${path.includes('?') ? '&' : '?'}${submit ? `page=${page}` : query}`}
        revision={revision}
        load={submit ? () => submit(params, page) : undefined}
      >
        {(data) => (
          <Card className="stack">
            {data.items.length ? (
              <Table caption={caption} headers={headers} rows={data.items.map(row)} />
            ) : (
              <EmptyState title="نتیجه‌ای پیدا نشد">
                عبارت جست‌وجو یا فیلترها را تغییر دهید.
              </EmptyState>
            )}
            <div className="between">
              <Button variant="outline" disabled={page <= 1} onClick={() => setPage(page - 1)}>
                قبلی
              </Button>
              <span aria-live="polite">
                صفحه {page.toLocaleString('fa-IR')} · {data.total.toLocaleString('fa-IR')} مورد
              </span>
              <Button
                variant="outline"
                disabled={page * data.pageSize >= data.total}
                onClick={() => setPage(page + 1)}
              >
                بعدی
              </Button>
            </div>
          </Card>
        )}
      </Resource>
    </>
  )
}
export function Confirm({
  title,
  children,
  run,
  reason = false,
  danger = false,
  disabled = false,
  testId,
}: {
  title: string
  children?: ReactNode
  run: (form: FormData) => Promise<unknown>
  reason?: boolean
  danger?: boolean
  disabled?: boolean
  testId?: string
}) {
  const client = useQueryClient()
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [done, setDone] = useState(false)
  return (
    <>
      <Dialog
        title={title}
        open={open}
        onOpenChange={(value) => {
          if (!busy) {
            setOpen(value)
            setError('')
            setDone(false)
          }
        }}
        trigger={
          <Button
            data-testid={testId}
            disabled={disabled || busy}
            variant={danger ? 'danger' : 'outline'}
          >
            {title}
          </Button>
        }
      >
        <form
          className="stack mt-4"
          onSubmit={async (event) => {
            event.preventDefault()
            if (busy) return
            const form = new FormData(event.currentTarget)
            if (reason && !String(form.get('reason') ?? '').trim()) {
              setError('دلیل را وارد کنید.')
              return
            }
            setBusy(true)
            setError('')
            try {
              await run(form)
              await client.invalidateQueries({ queryKey: ['private'] })
              setOpen(false)
              setDone(true)
            } catch (e) {
              setError(errorText(e))
            } finally {
              setBusy(false)
            }
          }}
        >
          {children}
          {reason && <Textarea name="reason" label="دلیل" required maxLength={500} />}
          <p>آیا «{title}» را تأیید می‌کنید؟</p>
          {error && <Alert tone="danger">{error}</Alert>}
          <div className="row">
            <Button
              type="submit"
              disabled={busy || disabled}
              variant={danger ? 'danger' : 'primary'}
            >
              {busy ? 'در حال ثبت…' : 'تأیید'}
            </Button>
            <Button disabled={busy} variant="ghost" onClick={() => setOpen(false)}>
              انصراف
            </Button>
          </div>
        </form>
      </Dialog>
      {done && <span role="status">ثبت شد.</span>}
    </>
  )
}
