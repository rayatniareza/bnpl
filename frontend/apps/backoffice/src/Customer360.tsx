import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { Link, useParams } from 'react-router'
import { ticketsPath } from './support/shared'
import { useQuery } from '@tanstack/react-query'
import { z } from 'zod'
import { ApiError } from '@ry/api-client'
import { latinDigits, normalizeMobile } from '@ry/localization'
import { Alert, Button, Card, EmptyState, ErrorState, Input, Select, Spinner, Table } from '@ry/ui'
import { admin, api, date, errorText, Facts, useStaff } from './common'
import { Amount } from './finance/amount'
import { name, Status } from './Reviews'

export const customer360Path = '/crm/customers'
const crm = `${admin}/crm`
const pageSize = 20
const deniedMessage = 'اجازه دسترسی به این بخش را ندارید.'
const unavailableMessage = 'دریافت اطلاعات این بخش در حال حاضر ممکن نیست.'
const uuid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i
const isCustomerId = (id: string) => uuid.test(id) && id !== '00000000-0000-0000-0000-000000000000'
const timestamp = z.iso.datetime({ offset: true })
const candidate = z.object({
  id: z.string().refine(isCustomerId),
  customerNumber: z.string(),
  firstName: z.string().nullable(),
  lastName: z.string().nullable(),
  maskedMobile: z.string(),
  status: z.string(),
})
const lookupPage = z.object({
  items: z.array(candidate), total: z.int().nonnegative(), page: z.int().positive(), pageSize: z.int().positive(),
})
const profile = candidate.extend({ createdAt: timestamp })
const kyc = z.object({ status: z.string(), asOfUtc: timestamp })
const recentTickets = z.object({ items: z.array(z.object({
  id: z.uuid().optional(),
  reference: z.string(), subject: z.string(), status: z.string(), priority: z.string(),
  categoryLabel: z.string(), updatedAt: timestamp,
})).max(5) })
const ticketStates: Record<string, string> = {
  New: 'جدید', Open: 'باز', InProgress: 'در حال رسیدگی', WaitingForCustomer: 'در انتظار مشتری',
  WaitingForInternal: 'در انتظار پیگیری داخلی', Resolved: 'حل‌شده', Closed: 'بسته', Cancelled: 'لغوشده',
}
const ticketPriorities: Record<string, string> = { Low: 'کم', Normal: 'عادی', High: 'زیاد', Urgent: 'فوری' }
const rial = z.object({ amountRial: z.string().regex(/^-?\d+$/), currency: z.literal('IRR') })
const lending = z.object({
  items: z.array(z.object({
    number: z.string(), status: z.string(), maturity: z.iso.date(), outstandingPrincipal: rial,
    installments: z.array(z.object({
      number: z.int(), status: z.string(), dueDate: z.iso.date(), remainingPrincipal: rial,
    })),
  })),
  page: z.int().positive(), hasMore: z.boolean(), asOfUtc: timestamp,
})

function parse<T>(schema: z.ZodType<T>, value: unknown) {
  const result = schema.safeParse(value)
  if (!result.success) throw new ApiError('invalid')
  return result.data
}

function Failure({ error, retry }: { error: unknown; retry: () => void }) {
  const status = error instanceof ApiError ? error.status : undefined
  if (status === 403) return <Alert tone="danger">{deniedMessage}</Alert>
  if (status === 404) return <Alert>موردی در محدوده دسترسی شما پیدا نشد.</Alert>
  if (status === 501) return <Alert>این بخش هنوز پیاده‌سازی نشده است.</Alert>
  if (status === 400 || status === 401) return <ErrorState message={errorText(error)} />
  return <ErrorState message={status === 429 ? errorText(error) : unavailableMessage} retry={retry} />
}

function Paging({ label, page, hasMore, change, total }: {
  label: string
  page: number
  hasMore: boolean
  change: (page: number) => void
  total?: number
}) {
  return (
    <nav className="between" aria-label={label}>
      <Button variant="outline" disabled={page <= 1} onClick={() => change(page - 1)}>قبلی</Button>
      <span aria-live="polite">
        صفحه {page.toLocaleString('fa-IR')}{total === undefined ? '' : ` · ${total.toLocaleString('fa-IR')} مورد`}
      </span>
      <Button variant="outline" disabled={!hasMore} onClick={() => change(page + 1)}>بعدی</Button>
    </nav>
  )
}

