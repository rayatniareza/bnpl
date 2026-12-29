import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { ApiError } from '@ry/api-client'
import { Alert, Button, Card, EmptyState, ErrorState, Input, Select, Spinner, Table, Textarea } from '@ry/ui'
import { api, date, errorText, Facts, useStaff } from '../common'
import { canonicalFilters, dateFilters, exactId, lastPage, ticketQuery, type InboxView } from './inboxFilters'
import {
  priorities, statuses, supportBase, ticketPriority, ticketsPath, ticketStatus,
  useSupportQuery, useTicketMutation, type Category, type Page, type Receipt, type Ticket,
} from './shared'

const ticketsApi = `${supportBase}/tickets`
const categoriesApi = `${supportBase}/categories`
const createGrant = 'crm.tickets.create'
const readGrant = 'crm.tickets.read'
const priorityGrant = 'crm.tickets.priority'
const claimGrant = 'crm.tickets.assign_self'
const inboxTitles = { all: 'همه درخواست‌ها', mine: 'درخواست‌های من', unassigned: 'درخواست‌های بدون مسئول' }
const customerPath = (id: string) => `/crm/customers/${id}`
const number = (value: number) => value.toLocaleString('fa-IR')

function TicketTable({ items, title, categories = [], action }: {
  items: Ticket[]; title: string; categories?: Category[]; action?: (item: Ticket) => ReactNode;
}) {
  const { can } = useStaff()
  const canOpenCustomer = can('customers.read') && can('crm.customers.read')
  const labels = new Map(categories.map(({ code, label }) => [code, label]))
  if (!items.length) return <EmptyState title="درخواستی یافت نشد">درخواستی برای نمایش وجود ندارد.</EmptyState>
  return (
    <Table caption={title}
      headers={['شماره درخواست', 'موضوع', 'دسته‌بندی', 'وضعیت', 'اولویت', 'مسئول', 'زمان ثبت', 'آخرین فعالیت', 'شناسه مشتری', ...(action ? ['اقدام'] : [])]}
      rows={items.map((item) => [
        <Link to={`${ticketsPath}/${item.id}`}><bdi>{item.reference}</bdi></Link>,
        item.subject,
        <bdi>{item.categoryLabel ?? labels.get(item.categoryCode) ?? item.categoryCode}</bdi>,
        ticketStatus[item.status] ?? 'نامشخص',
        ticketPriority[item.priority] ?? 'نامشخص',
        item.assigneeId ? <bdi dir="ltr">{item.assigneeId}</bdi> : 'بدون مسئول',
        date(item.createdAt),
        date(item.updatedAt),
        canOpenCustomer ? <Link to={customerPath(item.customerId)} aria-label={`مشاهده مشتری درخواست ${item.reference}`}><bdi dir="ltr">{item.customerId}</bdi></Link> : <bdi dir="ltr">{item.customerId}</bdi>,
        ...(action ? [action(item)] : []),
      ])} />
  )
}

type Dashboard = { counts: Record<string, number>; mine: number; unassigned: number; recent: Ticket[] }

export function SupportDashboard() {
  const { can } = useStaff()
  const allowed = can(readGrant)
  const dashboard = useSupportQuery<Dashboard>(allowed ? `${supportBase}/dashboard` : null)
  if (!allowed) return <Alert>اجازه دسترسی به این بخش را ندارید.</Alert>
  const data = dashboard.data
  return (
    <section className="stack" dir="rtl">
      <div className="between"><h2>داشبورد پشتیبانی</h2>{can(createGrant) && <Link to={`${ticketsPath}/new`}>ثبت درخواست</Link>}</div>
      {dashboard.loading && <Spinner />}
      {dashboard.error && <ErrorState message={errorText(dashboard.error)} retry={dashboard.refresh} />}
      {data && <>
        <Card>
          <Facts values={{
            [inboxTitles.all]: <Link to={ticketsPath}>{number(statuses.reduce((sum, status) => sum + (data.counts[status] ?? 0), 0))}</Link>,
            [inboxTitles.mine]: <Link to={`${ticketsPath}/mine`} aria-label={inboxTitles.mine}>{number(data.mine)}</Link>,
            [inboxTitles.unassigned]: <Link to={`${ticketsPath}/unassigned`} aria-label={inboxTitles.unassigned}>{number(data.unassigned)}</Link>,
            ...Object.fromEntries(statuses.map((status) => [ticketStatus[status],
              <Link to={`${ticketsPath}?status=${status}`} aria-label={`${ticketStatus[status]}: ${number(data.counts[status] ?? 0)}`}>
                {number(data.counts[status] ?? 0)}
              </Link>,
            ])),
          }} />
        </Card>
        <Card><TicketTable title="درخواست‌های اخیر" items={data.recent} /></Card>
      </>}
    </section>
  )
}

