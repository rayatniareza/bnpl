import { Fragment, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { ArrowRight, MessageCircle, Send } from 'lucide-react'
import { ApiError, secureUuid } from '@ry/api-client'
import { jalali } from '@ry/localization'
import { Alert, Badge, Button, Card, DateDisplay, EmptyState, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { api, me, message, usePrivate } from './api'
import './Support.css'

const root = '/profile/support'
const base = `${me}/support`
const conversations = `${base}/conversations`
const listKey = ['customer', conversations, 'pages'] as const
const pageSize = 20
const maxBody = 4000
const unavailable = 'این گفت‌وگو در دسترس نیست.'
const uuid = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i

const statuses = {
  received: { label: 'دریافت‌شده', tone: 'neutral' },
  in_review: { label: 'در حال بررسی', tone: 'neutral' },
  awaiting_you: { label: 'منتظر پاسخ شما', tone: 'warning' },
  answered: { label: 'پاسخ داده‌شده', tone: 'success' },
  ended: { label: 'پایان‌یافته', tone: 'neutral' },
} as const

type Summary = {
  id: string; reference: string; title: string; status: keyof typeof statuses
  canReply: boolean; updatedAt: string; preview?: string | null
}
type Message = { id: string; sender: 'Customer' | 'Support'; body: string; createdAt: string }
type Category = { code: string; label: string }
type Page<T> = { items: T[]; page: number; pageSize: number; hasMore: boolean }
type MessagePage = { items: Message[]; hasMore: boolean; nextCursor: string | null }
type Payload = { body: string; categoryCode?: string }
type Operation = { key: string; payload: Payload }

function inaccessible(error: unknown) {
  return error instanceof ApiError && [401, 403, 404].includes(error.status ?? 0)
}

const messageTime = new Intl.DateTimeFormat('fa-IR', { timeZone: 'Asia/Tehran', hour: '2-digit', minute: '2-digit' })

function writeMessage(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 409) return 'وضعیت تغییر کرده است. وضعیت فعلی را بررسی کنید و در صورت امکان دوباره بفرستید.'
    if (error.status === 413) return 'پیام بیش از حد طولانی است. آن را کوتاه‌تر کنید.'
    if (error.status === 415) return 'فقط متن ساده بفرستید.'
  }
  return message(error)
}

function Status({ item }: { item: Summary }) {
  const status = statuses[item.status]
  return <Badge tone={status?.tone}>{status?.label ?? 'وضعیت نامشخص'}</Badge>
}

function Frame({ title, back, children }: { title: string; back?: boolean; children: ReactNode }) {
  return <section className="support stack" dir="rtl">
    <Link className="support-back" to={back ? root : '/profile'}>
      <ArrowRight size={18} aria-hidden />{back ? 'بازگشت به پشتیبانی' : 'بازگشت به پروفایل'}
    </Link>
    <PageHeader title={title} />
    {children}
  </section>
}

