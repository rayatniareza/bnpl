import { useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '@ry/api-client'
import { Alert, Badge, Button, Card, EmptyState, ErrorState, Input, Select, Spinner, Textarea } from '@ry/ui'
import { date, errorText, Facts, useStaff } from '../common'
import {
  priorities, supportBase, ticketsPath, ticketPriority, ticketStatus, useSupportQuery, useTicketMutation,
  type Category, type Page, type Ticket,
} from './shared'

type Message = { id: string; body: string; createdAt: string; authorKind: string }
type Assignee = { id: string; label: string }
type History = {
  kind: string; createdAt: string; version: number; actorId: string; reason: string | null;
  fromStatus: string | null; toStatus: string | null; fromAssigneeId: string | null; toAssigneeId: string | null;
  fromCategoryCode?: string | null; toCategoryCode?: string | null; fromPriority?: string | null; toPriority?: string | null;
}
type Command = {
  segment: 'messages' | 'internal-notes' | 'assignment' | 'classification' | 'transitions';
  method?: 'PUT';
  body: Record<string, string | number>;
  clear: () => void;
}
type Transition = {
  action: string; label: string; needsReason?: boolean; publicBody?: boolean; resolution?: boolean;
}
type TransitionDraft = { reason: string; body: string; resolutionCode: string }
const emptyTransition: TransitionDraft = { reason: '', body: '', resolutionCode: '' }
const activeWork = new Set(['InProgress', 'WaitingForCustomer', 'WaitingForInternal'])
const active = (status: string) => status === 'New' || status === 'Open' || activeWork.has(status)
const grant = (name: string) => `crm.tickets.${name}`
const guid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i
const pageSize = 20
const labels = { status: 'وضعیت', assignment: 'واگذاری', classification: 'طبقه‌بندی' }
const statusText = (value: string | null) => value ? ticketStatus[value] ?? value : '—'
const priorityText = (value?: string | null) => value ? ticketPriority[value] ?? value : '—'

function allowedTransitions(ticket: Ticket, actorId: string, can: (permission: string) => boolean): Transition[] {
  const { status, assigneeId } = ticket
  const actions: Transition[] = []
  const supervisor = can(grant('supervise'))
  const ownAssignment = assigneeId?.toLowerCase() === actorId.toLowerCase()
  if (can(grant('manage'))) {
    if (status === 'New') actions.push({ action: 'triage', label: 'پذیرش اولیه' })
    if (status === 'Open' && assigneeId && (ownAssignment || supervisor)) {
      actions.push({ action: 'start', label: 'شروع رسیدگی', needsReason: !ownAssignment })
    }
    if (status === 'InProgress') {
      if (can(grant('reply'))) actions.push({ action: 'wait_customer', label: 'درخواست پاسخ مشتری', publicBody: true })
      actions.push({ action: 'wait_internal', label: 'انتظار پیگیری داخلی', needsReason: true })
    }
    if (assigneeId && (status === 'WaitingForCustomer' || status === 'WaitingForInternal')) {
      actions.push({ action: 'resume', label: 'ادامه رسیدگی', needsReason: true })
    }
    if (supervisor && active(status)) actions.push({ action: 'cancel', label: 'لغو درخواست', needsReason: true })
    if (supervisor && activeWork.has(status)) {
      actions.push({ action: 'return_to_open', label: 'بازگرداندن به وضعیت باز', needsReason: true })
    }
  }
  if (status === 'InProgress' && can(grant('resolve')) && can(grant('reply'))) {
    actions.push({ action: 'resolve', label: 'حل درخواست', publicBody: true, resolution: true })
  }
  if (status === 'Resolved' && can(grant('close'))) actions.push({ action: 'close', label: 'بستن درخواست', needsReason: true })
  return actions
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  const id = useId()
  return <section aria-labelledby={id}><Card className="stack"><h2 id={id}>{title}</h2>{children}</Card></section>
}

function PagedItems<T>({ path, kind, empty, render }: {
  path: string; kind?: string; empty: string; render: (items: T[]) => ReactNode;
}) {
  const [page, setPage] = useState(1)
  const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  if (kind) params.set('kind', kind)
  const query = useSupportQuery<Page<T>>(`${path}?${params}`)
  return <>
    {query.loading ? <Spinner /> : query.error ? <ErrorState message={errorText(query.error)} retry={query.refresh} /> :
      query.data?.items.length ? render(query.data.items) : <EmptyState title={empty}>{null}</EmptyState>}
    {(page > 1 || query.data?.hasMore) && <div className="bo-fields">
      <Button variant="outline" disabled={page === 1 || query.loading} onClick={() => setPage(page - 1)}>صفحه قبل</Button>
      <span aria-live="polite">صفحه {page.toLocaleString('fa-IR')}</span>
      <Button variant="outline" disabled={!query.data?.hasMore || query.loading} onClick={() => setPage(page + 1)}>صفحه بعد</Button>
    </div>}
  </>
}

function MessageThread({ path, internal }: { path: string; internal?: boolean }) {
  return <PagedItems<Message> path={path} empty={internal ? 'یادداشت داخلی ثبت نشده است.' : 'پیام عمومی ثبت نشده است.'} render={(items) =>
    <ol className="stack">{items.map((message) => <li key={message.id}>
      <strong>{message.authorKind === 'Customer' ? 'مشتری' : 'کارشناس پشتیبانی'}</strong>{' '}
      <time dateTime={message.createdAt}>{date(message.createdAt)}</time>
      <p dir="auto" className="whitespace-pre-wrap break-words">{message.body}</p>
    </li>)}</ol>}
  />
}

function Composer({ internal, draft, setDraft, disabled, submit }: {
  internal?: boolean; draft: string; setDraft: (value: string) => void; disabled: boolean; submit: () => void;
}) {
  return <form className="stack" autoComplete="off" onSubmit={(event) => { event.preventDefault(); if (!disabled && draft.trim()) submit() }}>
    {!internal && <p>این پیام در گفت‌وگوی عمومی ثبت می‌شود و برای مشتری قابل مشاهده است.</p>}
    {internal && <p>این یادداشت برای مشتری ارسال نمی‌شود.</p>}
    <Textarea required maxLength={4000} rows={4} disabled={disabled} dir="auto"
      label={internal ? 'یادداشت داخلی' : 'پاسخ عمومی'} value={draft} onChange={(event) => setDraft(event.target.value)} />
    <div><Button type="submit" disabled={disabled || !draft.trim()}>{internal ? 'ثبت یادداشت داخلی' : 'ارسال پاسخ عمومی'}</Button></div>
  </form>
}

function TicketHistory({ path, revision }: { path: string; revision: number }) {
  const [kind, setKind] = useState<keyof typeof labels>('status')
  return <Section title="تاریخچه">
    <Select label="نوع تاریخچه" value={kind} onChange={(event) => setKind(event.target.value as keyof typeof labels)}>
      {Object.entries(labels).map(([key, text]) => <option key={key} value={key}>{text}</option>)}
    </Select>
    <PagedItems<History> key={`${kind}:${revision}`} path={path} kind={kind} empty="رویدادی برای این نوع تاریخچه ثبت نشده است." render={(items) =>
      <ol className="stack">{items.map((item) => <li key={`${item.kind}:${item.version}`}>
        <time dateTime={item.createdAt}>{date(item.createdAt)}</time>
        <Facts values={{
          'ثبت‌کننده': <bdi dir="ltr">{item.actorId}</bdi>,
          ...(item.kind === 'status' ? { 'وضعیت قبلی': statusText(item.fromStatus), 'وضعیت جدید': statusText(item.toStatus) } : {}),
          ...(item.kind === 'assignment' ? {
            'مسئول قبلی': item.fromAssigneeId ? <bdi dir="ltr">{item.fromAssigneeId}</bdi> : 'بدون مسئول',
            'مسئول جدید': item.toAssigneeId ? <bdi dir="ltr">{item.toAssigneeId}</bdi> : 'بدون مسئول',
          } : {}),
          ...(item.kind === 'classification' ? {
            'دسته قبلی': <bdi dir="ltr">{item.fromCategoryCode ?? '—'}</bdi>,
            'دسته جدید': <bdi dir="ltr">{item.toCategoryCode ?? '—'}</bdi>,
            'اولویت قبلی': priorityText(item.fromPriority), 'اولویت جدید': priorityText(item.toPriority),
          } : {}),
          ...(item.reason ? { 'دلیل': item.reason } : {}),
        }} />
      </li>)}</ol>}
    />
  </Section>
}

export function TicketDetail() {
  const { id = '' } = useParams()
  const staff = useStaff()
  if (!staff.can(grant('read'))) return <Alert tone="danger">اجازه دسترسی به این بخش را ندارید.</Alert>
  if (!guid.test(id)) return <ErrorState message="درخواستی با این شناسه پیدا نشد." />
  return <TicketWorkspace key={JSON.stringify([staff.id, staff.sessionId, [...staff.permissions].sort(), id])} id={id} />
}

function TicketWorkspace({ id }: { id: string }) {
  const path = `${supportBase}/tickets/${id}`
  const staff = useStaff()
  const can = (name: string) => staff.can(grant(name))
  const detail = useSupportQuery<Ticket>(path)
  const ticket = detail.data
  const mayEdit = !!ticket && active(ticket.status)
  const mayAssign = mayEdit && can('assign')
  const mayClaim = mayEdit && !ticket.assigneeId && can('assign_self')
  const mayUnassign = mayAssign && !!ticket.assigneeId && !activeWork.has(ticket.status)
  const mayChangeCategory = mayEdit && can('category')
  const mayChangePriority = mayEdit && can('priority')
  const mayWriteNote = !!ticket && (mayEdit || ticket.status === 'Resolved') && can('internal_write')
  const mayReply = mayEdit && can('reply')
  const options = useSupportQuery<Assignee[]>(mayAssign ? `${path}/assignee-options` : null)
  const categories = useSupportQuery<Category[]>(mayChangeCategory ? `${supportBase}/categories` : null)
  const mutation = useTicketMutation()
  const [reply, setReply] = useState('')
  const [note, setNote] = useState('')
  const [assignee, setAssignee] = useState('')
  const [assignmentReason, setAssignmentReason] = useState('')
  const [category, setCategory] = useState('')
  const [priority, setPriority] = useState('')
  const [action, setAction] = useState('')
  const [confirmed, setConfirmed] = useState(false)
  const [transitionDrafts, setTransitionDrafts] = useState<Record<string, TransitionDraft>>({})
  const [request, setRequest] = useState<Command | null>(null)
  const [refreshing, setRefreshing] = useState(false)
  const [revision, setRevision] = useState(0)
  const [success, setSuccess] = useState(false)
  const inFlight = useRef(false)
  const live = useRef(false)
  useLayoutEffect(() => {
    live.current = true
    return () => { live.current = false }
  }, [])

  const disabled = refreshing || mutation.busy || mutation.uncertain
  async function send(command: Command) {
    if (inFlight.current) return
    inFlight.current = true
    setSuccess(false)
    setRequest(command)
    function refresh() {
      if (!live.current) return
      setRefreshing(true)
      setRevision((value) => value + 1)
      void detail.refresh().then(() => { if (live.current) setRefreshing(false) })
      if (mayAssign) void options.refresh()
      if (mayChangeCategory) void categories.refresh()
    }
    try {
      await mutation.submit(`${path}/${command.segment}`, command.body, {
        method: command.method,
        onConflict: refresh,
        onSuccess: () => {
          if (!live.current) return
          setRequest(null)
          command.clear()
          setSuccess(true)
          refresh()
        },
      })
    } finally { inFlight.current = false }
  }

  if (!ticket) {
    if (detail.loading) return <Spinner />
    const unavailable = detail.error instanceof ApiError && (detail.error.status === 403 || detail.error.status === 404)
    return <ErrorState message={unavailable ? 'درخواستی با این شناسه پیدا نشد.' : errorText(detail.error)} retry={detail.refresh} />
  }

  const transitions = allowedTransitions(ticket, staff.id, staff.can)
  const transition = transitions.find((item) => item.action === action)
  const draft = transitionDrafts[action] ?? emptyTransition
  const updateTransition = (fields: Partial<TransitionDraft>) => {
    setTransitionDrafts((value) => ({ ...value, [action]: { ...value[action] ?? emptyTransition, ...fields } }))
  }
  const assigneeLabel = options.data?.find((option) => option.id === ticket.assigneeId)?.label
  const validAssignee = !!assignee && assignee !== ticket.assigneeId && options.data?.some(({ id }) => id === assignee)
  const activeCategories = categories.data?.filter((item) => item.isActive)
  const changedCategory = mayChangeCategory && category !== ticket.categoryCode && activeCategories?.some(({ code }) => code === category)
  const unavailableCategory = mayChangeCategory && !!category && category !== ticket.categoryCode && !changedCategory
  const changedPriority = mayChangePriority && priority !== ticket.priority && priorities.includes(priority)
  const canClassify = !unavailableCategory && (changedCategory || changedPriority)
  const requiresConfirmation = action === 'close' || action === 'cancel'
  const canSubmitTransition = transition && (!requiresConfirmation || confirmed) && (!transition.needsReason || draft.reason.trim()) &&
    (!transition.publicBody || draft.body.trim()) && (!transition.resolution || draft.resolutionCode.trim())
  const version = ticket.version

  return <div className="stack" dir="rtl">
    <Card className="stack">
      <Link to={ticketsPath}>بازگشت به فهرست درخواست‌ها</Link>
      <h1 dir="auto" className="break-words">{ticket.subject}</h1>
      <div><Badge><bdi dir="ltr">{ticket.reference}</bdi></Badge>{' '}<Badge>{statusText(ticket.status)}</Badge></div>
      <Facts values={{
        'شناسه مشتری': staff.can('crm.customers.read') && staff.can('customers.read') ?
          <Link to={`/crm/customers/${ticket.customerId}`}><bdi dir="ltr">{ticket.customerId}</bdi></Link> : <bdi dir="ltr">{ticket.customerId}</bdi>,
        'دسته درخواست': ticket.categoryLabel ?? activeCategories?.find((item) => item.code === ticket.categoryCode)?.label ?? <bdi dir="ltr">{ticket.categoryCode}</bdi>,
        'اولویت فعلی': priorityText(ticket.priority),
        'مسئول فعلی': assigneeLabel ?? (ticket.assigneeId ? <bdi dir="ltr">{ticket.assigneeId}</bdi> : 'بدون مسئول'),
        'منبع ثبت': ticket.source === 'Backoffice' ? 'پنل پشتیبانی' : <bdi>{ticket.source}</bdi>,
        'زمان ثبت': date(ticket.createdAt), 'آخرین تغییر': date(ticket.updatedAt),
        ...(ticket.resolvedAt ? { 'زمان حل': date(ticket.resolvedAt) } : {}),
        ...(ticket.closedAt ? { 'زمان بستن': date(ticket.closedAt) } : {}),
        ...(ticket.resolutionCode ? { 'نتیجه رسیدگی': <bdi>{ticket.resolutionCode}</bdi> } : {}),
      }} />
    </Card>

    {mutation.error && <Alert tone="danger">{mutation.error}</Alert>}
    {mutation.uncertain && request && <div><Button disabled={mutation.busy || refreshing} onClick={() => void send(request)}>ارسال دوباره همان درخواست</Button></div>}
    {(mutation.busy || refreshing) && <Spinner label={mutation.busy ? 'در حال ثبت تغییر' : 'در حال به‌روزرسانی درخواست'} />}
    {success && <p role="status">تغییر ثبت شد.</p>}

    <Section title="گفت‌وگوی عمومی">
      <MessageThread key={revision} path={`${path}/messages`} />
      {mayReply && <Composer draft={reply} setDraft={setReply} disabled={disabled} submit={() => void send({
        segment: 'messages', body: { body: reply.trim(), version }, clear: () => setReply(''),
      })} />}
    </Section>

    {(can('internal_read') || mayWriteNote) && <Section title="یادداشت‌های داخلی">
      {can('internal_read') && <MessageThread key={revision} path={`${path}/internal-notes`} internal />}
      {mayWriteNote && <Composer internal draft={note} setDraft={setNote} disabled={disabled} submit={() => void send({
        segment: 'internal-notes', body: { body: note.trim(), version }, clear: () => setNote(''),
      })} />}
    </Section>}

    {(mayClaim || mayAssign) && <Section title="واگذاری درخواست">
      {mayClaim && <div><Button disabled={disabled} onClick={() => void send({
        segment: 'assignment', body: { operation: 'claim', version }, clear: () => {},
      })}>برداشتن تیکت</Button></div>}
      {mayAssign && <>
        {options.loading && <Spinner />}
        {!!options.error && <ErrorState message={errorText(options.error)} retry={options.refresh} />}
        {options.data && !options.data.some((option) => option.id !== ticket.assigneeId) && <p>کارشناس واجد شرایط دیگری در دسترس نیست.</p>}
        <form className="stack" autoComplete="off" onSubmit={(event) => {
          event.preventDefault()
          if (disabled || !validAssignee || !assignmentReason.trim()) return
          void send({ segment: 'assignment', body: { operation: 'assign', assigneeId: assignee, reason: assignmentReason.trim(), version },
            clear: () => { setAssignee(''); setAssignmentReason('') } })
        }}>
          <Select label="مسئول رسیدگی" disabled={disabled || !options.data} value={assignee} onChange={(event) => setAssignee(event.target.value)}>
            <option value="">انتخاب کارشناس</option>
            {assignee && !validAssignee && <option value={assignee} disabled>انتخاب قبلی دیگر قابل واگذاری نیست</option>}
            {options.data?.filter(({ id }) => id !== ticket.assigneeId).map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}
          </Select>
          <Input label="دلیل واگذاری" required maxLength={500} disabled={disabled} value={assignmentReason} onChange={(event) => setAssignmentReason(event.target.value)} />
          <div className="bo-fields">
            <Button type="submit" disabled={disabled || !validAssignee || !assignmentReason.trim()}>واگذاری</Button>
            {mayUnassign && <Button variant="outline" disabled={disabled || !assignmentReason.trim()} onClick={() => void send({
              segment: 'assignment', body: { operation: 'unassign', reason: assignmentReason.trim(), version }, clear: () => setAssignmentReason(''),
            })}>لغو واگذاری</Button>}
          </div>
        </form>
      </>}
    </Section>}

    {(mayChangePriority || mayChangeCategory) && <Section title="طبقه‌بندی درخواست">
      <form className="stack" autoComplete="off" onSubmit={(event) => {
        event.preventDefault()
        if (disabled || !canClassify) return
        void send({ segment: 'classification', method: 'PUT', body: {
          ...(changedCategory ? { categoryCode: category } : {}), ...(changedPriority ? { priority } : {}), version,
        }, clear: () => { if (changedCategory) setCategory(''); if (changedPriority) setPriority('') } })
      }}>
        {mayChangeCategory && <>
          {categories.loading && <Spinner />}
          {!!categories.error && <ErrorState message={errorText(categories.error)} retry={categories.refresh} />}
          <Select label="دسته‌بندی" disabled={disabled || (!category && !activeCategories?.length)} value={category} onChange={(event) => setCategory(event.target.value)}>
            <option value="">بدون تغییر دسته</option>
            {category && !activeCategories?.some(({ code }) => code === category) && <option value={category} disabled>دسته انتخاب‌شده دیگر فعال نیست</option>}
            {activeCategories?.map((item) => <option key={item.code} value={item.code}>{item.label}</option>)}
          </Select>
        </>}
        {mayChangePriority && <Select label="اولویت" disabled={disabled} value={priority} onChange={(event) => setPriority(event.target.value)}>
          <option value="">بدون تغییر اولویت</option>
          {priorities.map((value) => <option key={value} value={value}>{priorityText(value)}</option>)}
        </Select>}
        <div><Button type="submit" disabled={disabled || !canClassify}>ذخیره طبقه‌بندی</Button></div>
      </form>
    </Section>}

    {!!transitions.length && <Section title="تغییر وضعیت">
      <form className="stack" autoComplete="off" onSubmit={(event) => {
        event.preventDefault()
        if (!transition || !canSubmitTransition || disabled) return
        void send({ segment: 'transitions', body: {
          action: transition.action,
          ...(draft.reason.trim() ? { reason: draft.reason.trim() } : {}),
          ...(transition.publicBody ? { body: draft.body.trim() } : {}),
          ...(transition.resolution ? { resolutionCode: draft.resolutionCode.trim() } : {}), version,
        }, clear: () => {
          setAction('')
          setConfirmed(false)
          setTransitionDrafts((values) => ({ ...values, [transition.action]: emptyTransition }))
        } })
      }}>
        <Select label="اقدام وضعیت" value={transition ? action : ''} disabled={disabled} onChange={(event) => { setAction(event.target.value); setConfirmed(false) }}>
          <option value="">انتخاب اقدام</option>
          {transitions.map((item) => <option key={item.action} value={item.action}>{item.label}</option>)}
        </Select>
        {transition && <>
          <Textarea label="دلیل تغییر وضعیت" required={transition.needsReason} maxLength={500} rows={2}
            disabled={disabled} value={draft.reason} onChange={(event) => updateTransition({ reason: event.target.value })} />
          {transition.publicBody && <Textarea label="پیام عمومی تغییر وضعیت" required maxLength={4000} rows={4}
            disabled={disabled} value={draft.body} onChange={(event) => updateTransition({ body: event.target.value })} />}
          {transition.resolution && <Input label="کد نتیجه" required maxLength={50} disabled={disabled}
            value={draft.resolutionCode} onChange={(event) => updateTransition({ resolutionCode: event.target.value })} />}
          {requiresConfirmation && <label><input type="checkbox" checked={confirmed} disabled={disabled}
            onChange={(event) => setConfirmed(event.target.checked)} /> {' '}تغییر نهایی وضعیت را تأیید می‌کنم</label>}
          <div><Button type="submit" disabled={disabled || !canSubmitTransition}>ثبت تغییر وضعیت</Button></div>
        </>}
      </form>
    </Section>}

    {can('history') && <TicketHistory path={`${path}/history`} revision={revision} />}
  </div>
}
