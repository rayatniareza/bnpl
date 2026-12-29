import { useCallback, useState } from 'react'
import { secureUuid } from '@ry/api-client'
import { QRCodeSVG } from 'qrcode.react'
import { Link, useParams } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Button, Card, EmptyState, ErrorState, Input, PageHeader, Select, Spinner } from '@ry/ui'
import { formatToman, latinDigits, persianDigits } from '@ry/localization'
import {
  api,
  merchantPath,
  message,
  useMerchant,
  useMerchantQuery,
  type Branch,
  type Terminal,
} from './api'

type Order = {
  id: string
  number: string
  reference: string
  description: string
  status: string
  grossRial: string
  commissionRial: string
  merchantNetRial: string
  expiresAtUtc: string
  checkoutToken: string | null
}
const amount = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
const gatewayBase = () => import.meta.env.RY_HTTP_DEMO === '1'
  ? `${window.location.origin}/gateway`
  : new URL(import.meta.env.VITE_GATEWAY_URL || 'http://localhost:5175').origin
const states: Record<string, string> = {
  AwaitingCustomer: 'در انتظار مشتری',
  CheckoutStarted: 'آغاز خرید',
  CreditReserved: 'رزرو اعتبار',
  AwaitingInitialPayment: 'در انتظار پرداخت',
  ProcessingConfirmation: 'در حال ثبت',
  Confirmed: 'تأیید شده',
  PendingResolution: 'نیاز به بررسی',
  Cancelled: 'لغو شده',
  CancelRequested: 'در انتظار ثبت لغو',
  LatePaymentRefundDue: 'دریافت پس از مهلت؛ در انتظار بازپرداخت وجه',
  Failed: 'ناموفق',
  Expired: 'منقضی',
  Refunded: 'مرجوعی کامل',
  PartiallyRefunded: 'مرجوعی جزئی',
  Requested: 'در انتظار ثبت مرجوعی',
  CashPending: 'در انتظار بازپرداخت وجه',
  CashFailed: 'بازپرداخت ناموفق؛ بدهی باقی است',
  Completed: 'تکمیل‌شده',
}