function ConversationList() {
  const list = useInfiniteQuery({
    queryKey: listKey,
    initialPageParam: 1,
    queryFn: ({ pageParam, signal }) => api.get<Page<Summary>>(`${conversations}?page=${pageParam}&pageSize=${pageSize}`, signal),
    getNextPageParam: (last) => last.hasMore ? last.page + 1 : undefined,
    gcTime: 0,
    retry: false,
    networkMode: 'always',
  })
  const items = unique(list.data?.pages.flatMap(page => page.items) ?? [])
  return <Frame title="پشتیبانی">
    <p>با تیم پشتیبانی گفت‌وگو کنید و پاسخ‌ها را همین‌جا ببینید.</p>
    <div><Button asChild><Link to={`${root}/new`}><MessageCircle size={18} aria-hidden />گفت‌وگوی جدید</Link></Button></div>
    {list.isPending ? <Spinner label="در حال بارگذاری گفت‌وگوها" />
      : !list.data || inaccessible(list.error) ? <ErrorState message={message(list.error)} retry={list.refetch} />
        : <>
          {list.isError && !list.isFetchNextPageError && <ErrorState message={message(list.error)} retry={list.refetch} />}
          {items.length ? <ul className="stack" aria-label="گفت‌وگوهای شما">
            {items.map(item => <li key={item.id}>
              <Link className="support-conversation panel stack" to={`${root}/${encodeURIComponent(item.id)}`}>
                <div className="support-meta"><strong dir="auto">{item.title}</strong><Status item={item} /></div>
                {item.preview && <p className="support-preview" dir="auto">{item.preview}</p>}
                <div className="support-meta support-caption">
                  <bdi dir="ltr">{item.reference}</bdi><DateDisplay value={new Date(item.updatedAt)} />
                </div>
              </Link>
            </li>)}
          </ul> : <EmptyState title="هنوز گفت‌وگویی ندارید">برای طرح سؤال یا پیگیری، گفت‌وگوی جدیدی شروع کنید.</EmptyState>}
          {list.isFetchNextPageError && <Alert tone="danger">{message(list.error)}</Alert>}
          {list.hasNextPage && <div><Button variant="outline" disabled={list.isFetching} onClick={() => void list.fetchNextPage({ cancelRefetch: false })}>
            {list.isFetchingNextPage ? 'در حال بارگذاری…' : 'نمایش گفت‌وگوهای بیشتر'}
          </Button></div>}
        </>}
  </Frame>
}

function unique<T extends { id: string }>(items: T[]) {
  const seen = new Set<string>()
  return items.filter(item => !seen.has(item.id) && Boolean(seen.add(item.id)))
}

function Bubble({ customer, children }: { customer?: boolean; children: ReactNode }) {
  return <div className={`support-bubble${customer ? ' support-bubble-own' : ''}`}>{children}</div>
}

function NewConversation() {
  const navigate = useNavigate()
  const cache = useQueryClient()
  const categories = usePrivate<Category[]>(`${base}/categories`)
  return <Frame back title="گفت‌وگوی جدید">
    <Card className="support-chat stack">
      <Bubble><strong>پشتیبانی</strong><p>سلام! چطور می‌توانیم کمکتان کنیم؟ لطفاً رمز یا کد تأییدتان را در پیام ننویسید.</p></Bubble>
      <Composer<Summary> path={conversations} categories={categories.isSuccess ? categories.data : []}
        categoryNotice={categories.isError && <div className="stack">
          <p>موضوع‌های پیشنهادی در دسترس نیستند. می‌توانید بدون انتخاب موضوع پیام بفرستید.</p>
          <div><Button variant="outline" onClick={() => void categories.refetch()}>دریافت دوباره موضوع‌ها</Button></div>
        </div>}
        onConfirmed={created => {
          void cache.invalidateQueries({ queryKey: listKey })
          void navigate(`${root}/${encodeURIComponent(created.id)}`, { replace: true })
        }} />
    </Card>
  </Frame>
}

