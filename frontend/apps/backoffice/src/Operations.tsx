import { useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router'
import { useMutation } from '@tanstack/react-query'
import { Button, Card, EmptyState, Input, PageHeader } from '@ry/ui'
import { formatToman, latinDigits } from '@ry/localization'
import { admin, api, errorText, Resource, useStaff } from './common'

import { amountText, labels } from './finance/amount'
import { ReconciliationCase, ReconciliationCases, type StatementCase } from './ReconciliationCase'

const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
const controlMoney = (value: string) =>
  /^-?\d+$/.test(value) ? `${amountText(value, 'Toman')} ${labels.Toman}` : 'مبلغ نامعتبر'
const states: Record<string, string> = {
  PendingApproval: 'در انتظار تأیید',
  Approved: 'تأییدشده',
  Processing: 'در حال ثبت',
  PendingResolution: 'نیازمند بررسی',
  Completed: 'تکمیل‌شده',
  DestinationChanged: 'مقصد تغییر کرده است',
  Failed: 'ناموفق',
  Succeeded: 'موفق',
  Cancelled: 'لغوشده',
  Pending: 'در انتظار',
  Matched: 'مطابق',
  AmountMismatch: 'مغایرت مبلغ',
  MissingProviderRecord: 'بدون مدرک ارائه‌دهنده',
  PendingInvestigation: 'در انتظار بررسی',
  Duplicate: 'تکراری',
}
const state = (value: string) => states[value] ?? value

type Payment = {
  id: string
  businessId: string
  purpose: string
  amountRial: string
  status: string
  providerReference: string | null
}
const paymentsPath = `${admin}/payments`
const depositable = new Set([
  'PurchaseInitialPayment',
  'InstallmentRepayment',
  'PartialRepayment',
  'EarlySettlement',
])

export function PaymentOperations() {
  const { id } = useParams()
  const { can } = useStaff()
  const [revision, revise] = useState(0)
  const command = useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'inquire' | 'deposit' }) =>
      api.post(`${paymentsPath}/${id}/${action}`),
    onSuccess: () => revise((n) => n + 1),
    retry: false,
  })
  return (
    <section className="stack">
      <PageHeader title="تراکنش‌های آزمایشی" />
      <Button variant="outline" onClick={() => revise((n) => n + 1)}>
        تازه‌سازی وضعیت
      </Button>
      {command.isSuccess && <p role="status">درخواست ثبت شد. وضعیت پردازش را تازه‌سازی کنید.</p>}
      {command.isError && <p role="alert">{errorText(command.error)}</p>}
      {id && <Link to="/transactions">همه تراکنش‌ها</Link>}
      {id && <Resource<{ deposit: { journalId: string | null } | null }> path={`${paymentsPath}/${encodeURIComponent(id)}/deposit`} revision={revision}>
        {({ deposit }) => !deposit ? null : deposit.journalId ? (
          <Card className="stack"><p>واریز آزمایشی ثبت شد.</p>
            {can('finance.journals.read') && <Link to={`/finance/journals/${deposit.journalId}`}>سند واریز</Link>}
          </Card>
        ) : <p role="status">واریز در انتظار بررسی و ثبت حسابداری است.</p>}
      </Resource>}
      <Resource<Payment | Payment[]> path={id ? `${paymentsPath}/${encodeURIComponent(id)}` : paymentsPath} revision={revision}>
        {(data) => {
          const items = Array.isArray(data) ? data : [data]
          return (
          items.length ? (
            items.map((item) => (
              <Card className="stack" key={item.id}>
                <h2>
                  {money(item.amountRial)} · {state(item.status)}
                </h2>
                <p>
                  نوع: <bdi>{item.purpose}</bdi> · شناسه عملیات: <bdi>{item.businessId}</bdi>
                </p>
                {item.providerReference && (
                  <p>
                    شناسه ارائه‌دهنده: <bdi>{item.providerReference}</bdi>
                  </p>
                )}
                {item.status === 'PendingResolution' && can('payments.inquire') && (
                  <Button
                    disabled={command.isPending}
                    onClick={() => command.mutate({ id: item.id, action: 'inquire' })}
                  >
                    استعلام نتیجه
                  </Button>
                )}
                {item.status === 'Succeeded' &&
                  depositable.has(item.purpose) &&
                  can('payments.deposit') && (
                    <Button
                      disabled={command.isPending}
                      onClick={() => {
                        if (window.confirm('واریز آزمایشی این پرداخت بررسی و ثبت شود؟'))
                          command.mutate({ id: item.id, action: 'deposit' })
                      }}
                    >
                      درخواست ثبت واریز
                    </Button>
                  )}
              </Card>
            ))
          ) : (
            <EmptyState title="تراکنشی ثبت نشده است">
              تراکنش‌های تأییدشده و در انتظار بررسی در اینجا دیده می‌شوند.
            </EmptyState>
          )
          )
        }}
      </Resource>
    </section>
  )
}