type Refund = {
  id: string
  grossRial: string
  principalRial: string
  cashRial: string
  status: string
}
type RefundLine = { productReference: string; description: string; originalQuantity: number; claimedQuantity: number; totalRial: string }
type RefundOptions = { canRequest: boolean; remainingRial: string; lines: RefundLine[] }
type RefundDraft = { amountRial: string; reason: string; simulation: string; items?: { productReference: string; quantity: number }[] }
function Returns({ order, refresh }: { order: Order; refresh: () => void }) {
  const { merchantId } = useMerchant()
  const resource = `orders/${order.id}/refunds`
  const rows = useMerchantQuery<Refund[]>(resource)
  const options = useMerchantQuery<RefundOptions>(`orders/${order.id}/refund-options`)
  const [key, setKey] = useState(secureUuid)
  const [mode, setMode] = useState('partial')
  const [draft, setDraft] = useState<RefundDraft | null>(null)
  const [validation, setValidation] = useState('')
  const [revision, setRevision] = useState(0)
  const request = useMutation({
    mutationFn: (data: RefundDraft) => api.post<Refund>(merchantPath(merchantId, resource), data, key),
    retry: false,
    onSuccess: async () => {
      await rows.refetch()
      await options.refetch()
      setKey(secureUuid())
      setDraft(null)
      setMode('partial')
      setRevision(value => value + 1)
      refresh()
    },
  })
  return (
    <section className="stack">
      <h3>مرجوعی‌های سفارش</h3>
      {rows.isError && <ErrorState message={message(rows.error)} retry={rows.refetch} />}
      {rows.isPending && <Spinner />}
      {rows.data?.length === 0 && <p>درخواستی ثبت نشده است.</p>}
      {rows.data?.map((row) => (
        <div key={row.id}>
          <strong>{states[row.status] ?? row.status}</strong> · {amount(row.grossRial)}
          <p>
            اصلاح اصل بدهی: {amount(row.principalRial)} · بازپرداخت وجه: {amount(row.cashRial)}
          </p>
        </div>
      ))}
      {options.isError && <ErrorState message={message(options.error)} retry={options.refetch} />}
      {options.isPending && <Spinner />}
      {options.data?.canRequest && <p>حداکثر مبلغ قابل مرجوعی: <strong>{amount(options.data.remainingRial)}</strong></p>}
      {options.data?.canRequest && (
          <form
            key={revision}
            className={draft ? undefined : 'stack'}
            hidden={draft !== null}
            onSubmit={(event) => {
              event.preventDefault()
              if (!options.data?.canRequest || draft || request.isPending) return
              const data = new FormData(event.currentTarget)
              try {
                const reason = String(data.get('reason') ?? '').trim()
                if (!reason) throw new Error('دلیل مرجوعی را وارد کنید.')
                const remaining = BigInt(options.data.remainingRial)
                let total = mode === 'full' ? remaining : mode === 'partial' ? integer(data.get('amount')) : 0n
                const items = mode === 'items' ? options.data.lines.flatMap((line, index) => {
                  const raw = String(data.get(`quantity-${index}`) ?? '')
                  if (raw === '' || raw === '0') return []
                  const quantity = Number(raw)
                  if (!Number.isInteger(quantity) || quantity <= 0 || quantity > line.originalQuantity - line.claimedQuantity)
                    throw new Error('تعداد انتخاب‌شده بیشتر از تعداد قابل مرجوعی است.')
                  const allocated = (count: number) => BigInt(line.totalRial) * BigInt(count) / BigInt(line.originalQuantity)
                  total += allocated(line.claimedQuantity + quantity) - allocated(line.claimedQuantity)
                  return [{ productReference: line.productReference, quantity }]
                }) : undefined
                if (total <= 0n || total > remaining) throw new Error('مبلغ یا تعداد کالاهای انتخاب‌شده خارج از محدوده قابل مرجوعی است.')
                setValidation('')
                setDraft({ amountRial: total.toString(), reason, simulation: String(data.get('simulation') ?? 'success'), ...(items && { items }) })
              } catch (error) {
                setValidation(error instanceof Error ? error.message : 'اطلاعات مرجوعی معتبر نیست.')
              }
            }}
          >
            <Select label="نوع مرجوعی" value={mode} onChange={event => setMode(event.currentTarget.value)}>
              <option value="partial">بخشی از مبلغ</option>
              <option value="full">تمام مانده قابل مرجوعی</option>
              {options.data.lines.length > 0 && <option value="items">بر اساس کالا</option>}
            </Select>
            {mode === 'partial' && <Input
              label="مبلغ مرجوعی (ریال)"
              name="amount"
              inputMode="numeric"
              dir="ltr"
              required
            />}
            {mode === 'items' && options.data.lines.map((line, index) => <fieldset className="stack" key={line.productReference}>
              <legend>{line.description} · <bdi>{line.productReference}</bdi></legend>
              <Input label={`تعداد مرجوعی ${line.description} (${line.productReference})`} name={`quantity-${index}`} type="number" min={0} max={line.originalQuantity - line.claimedQuantity} defaultValue={0} />
            </fieldset>)}
            <Input label="دلیل مرجوعی" name="reason" maxLength={500} required />
            <label className="stack">
              نتیجه شبیه‌سازی بازپرداخت
              <select name="simulation">
                <option value="success">موفق</option>
                <option value="failure">ناموفق</option>
                <option value="unknown">نامشخص</option>
                <option value="delayed">تأیید با تأخیر</option>
              </select>
            </label>
            {validation && <p role="alert">{validation}</p>}
            <Button type="submit">بازبینی مرجوعی</Button>
          </form>
        )}
      {draft && <section className="stack" aria-label="بازبینی مرجوعی">
        <h4>بازبینی مرجوعی آزمایشی</h4>
        <p>مبلغ مرجوعی: <strong>{amount(draft.amountRial)}</strong></p>
        <p>دلیل: {draft.reason}</p>
        {draft.items && <ul>{draft.items.map(item => <li key={item.productReference}><bdi>{item.productReference}</bdi> · {persianDigits(String(item.quantity))} عدد</li>)}</ul>}
        <p>پس از بررسی، مرجوعی می‌تواند مطالبات پذیرنده را کاهش دهد یا پس از تسویه برای پذیرنده بدهی ایجاد کند. بازپرداخت وجه به مشتری تا تأیید پرداخت تکمیل نمی‌شود.</p>
        {request.isError && <p role="alert">{message(request.error)} سابقه مرجوعی را بررسی کنید. ارسال دوباره این درخواست از همان شناسه استفاده می‌کند.</p>}
        <Button disabled={request.isPending} onClick={() => request.mutate(draft)}>درخواست مرجوعی آزمایشی</Button>
        {!request.isError && <Button variant="ghost" disabled={request.isPending} onClick={() => setDraft(null)}>ویرایش مرجوعی</Button>}
        {request.isError && <Button variant="outline" disabled={request.isPending} onClick={() => { void rows.refetch(); void options.refetch() }}>تازه‌سازی سابقه مرجوعی</Button>}
      </section>}
    </section>
  )
}