const dateLabels = {
  createdFrom: 'تاریخ ثبت از', createdTo: 'تاریخ ثبت تا', activityFrom: 'آخرین فعالیت از', activityTo: 'آخرین فعالیت تا',
}
type FilterFields = Record<'reference' | 'customerId' | 'status' | 'priority' | 'category' | 'assignment' | 'assigneeId' | typeof dateFilters[number], string>

function InboxFilters({ current, view, categories, apply }: {
  current: URLSearchParams; view: InboxView; categories: Category[]; apply: (next: URLSearchParams) => void;
}) {
  const { register, handleSubmit, watch, formState: { errors } } = useForm<FilterFields>({
    defaultValues: Object.fromEntries(current) as Partial<FilterFields>,
  })
  const assignment = watch('assignment')
  const category = current.get('category')
  const validateId = (value: string) => !value?.trim() || Boolean(exactId(value)) || 'شناسه کامل و معتبر وارد کنید.'
  return <form className="bo-fields" autoComplete="off" onSubmit={handleSubmit((fields) => {
    const raw = new URLSearchParams()
    for (const [key, value] of Object.entries(fields)) if (value) raw.set(key, value)
    apply(canonicalFilters(raw, view))
  })}>
    <Input label="شماره درخواست" dir="ltr" maxLength={23} error={errors.reference?.message}
      {...register('reference', { validate: (value) => !value?.trim() || canonicalFilters(new URLSearchParams({ reference: value }), view).has('reference') || 'شماره درخواست معتبر وارد کنید.' })} />
    <Input label="شناسه مشتری" dir="ltr" maxLength={36} error={errors.customerId?.message} {...register('customerId', { validate: validateId })} />
    <Select label="وضعیت" {...register('status')}><option value="">همه وضعیت‌ها</option>{statuses.map((status) => <option key={status} value={status}>{ticketStatus[status]}</option>)}</Select>
    <Select label="اولویت" {...register('priority')}><option value="">همه اولویت‌ها</option>{priorities.map((priority) => <option key={priority} value={priority}>{ticketPriority[priority]}</option>)}</Select>
    <Select label="دسته‌بندی" {...register('category')}>
      <option value="">همه دسته‌بندی‌ها</option>
      {category && !categories.some(({ code }) => code === category) && <option value={category}>{category}</option>}
      {categories.map(({ code, label }) => <option key={code} value={code}>{label}</option>)}
    </Select>
    {view === 'all' && <>
      <Select label="واگذاری" {...register('assignment')}><option value="">همه</option><option value="assigned">واگذارشده</option><option value="unassigned">بدون مسئول</option></Select>
      <Input label="شناسه مسئول" dir="ltr" maxLength={36} error={errors.assigneeId?.message} {...register('assigneeId', { disabled: assignment === 'unassigned', validate: validateId })} />
    </>}
    {dateFilters.map((field, index) => <Input key={field} type="date" dir="ltr" label={dateLabels[field]} error={errors[field]?.message}
      {...register(field, { validate: (value) => {
        const from = index % 2 ? watch(dateFilters[index - 1]!) : ''
        return !from || !value || value >= from || 'تاریخ پایان نباید پیش از تاریخ آغاز باشد.'
      } })} />)}
    <Button type="submit">اعمال فیلترها</Button>
    <Button type="button" variant="outline" onClick={() => apply(new URLSearchParams())}>پاک کردن فیلترها</Button>
  </form>
}