type Loan = {
  id: string
  number: string
  orderId: string
  financedRial: string
  outstandingRial: string
  installments: { id: string; number: number; dueDate: string; remainingRial: string }[]
}
export function LoanOperations() {
  const { id } = useParams()
  return (
    <section className="stack">
      <PageHeader title="قراردادها و اقساط" />
      {id && <Link to="/contracts">همه قراردادها</Link>}
      <Resource<Loan[]> path={`${admin}/loans${id ? `?id=${encodeURIComponent(id)}` : ''}`}>
        {(items) =>
          items.length ? (
            items.map((loan) => (
              <Card key={loan.id} className="stack">
                <h2>
                  <bdi>{loan.number}</bdi>
                </h2>
                <p>
                  سفارش: <bdi>{loan.orderId}</bdi>
                </p>
                <p>
                  اصل تأمین‌شده: {money(loan.financedRial)} · مانده: {money(loan.outstandingRial)}
                </p>
                <ol className="stack">
                  {loan.installments.map((part) => (
                    <li key={part.id}>
                      قسط {part.number.toLocaleString('fa-IR')} ·{' '}
                      {new Date(`${part.dueDate}T00:00:00Z`).toLocaleDateString(
                        'fa-IR-u-ca-persian',
                        { timeZone: 'Asia/Tehran' },
                      )}{' '}
                      · مانده {money(part.remainingRial)}
                    </li>
                  ))}
                </ol>
              </Card>
            ))
          ) : (
            <EmptyState title="قراردادی ثبت نشده است">
              قرارداد پس از تأیید خرید نمایش داده می‌شود.
            </EmptyState>
          )
        }
      </Resource>
    </section>
  )
}

type Collection = {
  installmentId: string
  loanId: string
  dueDate: string
  daysPastDue: number
  bucket: string
  remainingRial: string
  cleared: boolean
}
type Contact = { id: string; note: string; atUtc: string }
const cases = `${admin}/collections/cases`

function CaseReview({ row, saved }: { row: Collection; saved: () => void }) {
  const { can, id } = useStaff()
  const [history, showHistory] = useState(false)
  const review = useMutation({
    mutationFn: (body: {
      officerId?: string
      note: string
      followUp?: string
      promisedOn?: string
    }) => api.post(`${cases}/${row.installmentId}/review`, body),
    onSuccess: saved,
    retry: false,
  })
  return (
    <Card className="stack">
      <h2>{row.cleared ? 'تسویه‌شده' : `${row.daysPastDue.toLocaleString('fa-IR')} روز تأخیر`}</h2>
      <p>
        مانده اصل قسط: {money(row.remainingRial)} · طبقه: <bdi>{row.bucket}</bdi>
      </p>
      <p>
        قرارداد: <bdi>{row.loanId}</bdi>
      </p>
      <Button variant="outline" onClick={() => showHistory((value) => !value)}>
        تاریخچه پیگیری
      </Button>
      {history && (
        <Resource<Contact[]> path={`${cases}/${row.installmentId}/history`}>
          {(contacts) =>
            contacts.length ? (
              <ul className="stack">
                {contacts.map((contact) => (
                  <li key={contact.id}>
                    {contact.note} ·{' '}
                    {new Date(contact.atUtc).toLocaleString('fa-IR', { timeZone: 'Asia/Tehran' })}
                  </li>
                ))}
              </ul>
            ) : (
              <p>پیگیری ثبت نشده است.</p>
            )
          }
        </Resource>
      )}
      {!row.cleared && can('collections.manage') && (
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault()
            const fields = new FormData(event.currentTarget)
            review.mutate({
              officerId: id,
              note: String(fields.get('note') ?? ''),
              followUp: String(fields.get('followUp') ?? '') || undefined,
              promisedOn: String(fields.get('promisedOn') ?? '') || undefined,
            })
          }}
        >
          <Input name="note" label="یادداشت پیگیری داخلی" maxLength={500} required />
          <Input name="followUp" label="تاریخ پیگیری بعدی" type="date" />
          <Input name="promisedOn" label="تاریخ وعده پرداخت" type="date" />
          {review.isError && <p role="alert">{errorText(review.error)}</p>}
          <Button type="submit" disabled={review.isPending}>
            ثبت پیگیری به نام من
          </Button>
        </form>
      )}
    </Card>
  )
}