function Sale({ order, refresh }: { order: Order; refresh: () => void }) {
  const { merchantId } = useMerchant()
  const [copy, setCopy] = useState<'copied' | 'manual' | null>(null)
  const url = order.checkoutToken ? `${gatewayBase()}/checkout/${encodeURIComponent(order.checkoutToken)}` : null
  const selectManualLink = useCallback((input: HTMLInputElement | null) => {
    input?.focus()
    input?.select()
  }, [])
  const cancel = useMutation({
    mutationFn: () => api.post(merchantPath(merchantId, `orders/${order.id}/cancel`)),
    onSuccess: refresh,
    retry: false,
  })
  return (
    <Card className="stack">
      <div className="between">
        <bdi>{order.number}</bdi>
        <strong>{states[order.status]}</strong>
      </div>
      <h2>
        فاکتور <bdi>{order.reference}</bdi>
      </h2>
      <p>{order.description}</p>
      <div className="between">
        <span>خرید</span>
        <b>{amount(order.grossRial)}</b>
      </div>
      <div className="between">
        <span>کارمزد قرارداد</span>
        <span>{amount(order.commissionRial)}</span>
      </div>
      <div className="between">
        <span>خالص در صورت تأیید</span>
        <span>{amount(order.merchantNetRial)}</span>
      </div>
      {url && (
        <>
          <p>
            اعتبار لینک تا{' '}
            {new Date(order.expiresAtUtc).toLocaleString('fa-IR', { timeZone: 'Asia/Tehran' })}
          </p>
          <QRCodeSVG value={url} size={176} marginSize={4} title="رمزینه لینک پرداخت" />
          <a href={url} target="_blank" rel="noreferrer" dir="ltr" className="break-all">
            {url}
          </a>
          <div className="row">
            <Button
              onClick={async () => {
                try {
                  if (typeof navigator.clipboard?.writeText !== 'function') {
                    setCopy('manual')
                    return
                  }
                  await navigator.clipboard.writeText(url)
                  setCopy('copied')
                } catch {
                  setCopy('manual')
                }
              }}
            >
              کپی لینک پرداخت
            </Button>
            <Button
              variant="outline"
              disabled={cancel.isPending}
              onClick={() => {
                if (window.confirm('سفارش لغو شود؟')) cancel.mutate()
              }}
            >
              لغو سفارش
            </Button>
          </div>
          <small role="status">{copy === 'copied' ? 'لینک کپی شد' : copy === 'manual' ? 'لینک را به‌صورت دستی کپی کنید' : ''}</small>
          {copy === 'manual' && <Input
            label="لینک پرداخت"
            value={url}
            readOnly
            dir="ltr"
            ref={selectManualLink}
          />}
          {cancel.isError && <p role="alert">{message(cancel.error)}</p>}
        </>
      )}
      {['Confirmed', 'PartiallyRefunded', 'Refunded'].includes(order.status) && (
        <Returns order={order} refresh={refresh} />
      )}
    </Card>
  )
}