type Claim = Pick<Ticket, 'id' | 'reference' | 'version'>

export function TicketInbox({ view }: { view: InboxView }) {
  const { can, id, sessionId, permissions } = useStaff()
  if (!can(readGrant)) return <Alert>اجازه دسترسی به این بخش را ندارید.</Alert>
  return <Inbox key={JSON.stringify([id, sessionId, permissions, view])} view={view} />
}

function Inbox({ view }: { view: InboxView }) {
  const { can } = useStaff()
  const [search, setSearch] = useSearchParams()
  const filters = canonicalFilters(search, view)
  const canonical = filters.toString()
  const [formRevision, setFormRevision] = useState(0)
  useEffect(() => {
    if (canonical !== search.toString()) setSearch(canonical, { replace: true })
  }, [canonical, search, setSearch])
  const page = Number(filters.get('page') ?? '1')
  const list = useSupportQuery<Page<Ticket>>(`${ticketsApi}?${ticketQuery(filters, view)}`)
  const categories = useSupportQuery<Category[]>(categoriesApi)
  const mutation = useTicketMutation()
  const [lastClaim, setLastClaim] = useState<Claim>()
  const [claimed, setClaimed] = useState<string>()
  const [refreshing, setRefreshing] = useState(false)
  const canClaim = view !== 'mine' && can(claimGrant)
  function refreshList() {
    setRefreshing(true)
    void list.refresh().finally(() => setRefreshing(false))
  }
  function claim(item: Claim) {
    setClaimed(undefined)
    setLastClaim(item)
    void mutation.submit(`${ticketsApi}/${item.id}/assignment`, { operation: 'claim', version: item.version }, {
      onSuccess: ({ reference }) => { setClaimed(reference); refreshList() },
      onConflict: refreshList,
    })
  }
  function changePage(next: number) {
    const params = new URLSearchParams(filters)
    if (next === 1) params.delete('page')
    else params.set('page', String(next))
    setSearch(params)
  }
  const criteria = new URLSearchParams(filters)
  criteria.delete('page')
  const title = inboxTitles[view]
  return <section className="stack" dir="rtl">
    <div className="between"><h2>{title}</h2>{can(createGrant) && <Link to={`${ticketsPath}/new`}>ثبت درخواست</Link>}</div>
    <Card className="stack">
      {categories.error && <ErrorState message="دسته‌بندی‌ها بارگیری نشدند." retry={categories.refresh} />}
      <InboxFilters key={`${criteria}:${formRevision}`} current={criteria} view={view} categories={categories.data ?? []}
        apply={(params) => { setSearch(params); setFormRevision((value) => value + 1) }} />
    </Card>
    {canClaim && mutation.error && <Alert>{mutation.error}</Alert>}
    {canClaim && mutation.uncertain && lastClaim && <Button disabled={mutation.busy} onClick={() => claim(lastClaim)}>تلاش دوباره برای قبول همان درخواست</Button>}
    {canClaim && claimed && <p role="status">درخواست <bdi>{claimed}</bdi> به شما واگذار شد.</p>}
    {list.loading && <Spinner />}
    {list.error && <ErrorState message={errorText(list.error)} retry={list.refresh} />}
    {list.data && <Card className="stack">
      <TicketTable items={list.data.items} title={title} categories={categories.data} action={canClaim ? (item) => (
        item.assigneeId == null && ['New', 'Open', 'InProgress', 'WaitingForCustomer', 'WaitingForInternal'].includes(item.status) ?
          <Button type="button" variant="outline" disabled={refreshing || mutation.busy || mutation.uncertain || claimed === item.reference}
            aria-label={`قبول درخواست ${item.reference}`} onClick={() => claim(item)}>قبول درخواست</Button> : '—'
      ) : undefined} />
      <div className="between">
        <Button type="button" variant="outline" disabled={page <= 1} onClick={() => changePage(page - 1)}>قبلی</Button>
        <span aria-live="polite">صفحه {number(page)}</span>
        <Button type="button" variant="outline" disabled={!list.data.hasMore || page >= lastPage} onClick={() => changePage(page + 1)}>بعدی</Button>
      </div>
    </Card>}
  </section>
}