export function CollectionOperations() {
  const [revision, revise] = useState(0)
  const [page, setPage] = useState(1)
  return (
    <section className="stack">
      <PageHeader title="پرونده‌های وصول آزمایشی" />
      <Resource<Collection[]> revision={revision} path={`${cases}?page=${page}`}>
        {(rows) => (
          <>
            {rows.length ? (
              rows.map((row) => (
                <CaseReview key={row.installmentId} row={row} saved={() => revise((n) => n + 1)} />
              ))
            ) : (
              <EmptyState title="پرونده‌ای یافت نشد">
                پرونده‌ها بر اساس اقساط معوق ثبت می‌شوند.
              </EmptyState>
            )}
            <div className="row">
              <Button variant="outline" disabled={page === 1} onClick={() => setPage((n) => n - 1)}>
                صفحه قبل
              </Button>
              <Button
                variant="outline"
                disabled={rows.length < 50 || page === 100000}
                onClick={() => setPage((n) => n + 1)}
              >
                صفحه بعد
              </Button>
            </div>
          </>
        )}
      </Resource>
    </section>
  )
}

type Batch = {
  id: string
  merchantId: string
  amountRial: string
  status: string
  makerId: string
  approverId?: string | null
  journalId: string | null
  orders: string[]
}
const batchesPath = `${admin}/settlement/batches`

export function SettlementBatchDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  const [revision, revise] = useState(0)
  return <section className="stack">
    <Link to="/settlement">همه دسته‌های تسویه</Link>
    <Button variant="outline" onClick={() => revise(value => value + 1)}>تازه‌سازی وضعیت</Button>
    <Resource<{ batch: Batch; paymentId: string | null; providerStatus: string | null; hasVerifiedEvidence: boolean }>
      path={`${batchesPath}/${encodeURIComponent(id ?? '')}`} revision={revision}>
      {({ batch, paymentId, providerStatus, hasVerifiedEvidence }) => <>
        <Card className="stack">
          <h2 className="break-all"><bdi>{batch.id}</bdi></h2>
          <p>وضعیت دسته: {state(batch.status)} · مبلغ دسته: {controlMoney(batch.amountRial)}</p>
          <p>پذیرنده: {can('merchants.read') ? <Link to={`/merchants/${batch.merchantId}`}><bdi>{batch.merchantId}</bdi></Link> : <bdi>{batch.merchantId}</bdi>}</p>
          <p>درخواست‌کننده: <bdi>{batch.makerId}</bdi></p>
          {batch.approverId && <p>تأییدکننده: <bdi>{batch.approverId}</bdi></p>}
          <p>وضعیت پرداخت: {providerStatus ? state(providerStatus) : 'نتیجه پرداخت در دسترس نیست'}</p>
          {hasVerifiedEvidence && <p>مدرک موفقیت پرداخت تأیید شده است.</p>}
          {batch.status === 'PendingResolution' && <p role="status">نتیجه پرداخت قطعی نیست. پردازشگر همان پرداخت را پیگیری می‌کند؛ دسته یا پرداخت دیگری برای این مطالبات ایجاد نکنید.</p>}
          {batch.status === 'Failed' && <p>این دسته تسویه نشده است. پیش از آماده‌سازی دسته جدید، علت شکست و وضعیت مطالبات را بررسی کنید.</p>}
          {paymentId && can('payments.read') && <Link to={`/transactions/${paymentId}`}>جزئیات پرداخت و مدرک ارائه‌دهنده</Link>}
          {batch.journalId && can('finance.journals.read') && <Link to={`/finance/journals/${batch.journalId}`}>سند حسابداری تسویه</Link>}
        </Card>
        {can('orders.read') && batch.orders.length > 0 && <Card className="stack"><h2>سفارش‌های دسته</h2>
          <ul>{batch.orders.map(order => <li key={order}><Link to={`/orders/${order}`}><bdi>{order}</bdi></Link></li>)}</ul>
        </Card>}
      </>}
    </Resource>
  </section>
}