type Payable = {
  orderId: string
  journalId: string
  eligibleOn: string | null
  payableRial: string
  paidRial: string
  receivableRial: string
  batchId: string | null
}
export function Payables() {
  const { branchId } = useMerchant()
  const [page, setPage] = useState(1)
  const rows = useMerchantQuery<Payable[]>('payables', true, { page: String(page) })
  if (rows.isPending) return <Spinner />
  if (rows.isError) return <ErrorState message={message(rows.error)} retry={rows.refetch} />
  return (
    <section className="stack">
      <h2>مطالبات و تسویه‌های آزمایشی</h2>
      {branchId === null && <Link to="/settlement/statements">صورت‌حساب‌های تسویه</Link>}
      <Button variant="outline" onClick={() => void rows.refetch()}>
        تازه‌سازی وضعیت
      </Button>
      {!rows.data.length && (
        <EmptyState title="مطالبه‌ای ثبت نشده است">
          پس از تأیید خرید، مانده سفارش در اینجا نمایش داده می‌شود.
        </EmptyState>
      )}
      {rows.data.map((row) => (
        <Card className="stack" key={row.orderId}>
          <h3>
            <Link to={`/orders/${row.orderId}`}>سفارش <bdi className="break-all">{row.orderId}</bdi></Link>
          </h3>
          <p>
            مانده قابل پرداخت: {amount(row.payableRial)} · پرداخت‌شده: {amount(row.paidRial)} · بدهی
            پذیرنده: {amount(row.receivableRial)}
          </p>
          <p>
            تاریخ احراز شرایط:{' '}
            {row.eligibleOn
              ? new Date(`${row.eligibleOn}T00:00:00Z`).toLocaleDateString('fa-IR-u-ca-persian', {
                  timeZone: 'Asia/Tehran',
                })
              : 'تعیین نشده'}
          </p>
          <p>
            سند خرید: <bdi>{row.journalId}</bdi>
          </p>
          {row.batchId && (
            <p>
              دسته تسویه: <bdi>{row.batchId}</bdi>
              {branchId === null && <> · <Link to={`/settlement/statements/${row.batchId}`}>مشاهده صورت‌حساب</Link></>}
            </p>
          )}
        </Card>
      ))}
      {(page > 1 || rows.data.length === 50) && <div className="between">
        <Button disabled={page === 1} onClick={() => setPage(current => current - 1)}>قبلی</Button>
        <span>صفحه {persianDigits(String(page))}</span>
        <Button disabled={rows.data.length < 50 || page >= 100000} onClick={() => setPage(current => current + 1)}>بعدی</Button>
      </div>}
    </section>
  )
}

type InvoiceItem = { productReference: string; description: string; quantity: number; unitPriceRial: string; discountRial: string }
type InvoiceDraft = { reference: string; description: string; branchId: string; terminalId: string; validMinutes: number; amountRial: string; items: InvoiceItem[] }
const maxRial = 9223372036854775807n
const integer = (entry: FormDataEntryValue | null) => {
  const raw = latinDigits(String(entry ?? '')).replace(/[٬, ]/g, '')
  if (!/^\d{1,19}$/.test(raw) || BigInt(raw) > maxRial) throw new Error('مبلغ ریالی معتبر نیست.')
  return BigInt(raw)
}