type LookupKind = 'customerId' | 'mobile'
type LookupState =
  | { kind: 'idle' | 'pending' }
  | { kind: 'invalid'; message: string }
  | { kind: 'failed'; error: unknown; page: number }
  | { kind: 'ready'; data: z.infer<typeof lookupPage> }

export function Customer360Lookup() {
  const { can, sessionId } = useStaff()
  const [selected, select] = useState<LookupKind>('customerId')
  const mobileAllowed = can('customers.read_sensitive')
  const kind = mobileAllowed ? selected : 'customerId'
  return (
    <Card className="stack">
      <p>برای پشتیبانی، مشتری را با شناسه کامل{mobileAllowed ? ' یا شماره همراه کامل' : ''} جست‌وجو کنید. فقط مشتریان در محدوده دسترسی شما نمایش داده می‌شوند.</p>
      {mobileAllowed && <Select label="روش جست‌وجو" value={kind} onChange={(event) => select(event.target.value === 'mobile' ? 'mobile' : 'customerId')}>
        <option value="customerId">شناسه مشتری</option>
        <option value="mobile">شماره همراه</option>
      </Select>}
      <LookupForm key={`${sessionId}:${kind}:${mobileAllowed}`} kind={kind} canOpen={can('crm.customers.read')} />
    </Card>
  )
}

function LookupForm({ kind, canOpen }: { kind: LookupKind; canOpen: boolean }) {
  const mobile = kind === 'mobile'
  const [state, setState] = useState<LookupState>({ kind: 'idle' })
  const submitted = useRef<string>(null)
  const revision = useRef(0)
  // Session POST does not accept a signal. Discard results from superseded requests or departed pages.
  useEffect(() => () => {
    revision.current++
    submitted.current = null
  }, [])

  async function search(page: number) {
    const term = submitted.current
    if (!term) return
    const request = ++revision.current
    setState({ kind: 'pending' })
    try {
      const result = await api.post<unknown>(`${crm}/customer-lookup`, {
        kind, term, purpose: 'customer_support', page, pageSize,
      })
      if (revision.current === request) setState({ kind: 'ready', data: parse(lookupPage, result) })
    } catch (error) {
      if (revision.current === request) setState({ kind: 'failed', error, page })
    }
  }

  return (
    <>
      <form
        className="bo-fields"
        method="post"
        autoComplete="off"
        onSubmit={(event) => {
          event.preventDefault()
          const value = latinDigits(String(new FormData(event.currentTarget).get('term') ?? '').trim())
          try {
            if (!mobile && !isCustomerId(value)) throw new TypeError()
            submitted.current = mobile ? normalizeMobile(value) : value.toLowerCase()
          } catch {
            revision.current++
            submitted.current = null
            setState({ kind: 'invalid', message: mobile ? 'شماره همراه ایرانی معتبر وارد کنید.' : 'شناسه کامل و معتبر مشتری را وارد کنید.' })
            return
          }
          void search(1)
        }}
      >
        <Input
          name="term"
          label={mobile ? 'شماره همراه کامل' : 'شناسه کامل مشتری'}
          dir="ltr"
          inputMode={mobile ? 'tel' : 'text'}
          autoComplete="off"
          spellCheck={false}
          required
          maxLength={64}
          error={state.kind === 'invalid' ? state.message : undefined}
          onChange={() => {
            revision.current++
            submitted.current = null
            setState({ kind: 'idle' })
          }}
        />
        <Button type="submit" disabled={state.kind === 'pending'}>جست‌وجو</Button>
      </form>
      {state.kind === 'pending' && <Spinner />}
      {state.kind === 'failed' && <>
        <Failure error={state.error} retry={() => void search(state.page)} />
        {state.page > 1 && <Button variant="outline" onClick={() => void search(state.page - 1)}>صفحه قبلی</Button>}
      </>}
      {state.kind === 'ready' && <>
        {state.data.items.length ? (
          <Table caption="نتایج جست‌وجوی مشتری" headers={['شماره مشتری', 'نام مشتری', 'شماره همراه پوشانده‌شده', 'وضعیت', ...(canOpen ? ['پرونده'] : [])]}
            rows={state.data.items.map((row) => [
              <bdi dir="ltr">{row.customerNumber}</bdi>, <bdi>{name(row)}</bdi>,
              <bdi dir="ltr">{row.maskedMobile}</bdi>, <Status value={row.status} />,
              ...(canOpen ? [<Link to={`${customer360Path}/${row.id}`} aria-label={`مشاهده پرونده ${row.customerNumber}`}>مشاهده پرونده</Link>] : []),
            ])} />
        ) : <EmptyState title="نتیجه‌ای پیدا نشد">مشتری منطبقی در محدوده دسترسی شما پیدا نشد.</EmptyState>}
        {(state.data.page > 1 || state.data.total > state.data.pageSize) && <Paging
          label="صفحه‌بندی نتایج جست‌وجو" page={state.data.page} total={state.data.total}
          hasMore={state.data.page * state.data.pageSize < state.data.total} change={(page) => void search(page)} />}
      </>}
    </>
  )
}