type Customer = { id: string; customerNumber: string; maskedMobile: string | null }
type IntakeFields = { subject: string; categoryCode: string; body: string; reason: string; priority: string }

export function CreateTicket() {
  const { can, id, sessionId, permissions } = useStaff()
  const [search, setSearch] = useSearchParams()
  const customerId = exactId(search.get('customerId') ?? '')
  const allowed = can(readGrant) && can(createGrant)
  useEffect(() => {
    const canonical = customerId ? `customerId=${customerId}` : ''
    if (allowed && canonical !== search.toString()) setSearch(canonical, { replace: true })
  }, [allowed, customerId, search, setSearch])
  if (!allowed) return <Alert>اجازه ثبت درخواست را ندارید.</Alert>
  return <Intake key={JSON.stringify([id, sessionId, permissions, customerId])} initialCustomerId={customerId} />
}

function Intake({ initialCustomerId }: { initialCustomerId: string }) {
  const { can } = useStaff()
  const canOpenCustomer = can('customers.read') && can('crm.customers.read')
  const allowPriority = can(priorityGrant)
  const navigate = useNavigate()
  const [input, setInput] = useState(initialCustomerId)
  const [lookupError, setLookupError] = useState<string>()
  const [checking, setChecking] = useState(false)
  const [customer, setCustomer] = useState<Customer>()
  const [receipt, setReceipt] = useState<Receipt>()
  const pendingLookup = useRef<AbortController | null>(null)
  const categories = useSupportQuery<Category[]>(customer ? categoriesApi : null)
  const active = categories.data?.filter((item) => item.isActive) ?? []
  const mutation = useTicketMutation()
  const alive = useRef(true)
  useEffect(() => {
    alive.current = true
    return () => { alive.current = false; pendingLookup.current?.abort() }
  }, [])
  function clearLookup() {
    pendingLookup.current?.abort()
    pendingLookup.current = null
    setCustomer(undefined)
    setLookupError(undefined)
    setChecking(false)
  }
  async function lookup() {
    if (pendingLookup.current || customer || mutation.busy || mutation.uncertain) return
    clearLookup()
    const customerId = exactId(input)
    if (!customerId) { setLookupError('شناسه کامل و معتبر مشتری وارد کنید.'); return }
    const controller = new AbortController()
    pendingLookup.current = controller
    setChecking(true)
    try {
      const verified = await api.post<Customer>(`${ticketsApi}/customer-lookup`, { customerId }, undefined, controller.signal)
      if (controller.signal.aborted) return
      if (exactId(verified.id) !== customerId) { setLookupError('مشتری برای ثبت درخواست یافت نشد.'); return }
      setCustomer({ id: customerId, customerNumber: verified.customerNumber, maskedMobile: verified.maskedMobile })
    } catch (issue) {
      if (!controller.signal.aborted) setLookupError(issue instanceof ApiError && [403, 404].includes(issue.status ?? 0)
        ? 'مشتری برای ثبت درخواست یافت نشد.' : errorText(issue))
    } finally {
      if (pendingLookup.current === controller) {
        pendingLookup.current = null
        setChecking(false)
      }
    }
  }
  return <section className="stack" dir="rtl">
    <h2>ثبت درخواست</h2>
    {receipt ? <Card><p role="status">درخواست <Link to={`${ticketsPath}/${receipt.id}`}><bdi>{receipt.reference}</bdi></Link> ثبت شد.</p></Card> : <>
      <Card className="stack">
        <form className="bo-fields" autoComplete="off" onSubmit={(event) => { event.preventDefault(); void lookup() }}>
          <Input label="شناسه مشتری" dir="ltr" maxLength={36} value={input} disabled={mutation.busy || mutation.uncertain}
            onChange={(event) => { clearLookup(); mutation.reset(); setInput(event.target.value) }} />
          <Button type="submit" disabled={checking || Boolean(customer) || mutation.busy || mutation.uncertain}>بررسی مشتری</Button>
        </form>
        {checking && <Spinner />}
        {lookupError && <Alert>{lookupError}</Alert>}
        {customer && <Facts values={{
          'شماره مشتری': customer.customerNumber,
          'موبایل پوشانده‌شده': customer.maskedMobile,
          ...(canOpenCustomer ? { 'پرونده مشتری': <Link to={customerPath(customer.id)}>مشاهده مشتری</Link> } : {}),
        }} />}
      </Card>
      {customer && <Card className="stack">
        {categories.loading && <Spinner />}
        {categories.error && <ErrorState message={errorText(categories.error)} retry={categories.refresh} />}
        {!categories.loading && !categories.error && !active.length && <EmptyState title="دسته‌بندی فعالی برای ثبت درخواست وجود ندارد">ثبت درخواست بدون دسته‌بندی فعال ممکن نیست.</EmptyState>}
        <IntakeDraft categories={active} allowPriority={allowPriority} busy={mutation.busy} uncertain={mutation.uncertain}
          submit={(fields) => {
            const body = {
              customerId: customer.id, subject: fields.subject.trim(), categoryCode: fields.categoryCode, body: fields.body.trim(),
              ...(fields.reason.trim() ? { reason: fields.reason.trim() } : {}),
              ...(allowPriority && priorities.includes(fields.priority) ? { priority: fields.priority } : {}),
            }
            void mutation.submit(ticketsApi, body, { onSuccess: (newReceipt) => {
              if (!alive.current) return
              setReceipt(newReceipt)
              navigate(`${ticketsPath}/${newReceipt.id}`)
            }, onConflict: () => { void categories.refresh() } })
          }} />
        {mutation.error && <Alert>{mutation.error}</Alert>}
      </Card>}
    </>}
  </section>
}