function Conversation({ id }: { id: string }) {
  const detailPath = `${conversations}/${encodeURIComponent(id)}`
  const messagesPath = `${detailPath}/messages`
  const detail = usePrivate<Summary>(detailPath)
  const cache = useQueryClient()
  const messages = useInfiniteQuery({
    queryKey: ['customer', messagesPath],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams({ pageSize: String(pageSize) })
      if (pageParam) params.set('before', pageParam)
      return api.get<MessagePage>(`${messagesPath}?${params}`, signal)
    },
    getNextPageParam: (last) => last.hasMore ? last.nextCursor ?? undefined : undefined,
    gcTime: 0,
    retry: false,
    networkMode: 'always',
  })
  const retryBoth = () => Promise.all([detail.refetch(), messages.refetch()])
  if (inaccessible(detail.error) || inaccessible(messages.error)) return <Frame back title="گفت‌وگو">
    <ErrorState message={unavailable} />
  </Frame>
  if (!detail.data) return <Frame back title="گفت‌وگو">
    {detail.isPending ? <Spinner /> : <ErrorState message={message(detail.error)} retry={retryBoth} />}
  </Frame>

  const item = detail.data
  const timeline = unique(messages.data?.pages.slice().reverse().flatMap(page => page.items) ?? [])
  const canReply = item.canReply && item.status !== 'ended'
  return <Frame back title={item.title}>
    <div className="support-meta">
      <span>کد پیگیری: <bdi dir="ltr">{item.reference}</bdi></span><Status item={item} />
      <Button variant="outline" disabled={detail.isFetching || messages.isFetching} onClick={() => void retryBoth()}>به‌روزرسانی گفتگو</Button>
    </div>
    {detail.isError && <ErrorState message={message(detail.error)} retry={retryBoth} />}
    <Card className="support-chat stack">
      <section className="stack" aria-label="پیام‌های گفت‌وگو">
        {messages.isPending && <Spinner label="در حال بارگذاری پیام‌ها" />}
        {messages.isError && !messages.isFetchNextPageError && <ErrorState message={message(messages.error)} retry={messages.refetch} />}
        {messages.hasNextPage && <div><Button variant="outline" disabled={messages.isFetching} onClick={() => void messages.fetchNextPage({ cancelRefetch: false })}>
          {messages.isFetchingNextPage ? 'در حال بارگذاری پیام‌ها…' : 'نمایش پیام‌های قدیمی‌تر'}
        </Button></div>}
        {messages.isFetchNextPageError && <Alert tone="danger">{message(messages.error)}</Alert>}
        {timeline.length > 0 && <ol className="support-timeline">
          {timeline.map((entry, index) => {
            const date = new Date(entry.createdAt)
            const day = jalali(date)
            return <Fragment key={entry.id}>
              {(index === 0 || jalali(new Date(timeline[index - 1]!.createdAt)) !== day) && <li className="support-day">{day}</li>}
              <li><Bubble customer={entry.sender === 'Customer'}>
            <div className="support-meta support-caption">
              <strong>{entry.sender === 'Customer' ? 'شما' : 'پشتیبانی'}</strong>
              <time dateTime={entry.createdAt}>{messageTime.format(date)}</time>
            </div>
            <p dir="auto">{entry.body}</p>
              </Bubble></li>
            </Fragment>
          })}
        </ol>}
        {messages.isSuccess && !timeline.length && <p>هنوز پیامی در این گفت‌وگو نیست.</p>}
      </section>
      <Composer<Message> path={messagesPath} hidden={!canReply} blocked={!detail.isSuccess || !messages.data || (messages.isError && !messages.isFetchNextPageError)}
        onConflict={retryBoth}
        onConfirmed={async () => {
          void cache.invalidateQueries({ queryKey: listKey })
          await retryBoth()
        }} />
      {!canReply && <Alert tone="neutral">{item.status === 'ended' ? 'این گفت‌وگو پایان یافته است.' : 'در حال حاضر امکان فرستادن پیام در این گفت‌وگو وجود ندارد.'}</Alert>}
      {!canReply && <div><Button variant="outline" asChild><Link to={`${root}/new`}>گفت‌وگوی جدید</Link></Button></div>}
    </Card>
  </Frame>
}