export function CreateOrder() {
  const merchant = useMerchant()
  const branches = useMerchantQuery<Branch[]>('branches')
  const terminals = useMerchantQuery<Terminal[]>('terminals')
  const [branch, setBranch] = useState(merchant.branchId ?? '')
  const [key, setKey] = useState(secureUuid)
  const [lines, setLines] = useState<string[]>([])
  const [draft, setDraft] = useState<InvoiceDraft | null>(null)
  const [validation, setValidation] = useState('')
  const cache = useQueryClient()
  const create = useMutation({
    mutationFn: (data: InvoiceDraft) => api.post<Order>(merchantPath(merchant.merchantId, 'orders'), data, key),
    retry: false,
    onSuccess: () =>
      cache.invalidateQueries({ queryKey: [merchantPath(merchant.merchantId, 'orders')] }),
  })
  const reset = () => {
    setKey(secureUuid())
    setDraft(null)
    setLines([])
    setValidation('')
    create.reset()
  }
  if (create.data)
    return (
      <div className="stack">
        <Sale order={create.data} refresh={reset} />
        <Button onClick={reset}>سفارش جدید</Button>
      </div>
    )
  if (
    !['MerchantOwner', 'MerchantManager', 'BranchManager', 'Cashier'].includes(merchant.role) ||
    merchant.merchantStatus !== 'Active'
  )
    return (
      <EmptyState title="امکان ایجاد سفارش ندارید">
        وضعیت پذیرنده و دسترسی فروش را بررسی کنید.
      </EmptyState>
    )
  if (branches.isError || terminals.isError)
    return (
      <ErrorState
        message="دریافت شعب و ترمینال‌ها ممکن نشد"
        retry={() => {
          void branches.refetch()
          void terminals.refetch()
        }}
      />
    )
  return (
    <Card>
      <form
        className={draft ? undefined : 'stack'}
        hidden={draft !== null}
        onSubmit={(e) => {
          e.preventDefault()
          if (draft || create.isPending) return
          const data = new FormData(e.currentTarget)
          try {
            const items = lines.map(id => {
              const quantity = Number(latinDigits(String(data.get(`${id}-quantity`))))
              const unitPriceRial = integer(data.get(`${id}-price`))
              const discountRial = integer(data.get(`${id}-discount`))
              const description = String(data.get(`${id}-description`)).trim()
              const productReference = String(data.get(`${id}-reference`)).trim()
              if (!productReference || !description || !Number.isInteger(quantity) || quantity < 1 || quantity > 2147483647 ||
                unitPriceRial * BigInt(quantity) > maxRial || unitPriceRial * BigInt(quantity) <= discountRial)
                throw new Error('کد، شرح، تعداد، مبلغ و تخفیف ردیف‌های فاکتور را بررسی کنید.')
              return { productReference, description, quantity, unitPriceRial: unitPriceRial.toString(), discountRial: discountRial.toString() }
            })
            const total = items.length ? items.reduce((sum, item) => sum + BigInt(item.quantity) * BigInt(item.unitPriceRial) - BigInt(item.discountRial), 0n) : integer(data.get('amount'))
            if (total <= 0n || total > maxRial || new Set(items.map(item => item.productReference)).size !== items.length)
              throw new Error('جمع فاکتور یا کد یکتای ردیف‌ها معتبر نیست.')
            const reference = String(data.get('reference')).trim()
            const description = String(data.get('description')).trim()
            if (!reference || !description) throw new Error('شماره فاکتور و شرح سفارش را وارد کنید.')
            setValidation('')
            setDraft({ reference, description, branchId: branch, terminalId: String(data.get('terminalId')),
              validMinutes: Number(data.get('minutes')), amountRial: total.toString(), items })
          } catch (error) {
            setValidation(error instanceof Error ? error.message : 'اطلاعات فاکتور معتبر نیست.')
          }
        }}
      >
        <h2>ایجاد سفارش آزمایشی</h2>
        <Input name="reference" label="شماره فاکتور پذیرنده" required maxLength={100} />
        {lines.length === 0 && <Input name="amount" label="مبلغ خرید (ریال)" inputMode="numeric" dir="ltr" required />}
        <Input name="description" label="شرح سفارش" required maxLength={500} />
        {lines.map((id, index) => <fieldset className="stack" key={id}>
          <legend>ردیف فاکتور {persianDigits(String(index + 1))}</legend>
          <Input name={`${id}-reference`} label="کد کالا" required maxLength={100} />
          <Input name={`${id}-description`} label="شرح کالا" required maxLength={200} />
          <Input name={`${id}-quantity`} label="تعداد" type="number" min={1} max={2147483647} defaultValue={1} required />
          <Input name={`${id}-price`} label="مبلغ واحد (ریال)" dir="ltr" inputMode="numeric" required />
          <Input name={`${id}-discount`} label="تخفیف کل ردیف (ریال)" dir="ltr" inputMode="numeric" defaultValue="0" required />
          <Button type="button" variant="outline" onClick={() => setLines(previous => previous.filter(line => line !== id))}>حذف ردیف {persianDigits(String(index + 1))}</Button>
        </fieldset>)}
        <Button type="button" variant="outline" disabled={lines.length >= 200} onClick={() => setLines(previous => [...previous, secureUuid()])}>افزودن ردیف فاکتور</Button>
        <div>
          <label htmlFor="order-branch">شعبه</label>
          <select
            id="order-branch"
            name="branchId"
            required
            className="w-full p-3"
            value={branch}
            onChange={(e) => setBranch(e.target.value)}
          >
            <option value="">انتخاب شعبه</option>
            {branches.data
              ?.filter((b) => b.status === 'Active')
              .map((b) => (
                <option key={b.id} value={b.id}>
                  {b.branchName}
                </option>
              ))}
          </select>
        </div>
        <div>
          <label htmlFor="order-terminal">ترمینال</label>
          <select id="order-terminal" required name="terminalId" className="w-full p-3" key={branch}>
            <option value="">انتخاب ترمینال</option>
            {terminals.data
              ?.filter((t) => t.branchId === branch && t.status === 'Active')
              .map((t) => (
                <option key={t.id} value={t.id}>
                  {t.terminalName}
                </option>
              ))}
          </select>
        </div>
        <Input
          type="number"
          name="minutes"
          label="اعتبار لینک (دقیقه)"
          min={1}
          max={1440}
          defaultValue={60}
          required
        />
        {validation && <p role="alert">{validation}</p>}
        <Button type="submit">بازبینی سفارش</Button>
      </form>
      {draft && <section className="stack" aria-label="بازبینی سفارش">
        <h2>بازبینی سفارش</h2>
        <p>شماره فاکتور: <bdi>{draft.reference}</bdi> · {draft.description}</p>
        <p>شعبه: {branches.data?.find(item => item.id === draft.branchId)?.branchName} · ترمینال: {terminals.data?.find(item => item.id === draft.terminalId)?.terminalName}</p>
        <p>مدت اعتبار لینک: {persianDigits(String(draft.validMinutes))} دقیقه</p>
        {draft.items.length > 0 && <ul>{draft.items.map(item => <li key={item.productReference}>{item.description} · {persianDigits(String(item.quantity))} عدد · {amount((BigInt(item.quantity) * BigInt(item.unitPriceRial) - BigInt(item.discountRial)).toString())}</li>)}</ul>}
        <p>مبلغ خرید: <strong>{amount(draft.amountRial)}</strong></p>
        {create.isError && <p role="alert">{message(create.error)} ابتدا سفارش‌ها را بررسی کنید؛ ارسال دوباره بدون تغییر، همان شناسه درخواست را به کار می‌برد.</p>}
        <Button disabled={create.isPending} onClick={() => create.mutate(draft)}>ایجاد سفارش و لینک پرداخت</Button>
        {!create.isError && <Button variant="ghost" disabled={create.isPending} onClick={() => setDraft(null)}>ویرایش اطلاعات سفارش</Button>}
        {create.isError && <Link to="/orders">بررسی سفارش‌ها</Link>}
      </section>}
    </Card>
  )
}