export function SettlementOperations() {
  const { permissions, id } = useStaff()
  const [revision, revise] = useState(0)
  const [key, setKey] = useState(() => crypto.randomUUID())
  const update = () => revise((n) => n + 1)
  const prepare = useMutation({
    mutationFn: (body: { merchantId: string; simulation: string }) =>
      api.post(batchesPath, body, key),
    onSuccess: () => {
      setKey(crypto.randomUUID())
      update()
    },
    retry: false,
  })
  const approval = useMutation({
    mutationFn: (batch: string) => api.post(`${batchesPath}/${batch}/approve`),
    onSuccess: update,
    retry: false,
  })
  return (
    <section className="stack">
      <PageHeader title="دسته‌های تسویه آزمایشی" />
      {permissions.includes('settlement.prepare') && (
        <Card>
          <form
            className="stack"
            onSubmit={(event) => {
              event.preventDefault()
              const fields = new FormData(event.currentTarget)
              prepare.mutate({
                merchantId: String(fields.get('merchant') ?? '').trim(),
                simulation: String(fields.get('simulation') ?? ''),
              })
            }}
          >
            <Input name="merchant" label="شناسه پذیرنده" dir="ltr" required />
            <label className="stack">
              نتیجه شبیه‌سازی
              <select name="simulation">
                <option value="success">موفق</option>
                <option value="failure">ناموفق</option>
                <option value="unknown">نامشخص</option>
                <option value="delayed">تأیید با تأخیر</option>
              </select>
            </label>
            <Button type="submit" disabled={prepare.isPending}>
              آماده‌سازی دسته
            </Button>
            {prepare.isError && <p role="alert">{errorText(prepare.error)}</p>}
          </form>
        </Card>
      )}
      <Button variant="outline" onClick={update}>
        تازه‌سازی وضعیت
      </Button>
      {approval.isError && <p role="alert">{errorText(approval.error)}</p>}
      <Resource<Batch[]> path={batchesPath} revision={revision}>
        {(items) =>
          items.length ? (
            items.map((batch) => (
              <Card className="stack" key={batch.id}>
                <h2>
                  <bdi>{batch.id}</bdi>
                </h2>
                <p>
                  {state(batch.status)} · {money(batch.amountRial)}
                </p>
                <p>
                  پذیرنده: <bdi>{batch.merchantId}</bdi>
                </p>
                <p>تعداد سفارش‌ها: {batch.orders.length.toLocaleString('fa-IR')}</p>
                <Link to={`/settlement/batches/${batch.id}`}>جزئیات دسته و وضعیت پرداخت</Link>
                {batch.journalId && (
                  <p>
                    سند حسابداری: <bdi>{batch.journalId}</bdi>
                  </p>
                )}
                {batch.status === 'PendingApproval' &&
                  permissions.includes('settlement.approve') &&
                  batch.makerId !== id && (
                    <Button
                      disabled={approval.isPending}
                      onClick={() => {
                        if (window.confirm('این دسته برای اجرای آزمایشی تأیید شود؟'))
                          approval.mutate(batch.id)
                      }}
                    >
                      تأیید دسته
                    </Button>
                  )}
              </Card>
            ))
          ) : (
            <EmptyState title="دسته‌ای ثبت نشده است">
              پس از آماده‌سازی، وضعیت دسته در اینجا نمایش داده می‌شود.
            </EmptyState>
          )
        }
      </Resource>
    </section>
  )
}