function Composer<T extends { id: string }>({ path, categories = [], categoryNotice, hidden, blocked, onConflict, onConfirmed }: {
  path: string; categories?: Category[]; categoryNotice?: ReactNode; hidden?: boolean; blocked?: boolean
  onConflict?: () => Promise<unknown>; onConfirmed: (receipt: T) => void | Promise<void>
}) {
  const inputId = useId()
  const [draft, setDraft] = useState('')
  const [category, setCategory] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [feedback, setFeedback] = useState('')
  const [confirmed, setConfirmed] = useState(false)
  const [retry, setRetry] = useState(false)
  const attempt = useRef<Operation | null>(null)
  const inFlight = useRef<AbortController | null>(null)
  const expired = useRef(false)
  useEffect(() => {
    const clear = () => {
      inFlight.current?.abort()
      attempt.current = null
    }
    const expire = () => {
      expired.current = true
      clear()
      setDraft('')
      setCategory(undefined)
      setFeedback('')
      setConfirmed(false)
      setRetry(false)
    }
    window.addEventListener('ry:expired', expire)
    return () => {
      window.removeEventListener('ry:expired', expire)
      clear()
    }
  }, [])

  async function send(event: FormEvent) {
    event.preventDefault()
    if (expired.current || inFlight.current || hidden || blocked) return
    const body = draft.trim()
    if (!body || body.length > maxBody) return
    const categoryCode = categories.some(option => option.code === category) ? category : undefined
    let op = attempt.current
    if (!op) {
      try {
        op = { key: secureUuid(), payload: categoryCode ? { body, categoryCode } : { body } }
      } catch {
        setFeedback('ارسال امن پیام در این مرورگر ممکن نیست.')
        return
      }
    }
    const controller = new AbortController()
    inFlight.current = controller
    setBusy(true)
    setFeedback('')
    setConfirmed(false)
    try {
      let receipt: T
      try {
        receipt = await api.post<T>(path, op.payload, op.key, controller.signal)
        if (!receipt || typeof receipt.id !== 'string' || !receipt.id || (path === conversations && !uuid.test(receipt.id))) {
          throw new ApiError('invalid')
        }
      } catch (error) {
        if (controller.signal.aborted) return
        const status = error instanceof ApiError && error.kind === 'http' ? error.status : undefined
        const uncertain = status === undefined || status >= 500 || status === 408
        if (uncertain || status === 429) {
          attempt.current = op
          setRetry(true)
          setFeedback(uncertain
            ? 'مشخص نیست پیام ثبت شده باشد. برای جلوگیری از ارسال تکراری، فقط همین پیام را دوباره بفرستید.'
            : writeMessage(error))
        } else {
          attempt.current = null
          setRetry(false)
          setFeedback(path !== conversations && inaccessible(error) ? unavailable : writeMessage(error))
          if (status === 409 || (path !== conversations && inaccessible(error))) await onConflict?.()
        }
        return
      }
      if (controller.signal.aborted) return
      attempt.current = null
      setRetry(false)
      setDraft('')
      setCategory(undefined)
      setConfirmed(true)
      await onConfirmed(receipt)
    } finally {
      if (inFlight.current === controller) inFlight.current = null
      if (!controller.signal.aborted) setBusy(false)
    }
  }

  if (hidden) return null
  return <form className="support-composer stack" onSubmit={send}>
    {categoryNotice}
    {categories.length > 0 && <fieldset className="support-topics" disabled={busy || retry}>
      <legend>موضوع پیشنهادی (اختیاری)</legend>
      {categories.map(option => <Button type="button" variant={category === option.code ? 'primary' : 'outline'}
        aria-pressed={category === option.code} key={option.code}
        onClick={() => setCategory(category === option.code ? undefined : option.code)}>{option.label}</Button>)}
    </fieldset>}
    {feedback && <Alert tone="danger">{feedback}</Alert>}
    {confirmed && <p role="status">پیام فرستاده شد.</p>}
    <label htmlFor={inputId}>پیام شما</label>
    <div className="support-input-row">
      <textarea id={inputId} dir="auto" rows={2} maxLength={maxBody} readOnly={busy || retry} value={draft}
        onChange={event => { setDraft(event.target.value); setFeedback(''); setConfirmed(false) }} />
      <Button type="submit" disabled={busy || blocked || !draft.trim()}>
        <Send size={17} aria-hidden />{busy ? 'در حال ارسال…' : retry ? 'تلاش دوباره برای ارسال' : 'ارسال پیام'}
      </Button>
    </div>
  </form>
}

// Account owns and keys the surrounding private query provider by authenticated session.
export function SupportCenter() {
  const { pathname } = useLocation()
  const { id } = useParams()
  if (pathname.replace(/\/+$/, '').toLowerCase() === `${root}/new`) return <NewConversation />
  if (!id) return <ConversationList />
  return uuid.test(id) ? <Conversation key={id} id={id} />
    : <Frame back title="گفت‌وگو"><ErrorState message={unavailable} /></Frame>
}