function MerchantOrderList({ confirmed = false, refunds = false }: { confirmed?: boolean; refunds?: boolean }) {
  const merchant = useMerchant()
  const [page, setPage] = useState(1)
  const [filters, setFilters] = useState<Record<string, string>>({})
  const [branch, setBranch] = useState('')
  const branches = useMerchantQuery<Branch[]>('branches')
  const terminals = useMerchantQuery<Terminal[]>('terminals')
  const orders = useMerchantQuery<Order[]>('orders', true, { ...filters, page: String(page), ...(confirmed && { confirmed: 'true' }) })
  return (
    <section className="stack">
      <PageHeader title={refunds ? 'مرجوعی‌ها' : confirmed ? 'تراکنش‌ها' : 'سفارش‌ها'} />
      {refunds && <p>برای ثبت یا پیگیری مرجوعی، جزئیات خرید تأییدشده را باز کنید.</p>}
      <div className="row">
        {!confirmed && merchant.merchantStatus === 'Active' && ['MerchantOwner', 'MerchantManager', 'BranchManager', 'Cashier'].includes(merchant.role) && <Button asChild>
          <Link to="/links">ایجاد سفارش</Link>
        </Button>}
        <Button variant="outline" onClick={() => void orders.refetch()}>
          تازه‌سازی
        </Button>
      </div>
      <Card><form className="stack" onReset={() => { setBranch(''); setFilters({}); setPage(1) }} onSubmit={event => {
        event.preventDefault()
        setFilters(Object.fromEntries([...new FormData(event.currentTarget)].map(([key, value]) => [key, String(value).trim()]).filter(([, value]) => value)))
        setPage(1)
      }}>
        <div className="cards">
          <Input name="reference" label="شماره فاکتور یا سفارش" maxLength={100} />
          <Select name="status" label="وضعیت"><option value="">همه وضعیت‌ها</option>{Object.entries(states)
            .filter(([state]) => !confirmed || ['Confirmed', 'PartiallyRefunded', 'Refunded'].includes(state))
            .map(([state, title]) => <option key={state} value={state}>{title}</option>)}</Select>
          <Select name="branchId" label="شعبه" value={branch} onChange={event => setBranch(event.currentTarget.value)}>
            <option value="">همه شعب مجاز</option>{branches.data?.map(item => <option key={item.id} value={item.id}>{item.branchName}</option>)}
          </Select>
          <Select name="terminalId" label="ترمینال" key={branch}>
            <option value="">همه ترمینال‌های مجاز</option>{terminals.data?.filter(item => !branch || item.branchId === branch).map(item =>
              <option key={item.id} value={item.id}>{item.terminalName}</option>)}
          </Select>
          <Input name="from" label={confirmed ? 'از تاریخ تأیید (میلادی)' : 'از تاریخ ایجاد (میلادی)'} type="date" min="1900-01-01" />
          <Input name="through" label={confirmed ? 'تا تاریخ تأیید (میلادی)' : 'تا تاریخ ایجاد (میلادی)'} type="date" min="1900-01-01" />
        </div>
        <div className="row"><Button type="submit">اعمال فیلترها</Button><Button type="reset" variant="outline">پاک کردن فیلترها</Button></div>
      </form></Card>
      {orders.isPending ? <Spinner /> : orders.isError ? <ErrorState message={message(orders.error)} retry={orders.refetch} /> : <>
      {orders.data.length === 0 ? <EmptyState title="نتیجه‌ای در این صفحه نیست">برای مشاهده سفارش‌های دیگر، فیلترها یا شماره صفحه را تغییر دهید.</EmptyState>
      : confirmed ? <ul className="stack" aria-label="خریدهای تأییدشده">
        {orders.data.map(row => <li key={row.id}><Card className="stack">
          <h2>فاکتور <bdi>{row.reference}</bdi></h2>
          <p>مبلغ خرید: {amount(row.grossRial)} · کارمزد: {amount(row.commissionRial)} · خالص اولیه: {amount(row.merchantNetRial)}</p>
          <p>{states[row.status] ?? row.status}</p>
          <Link to={`/orders/${row.id}`}>جزئیات سفارش <bdi>{row.number}</bdi></Link>
        </Card></li>)}
      </ul> : (
        <div className="cards">
          {orders.data.map((x) => (
            <Card className="stack" key={x.id}>
              <h2><bdi>{x.number}</bdi></h2><p>فاکتور <bdi>{x.reference}</bdi> · {amount(x.grossRial)}</p>
              <p>{states[x.status] ?? x.status}</p><Link to={`/orders/${x.id}`}>جزئیات سفارش <bdi>{x.number}</bdi></Link>
            </Card>
          ))}
        </div>
      )}
      {(page > 1 || orders.data.length === 50) && <div className="between">
        <Button disabled={page === 1} onClick={() => setPage(current => current - 1)}>قبلی</Button>
        <span>صفحه {persianDigits(String(page))}</span>
        <Button disabled={orders.data.length < 50 || page === 100000} onClick={() => setPage(current => current + 1)}>بعدی</Button>
      </div>}
      </>}
    </section>
  )
}

export function Orders() { return <MerchantOrderList /> }

export function OrderDetail() {
  const { id } = useParams()
  const order = useMerchantQuery<Order>(`orders/${encodeURIComponent(id ?? '')}`, Boolean(id))
  return <section className="stack"><PageHeader title="جزئیات سفارش" />
    <Link to="/orders">همه سفارش‌ها</Link>
    {order.isPending ? <Spinner /> : order.isError ? <ErrorState message={message(order.error)} retry={order.refetch} />
      : <Sale order={order.data} refresh={() => void order.refetch()} />}
  </section>
}

export function Transactions() { return <MerchantOrderList confirmed /> }
export function RefundOrders() { return <MerchantOrderList confirmed refunds /> }