type Match = { rowNumber: number; reference: string; amountRial: string; status: string; verifiedRial: string | null; case?: StatementCase | null }
type Statement = { id: string; confirmed: boolean; rows: Match[] }
type Snapshot = {
  observedAtUtc: string
  unappliedEvidenceCount: number
  controls: { name: string; expectedRial: string; observedRial: string; matches: boolean }[]
}
const reconciliation = `${admin}/reconciliation`
const controls: Record<string, string> = {
  CustomerReceivable: 'مطالبات مشتریان',
  CreditUtilization: 'اعتبار مصرف‌شده',
  MerchantPayable: 'بدهی به پذیرندگان',
  MerchantReceivable: 'مطالبات از پذیرندگان',
  FundingLiability: 'بدهی تأمین مالی',
  PspClearing: 'مانده واسط پرداخت',
}

export function FinancialOverview() {
  return <section className="stack" aria-labelledby="management-finance">
    <h2 id="management-finance">وضعیت مالی ثبت‌شده</h2>
    <Resource<Snapshot> path={`${reconciliation}/controls`}>
      {snapshot => <>
        <p>زمان مشاهده: {new Date(snapshot.observedAtUtc).toLocaleString('fa-IR', { timeZone: 'Asia/Tehran' })}</p>
        <div className="bo-metrics">
          {snapshot.controls.filter(line => Object.hasOwn(controls, line.name)).map(line => <Card className="stack" key={line.name}>
            <h3>{controls[line.name]}</h3>
            <strong>{/^-?\d+$/.test(line.observedRial) ? `${amountText(line.observedRial, 'IRR')} ${labels.IRR}` : 'مبلغ نامعتبر'}</strong>
            <p>{line.matches ? 'مطابق با کنترل' : 'دارای مغایرت'}</p>
          </Card>)}
          <Card className="stack"><h3>مدارک اعمال‌نشده</h3><strong>{snapshot.unappliedEvidenceCount.toLocaleString('fa-IR')}</strong></Card>
        </div>
      </>}
    </Resource>
    <Link to="/reconciliation">مشاهده جزئیات مغایرت‌گیری</Link>
  </section>
}