function CrmResource<T>({ path, schema, page, onBack, children }: {
  path: string; schema: z.ZodType<T>; page?: number; onBack?: () => void; children: (data: T) => ReactNode
}) {
  const { sessionId } = useStaff()
  const instance = useId()
  const query = useQuery({
    // Each mounted resource has its own identity without putting customer identifiers in the cache key.
    queryKey: ['private', sessionId, 'crm', instance, page],
    queryFn: async ({ signal }) => parse(schema, await api.get<unknown>(path, signal)),
    retry: false, gcTime: 0, staleTime: 0, refetchOnWindowFocus: false, refetchOnReconnect: false,
  })
  if (query.isPending) return <Spinner />
  if (query.isError) return <>
    <Failure error={query.error} retry={() => void query.refetch()} />
    {onBack && <Button variant="outline" onClick={onBack}>صفحه قبلی</Button>}
  </>
  return children(query.data)
}

export function Customer360Profile() {
  const { id } = useParams()
  const { can, sessionId } = useStaff()
  return (
    <>
      {can('crm.customers.lookup') && <Link to={customer360Path}>بازگشت به جست‌وجوی مشتری</Link>}
      {id && isCustomerId(id) ? <Profile key={`${sessionId}:${id}`} id={id.toLowerCase()} /> : <Alert>شناسه مشتری معتبر نیست.</Alert>}
    </>
  )
}