function IntakeDraft({ categories, allowPriority, busy, uncertain, submit }: {
  categories: Category[]; allowPriority: boolean; busy: boolean; uncertain: boolean; submit: (fields: IntakeFields) => void;
}) {
  const { register, handleSubmit, formState: { errors } } = useForm<IntakeFields>({
    defaultValues: { subject: '', categoryCode: '', body: '', reason: '', priority: '' },
  })
  const previous = useRef<IntakeFields | undefined>(undefined)
  const required = (value: string) => Boolean(value.trim()) || 'این مورد الزامی است.'
  return <form className="stack" autoComplete="off" onSubmit={(event) => {
    if (uncertain) {
      event.preventDefault()
      if (previous.current) submit(previous.current)
    } else void handleSubmit((values) => { previous.current = values; submit(values) })(event)
  }}>
    <fieldset className="stack min-w-0" disabled={busy || uncertain}>
      <Input label="موضوع" maxLength={160} error={errors.subject?.message} {...register('subject', { validate: required })} />
      <Select label="دسته‌بندی" error={errors.categoryCode?.message} {...register('categoryCode', {
        validate: (value) => categories.some(({ code }) => code === value) || 'یک دسته‌بندی فعال انتخاب کنید.',
      })}>
        <option value="">انتخاب دسته‌بندی</option>
        {categories.map(({ code, label }) => <option key={code} value={code}>{label}</option>)}
      </Select>
      {allowPriority && <Select label="اولویت" {...register('priority')}>
        <option value="">پیش‌فرض سامانه</option>
        {priorities.map((priority) => <option key={priority} value={priority}>{ticketPriority[priority]}</option>)}
      </Select>}
      <Textarea label="متن درخواست" rows={5} maxLength={4000} error={errors.body?.message} {...register('body', { validate: required })} />
      <Textarea label="دلیل ثبت (اختیاری)" rows={2} maxLength={500} {...register('reason')} />
    </fieldset>
    <Button type="submit" disabled={busy || (!uncertain && !categories.length)}>{uncertain ? 'ارسال دوباره همان درخواست' : 'ثبت درخواست'}</Button>
  </form>
}