export function ReconciliationOperations() {
  const [search] = useSearchParams()
  const linkedId = search.get('statement')
  const linkedRow = search.get('row')
  const [revision, revise] = useState(0)
  const refresh = () => revise(n => n + 1)
  const [statement, setStatement] = useState<Statement>()
  const [csv, setCsv] = useState('')
  const [workbook, setWorkbook] = useState<File>()
  const preview = useMutation({
    mutationFn: (kind: string) => {
      if (!workbook)
        return api.post<Statement>(`${reconciliation}/statements/preview`, { kind, csv })
      const body = new FormData()
      body.append('file', workbook)
      return api.upload<Statement>(
        `${reconciliation}/statements/workbook/preview?kind=${encodeURIComponent(kind)}`,
        body,
      )
    },
    onSuccess: setStatement,
    retry: false,
  })
  const confirm = useMutation({
    mutationFn: (id: string) => api.post<Statement>(`${reconciliation}/statements/${id}/confirm`),
    onSuccess: setStatement,
    retry: false,
  })
  const download = useMutation({
    mutationFn: async ({ path, name }: { path: string; name: string }) => {
      const url = URL.createObjectURL(await api.blob(path))
      try {
        const link = document.createElement('a')
        link.href = url
        link.download = name
        link.click()
      } finally {
        URL.revokeObjectURL(url)
      }
    },
    retry: false,
  })
  return (
    <section className="stack">
      <PageHeader title="مغایرت‌گیری آزمایشی" />
      <ReconciliationCases revision={revision} />
      {linkedId && <Resource<Statement> path={`${reconciliation}/statements/${encodeURIComponent(linkedId)}`} revision={revision}>
        {record => {
          const row = record.rows.find(item => String(item.rowNumber) === linkedRow)
          return <Card className="stack"><h2>ردیف صورت‌حساب</h2>
            {row ? <>
              <p><bdi>{row.reference}</bdi> · {controlMoney(row.amountRial)} · {state(row.status)}</p>
              {record.confirmed && row.status !== 'Matched' && <ReconciliationCase key={`${record.id}-${row.rowNumber}`}
                statementId={record.id} row={row.rowNumber} issue={row.case} refresh={refresh} />}
            </> : <p>ردیف موردنظر پیدا نشد.</p>}
          </Card>
        }}
      </Resource>}
      <Button
        variant="outline"
        disabled={download.isPending}
        onClick={() =>
          download.mutate({
            path: `${reconciliation}/statements/template`,
            name: 'statement-template.xlsx',
          })
        }
      >
        دانلود قالب صورت‌حساب
      </Button>
      {download.isError && <p role="alert">{errorText(download.error)}</p>}
      <Button variant="outline" onClick={() => revise((n) => n + 1)}>
        تازه‌سازی کنترل‌های مالی
      </Button>
      <Resource<Snapshot> path={`${reconciliation}/controls`} revision={revision}>
        {(snapshot) => (
          <Card className="stack">
            <h2>کنترل مانده‌ها</h2>
            <p>مدارک اعمال‌نشده: {snapshot.unappliedEvidenceCount.toLocaleString('fa-IR')}</p>
            <ul className="stack">
              {snapshot.controls.map((line) => (
                <li key={line.name}>
                  <strong>{controls[line.name] ?? line.name}</strong> ·{' '}
                  {line.matches ? 'مطابق' : 'دارای مغایرت'}
                  <div>
                    انتظار: {controlMoney(line.expectedRial)} · مشاهده:{' '}
                    {controlMoney(line.observedRial)}
                  </div>
                </li>
              ))}
            </ul>
          </Card>
        )}
      </Resource>
      <Card>
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault()
            preview.mutate(String(new FormData(event.currentTarget).get('kind') ?? ''))
          }}
        >
          <label className="stack">
            فایل XLSX (اختیاری)
            <input
              type="file"
              accept=".xlsx"
              onChange={(event) => {
                setWorkbook(event.target.files?.[0])
                setStatement(undefined)
              }}
            />
          </label>
          <label className="stack">
            نوع صورت‌حساب
            <select name="kind">
              <option value="Bank">بانک</option>
              <option value="PSP">ارائه‌دهنده پرداخت</option>
            </select>
          </label>
          <label className="stack">
            صورت‌حساب CSV آزمایشی
            <textarea
              dir="ltr"
              required={!workbook}
              disabled={Boolean(workbook)}
              maxLength={200_000}
              value={csv}
              placeholder="ExternalReference,AmountRial"
              onChange={(event) => {
                setCsv(event.target.value)
                setStatement(undefined)
              }}
            />
          </label>
          <Button type="submit" disabled={preview.isPending || confirm.isPending}>
            پیش‌نمایش صورت‌حساب
          </Button>
          {(preview.isError || confirm.isError) && (
            <p role="alert">{errorText(preview.error ?? confirm.error)}</p>
          )}
        </form>
      </Card>
      {statement && !linkedId && (
        <Card className="stack">
          <h2>{statement.confirmed ? 'نتیجه ثبت‌شده' : 'نتیجه پیش‌نمایش'}</h2>
          <ul className="stack">
            {statement.rows.map((row, i) => (
              <li key={`${row.reference}-${i}`}>
                <bdi>{row.reference}</bdi> · {money(row.amountRial)} · {state(row.status)}
                {statement.confirmed && row.status !== 'Matched' && <div><Link to={`/reconciliation?statement=${statement.id}&row=${row.rowNumber}`}>رسیدگی به ردیف {row.rowNumber.toLocaleString('fa-IR')}</Link></div>}
              </li>
            ))}
          </ul>
          {!statement.confirmed && (
            <Button disabled={confirm.isPending} onClick={() => confirm.mutate(statement.id)}>
              ثبت نتیجه تطبیق
            </Button>
          )}
          {statement.confirmed && (
            <Button
              variant="outline"
              disabled={download.isPending}
              onClick={() =>
                download.mutate({
                  path: `${reconciliation}/statements/${statement.id}/export`,
                  name: 'statement-discrepancies.xlsx',
                })
              }
            >
              دانلود مغایرت‌ها
            </Button>
          )}
        </Card>
      )}
    </section>
  )
}