function Profile({ id }: { id: string }) {
  const { can } = useStaff()
  const path = `${crm}/customers/${id}`
  return (
    <CrmResource path={path} schema={profile.refine((customer) => customer.id.toLowerCase() === id)}>
      {(customer) => <>
        <Card className="stack">
          <h2>مشخصات مشتری</h2>
          <Facts values={{
            'شناسه مشتری': <bdi dir="ltr">{customer.id}</bdi>,
            'شماره مشتری': <bdi dir="ltr">{customer.customerNumber}</bdi>,
            'نام مشتری': name(customer),
            'شماره همراه پوشانده‌شده': <bdi dir="ltr">{customer.maskedMobile}</bdi>,
            'وضعیت حساب': <Status value={customer.status} />,
            'زمان ایجاد حساب': <time dateTime={customer.createdAt}>{date(customer.createdAt)}</time>,
          }} />
        </Card>
        <Section title="احراز هویت" allowed={can('customers.kyc.read') && can('crm.customers.kyc_read')}>
          <CrmResource path={`${path}/sections/kyc`} schema={kyc}>
            {(data) => <Facts values={{ 'وضعیت فعلی احراز هویت': <Status value={data.status} />, 'زمان دریافت': <AsOf value={data.asOfUtc} /> }} />}
          </CrmResource>
        </Section>
        <Section title="قراردادهای اقساطی" allowed={can('lending.read') && can('crm.customers.financial_read')}>
          <Lending path={`${path}/sections/lending`} />
        </Section>
        <Section title="درخواست‌های اخیر پشتیبانی" allowed={can('crm.tickets.read')}>
          <div className="actions">
            <Link to={`${ticketsPath}?customerId=${id}`}>همه درخواست‌های این مشتری</Link>
            {can('crm.tickets.create') && <Link to={`${ticketsPath}/new?customerId=${id}`}>ثبت درخواست برای مشتری</Link>}
          </div>
          <CrmResource path={`${path}/sections/tickets`} schema={recentTickets}>
            {({ items }) => items.length ? (
              <Table caption="درخواست‌های اخیر پشتیبانی مشتری" headers={['شماره پیگیری', 'موضوع', 'وضعیت', 'اولویت', 'دسته', 'آخرین فعالیت']}
                rows={items.map((item) => [item.id ? <Link to={`${ticketsPath}/${item.id}`}><bdi dir="ltr">{item.reference}</bdi></Link> : <bdi dir="ltr">{item.reference}</bdi>, <bdi>{item.subject}</bdi>,
                  ticketStates[item.status] ?? item.status, ticketPriorities[item.priority] ?? item.priority,
                  item.categoryLabel, <AsOf value={item.updatedAt} />])} />
            ) : <EmptyState title="درخواست پشتیبانی پیدا نشد">در محدوده دسترسی شما درخواستی برای این مشتری ثبت نشده است.</EmptyState>}
          </CrmResource>
        </Section>
        <p>نمایش سوابق خرید، پرداخت و عضویت سازمانی در این نما هنوز پیاده‌سازی نشده است.</p>
      </>}
    </CrmResource>
  )
}

function Section({ title, allowed, children }: { title: string; allowed: boolean; children: ReactNode }) {
  return <Card className="stack"><h2>{title}</h2>{allowed ? children : <Alert tone="danger">{deniedMessage}</Alert>}</Card>
}

function AsOf({ value }: { value: string }) {
  return <time dateTime={value}>{date(value)}</time>
}

const loanStates: Record<string, string> = {
  Active: 'فعال', Settled: 'تسویه‌شده', Refunded: 'مبلغ بازپرداخت‌شده', Paid: 'پرداخت‌شده', Cancelled: 'لغوشده', Overdue: 'معوق',
  PartiallyPaid: 'پرداخت بخشی', Due: 'سررسید امروز', Scheduled: 'آتی',
}

function Lending({ path }: { path: string }) {
  const [page, setPage] = useState(1)
  return (
    <CrmResource path={`${path}?page=${page}`} schema={lending} page={page} onBack={page > 1 ? () => setPage(page - 1) : undefined}>
      {(data) => <>
        <p>زمان دریافت: <AsOf value={data.asOfUtc} /></p>
        {data.items.length ? data.items.map((contract) => <div key={contract.number} className="stack">
          <h3>قرارداد <bdi dir="ltr">{contract.number}</bdi></h3>
          <Facts values={{
            'وضعیت قرارداد': loanStates[contract.status] ?? contract.status,
            'سررسید قرارداد': date(contract.maturity),
            'مانده اصل قرارداد': <Amount value={contract.outstandingPrincipal.amountRial} unit="Toman" />,
          }} />
          {contract.installments.length ? <Table
            caption={`اقساط قرارداد ${contract.number}`}
            headers={['شماره قسط', 'وضعیت', 'سررسید قسط', 'مانده اصل قسط']}
            rows={contract.installments.map((part) => [
              part.number.toLocaleString('fa-IR'), <bdi>{loanStates[part.status] ?? part.status}</bdi>, date(part.dueDate),
              <Amount value={part.remainingPrincipal.amountRial} unit="Toman" />,
            ])} /> : <p>قسطی برای این قرارداد ثبت نشده است.</p>}
        </div>) : <EmptyState title="قراردادی در این صفحه نیست">برای این صفحه از قراردادهای مشتری موردی دریافت نشد.</EmptyState>}
        <Paging label="صفحه‌بندی قراردادها" page={data.page} hasMore={data.hasMore} change={setPage} />
      </>}
    </CrmResource>
  )
}