type Transfer = {
  id: string
  sourceId: string
  makerId: string
  amountRial: string
  status: string
  repayment: boolean
}
type Source = {
  id: string
  code: string
  name: string
  ceilingRial: string
  receivedRial: string
  allocatedRial: string
  availableRial: string
}
export function TreasuryOperations() {
  const { permissions, id } = useStaff()
  const [revision, revise] = useState(0)
  const [key, setKey] = useState(() => crypto.randomUUID())
  const transfers = `${admin}/treasury/transfers`
  const request = useMutation({
    mutationFn: (input: { sourceId: string; amountRial: string; repayment: boolean }) =>
      api.post(transfers, input, key),
    onSuccess: () => {
      setKey(crypto.randomUUID())
      revise((n) => n + 1)
    },
    retry: false,
  })
  const approve = useMutation({
    mutationFn: (id: string) => api.post(`${transfers}/${id}/approve`),
    onSuccess: () => revise((n) => n + 1),
    retry: false,
  })
  return (
    <section className="stack">
      <PageHeader title="تأمین مالی آزمایشی" />
      <Button variant="outline" onClick={() => revise((n) => n + 1)}>
        تازه‌سازی وضعیت
      </Button>
      <Resource<Source[]> path={`${admin}/treasury/sources`} revision={revision}>
        {(sources) => (
          <Card className="stack">
            <h2>منابع مالی</h2>
            {!sources.length && <p>منبعی ثبت نشده است.</p>}
            {sources.map((source) => (
              <p key={source.id}>
                <strong>{source.name}</strong> · <bdi>{source.code}</bdi> · سقف{' '}
                {money(source.ceilingRial)} · دریافتی {money(source.receivedRial)} · تخصیص{' '}
                {money(source.allocatedRial)} · آزاد {money(source.availableRial)}
              </p>
            ))}
            {sources.length > 0 && permissions.includes('treasury.prepare') && (
              <form
                className="stack"
                onSubmit={(event) => {
                  event.preventDefault()
                  const f = new FormData(event.currentTarget)
                  request.mutate({
                    sourceId: String(f.get('source')),
                    amountRial: latinDigits(String(f.get('amount'))).trim(),
                    repayment: f.get('type') === 'repayment',
                  })
                }}
              >
                <label className="stack">
                  منبع
                  <select name="source">
                    {sources.map((source) => (
                      <option value={source.id} key={source.id}>
                        {source.name}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="stack">
                  نوع انتقال
                  <select name="type">
                    <option value="receipt">دریافت منابع</option>
                    <option value="repayment">بازپرداخت منابع</option>
                  </select>
                </label>
                <Input name="amount" label="مبلغ (ریال)" dir="ltr" inputMode="numeric" required />
                <Button type="submit" disabled={request.isPending}>
                  ثبت درخواست انتقال
                </Button>
              </form>
            )}
          </Card>
        )}
      </Resource>
      {(request.isError || approve.isError) && (
        <p role="alert">{errorText(request.error ?? approve.error)}</p>
      )}
      <Resource<Transfer[]> path={transfers} revision={revision}>
        {(rows) => (
          <Card className="stack">
            <h2>درخواست‌های انتقال</h2>
            {rows.map((row) => (
              <div key={row.id}>
                <bdi>{row.id}</bdi> · {state(row.status)} · {money(row.amountRial)}
                {row.status === 'PendingApproval' &&
                  row.makerId !== id &&
                  permissions.includes('treasury.approve') && (
                    <Button
                      disabled={approve.isPending}
                      onClick={() => {
                        if (window.confirm('انتقال آزمایشی تأیید شود؟')) approve.mutate(row.id)
                      }}
                    >
                      تأیید انتقال
                    </Button>
                  )}
              </div>
            ))}
          </Card>
        )}
      </Resource>
    </section>
  )
}
