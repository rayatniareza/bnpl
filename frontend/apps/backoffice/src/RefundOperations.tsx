import { useState } from 'react'
import { secureUuid } from '@ry/api-client'
import { useMutation } from '@tanstack/react-query'
import { Link, useParams, useSearchParams } from 'react-router'
import { Button, Card, EmptyState, Input, Select } from '@ry/ui'
import { jalali } from '@ry/localization'
import { admin, api, errorText, Resource, useStaff } from './common'
import { amountText, labels } from './finance/amount'

const path = `${admin}/orders/refunds`
const money = (value: string) => `${amountText(value, 'IRR')} ${labels.IRR}`
const state: Record<string, string> = { Requested: 'در انتظار ثبت', CashPending: 'در انتظار تأیید بازپرداخت وجه', CashFailed: 'پرداخت ناموفق؛ بدهی باقی است', Completed: 'تکمیل‌شده', Pending: 'در انتظار نتیجه', Failed: 'ناموفق', Succeeded: 'موفق' }
type Row = { reason: string; createdAtUtc: string; refund: { id: string; orderId: string; status: string; grossRial: string; principalRial: string; cashRial: string; commissionRial: string; journalId: string | null; cashJournalId: string | null } }
type Detail = { record: Row; canRetryCash: boolean; attempts: { attempt: number; status: string; reason: string; intentId: string; createdAtUtc: string }[] }

export function RefundOperations() {
  const [search] = useSearchParams()
  const orderId = search.get('orderId')
  return <RefundList key={orderId ?? ''} orderId={orderId} />
}

function RefundList({ orderId }: { orderId: string | null }) {
  const [page, setPage] = useState(1)
  const params = new URLSearchParams({ page: String(page) })
  if (orderId) params.set('orderId', orderId)
  return <section className="stack">
    {orderId && <Link to="/refunds">همه مرجوعی‌ها</Link>}
    <Resource<{ items: Row[]; hasNext: boolean }> path={`${path}?${params}`}>
      {({ items, hasNext }) => <>
        {items.length ? <ul className="stack">{items.map(({ refund, createdAtUtc }) => <li key={refund.id}><Card className="stack">
          <Link className="break-all" to={`/refunds/${refund.id}`}>جزئیات مرجوعی <bdi>{refund.id}</bdi></Link>
          <p>{money(refund.grossRial)} · {state[refund.status] ?? refund.status} · {jalali(new Date(createdAtUtc))}</p>
        </Card></li>)}</ul> : <EmptyState title="مرجوعی‌ای در این صفحه نیست">درخواست‌های ثبت‌شده در این بخش نمایش داده می‌شوند.</EmptyState>}
        {(page > 1 || hasNext) && <div className="between">
          <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
          <Button disabled={!hasNext || page >= 100000} onClick={() => setPage(page + 1)}>بعدی</Button>
        </div>}
      </>}
    </Resource>
  </section>
}

function CashRetry({ id, refresh }: { id: string; refresh: () => void }) {
  const [draft, setDraft] = useState<{ reason: string; simulation: string; key: string }>()
  const retry = useMutation({
    mutationFn: ({ reason, simulation, key }: NonNullable<typeof draft>) => api.post(`${path}/${id}/retry-cash`, { reason, simulation }, key),
    retry: false,
    onSuccess: refresh,
  })
  return <Card className="stack">
    <h2>تلاش دوباره برای بازپرداخت وجه</h2>
    <p>این درخواست فقط برای شکست تأییدشده مجاز است. ثبت درخواست به معنی پرداخت وجه نیست.</p>
    {!draft ? <form className="stack" onSubmit={event => {
      event.preventDefault()
      const data = new FormData(event.currentTarget)
      const reason = String(data.get('reason') ?? '').trim()
      if (reason) setDraft({ reason, simulation: String(data.get('simulation')), key: secureUuid() })
    }}>
      <Input name="reason" label="دلیل تلاش مجدد" maxLength={500} required />
      <Select name="simulation" label="نتیجه شبیه‌ساز"><option value="success">موفق</option><option value="failure">ناموفق</option><option value="unknown">نامشخص</option><option value="delayed">تأیید با تأخیر</option></Select>
      <Button type="submit">بازبینی درخواست</Button>
    </form> : <>
      <p>دلیل: {draft.reason}</p>
      {retry.isError && <p role="alert">{errorText(retry.error)} وضعیت را بررسی کنید. ارسال دوباره فقط با همان اطلاعات و شناسه انجام می‌شود.</p>}
      {retry.isSuccess ? <p role="status">درخواست ثبت شد؛ وضعیت بازپرداخت را بررسی کنید.</p> : <Button disabled={retry.isPending} onClick={() => retry.mutate(draft)}>تأیید تلاش مجدد آزمایشی</Button>}
      {!retry.isPending && !retry.isError && !retry.isSuccess && <Button variant="ghost" onClick={() => setDraft(undefined)}>ویرایش درخواست</Button>}
    </>}
  </Card>
}

export function RefundDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  const [revision, setRevision] = useState(0)
  const refresh = () => setRevision(value => value + 1)
  return <section className="stack"><Link to="/refunds">همه مرجوعی‌ها</Link>
    <Button variant="outline" onClick={refresh}>تازه‌سازی وضعیت</Button>
    <Resource<Detail> path={`${path}/${encodeURIComponent(id ?? '')}`} revision={revision}>
      {({ record: { refund, reason }, attempts, canRetryCash }) => <>
        <Card className="stack">
          <h2>{state[refund.status] ?? refund.status}</h2>
          <p>{reason}</p>
          <p>مبلغ مرجوعی: {money(refund.grossRial)} · اصلاح اصل بدهی: {money(refund.principalRial)} · بازپرداخت وجه: {money(refund.cashRial)} · تعدیل کارمزد: {money(refund.commissionRial)}</p>
          {can('orders.read') && <Link to={`/orders/${refund.orderId}`}>سفارش مرتبط</Link>}
          {can('finance.journals.read') && refund.journalId && <Link to={`/finance/journals/${refund.journalId}`}>سند مرجوعی</Link>}
          {can('finance.journals.read') && refund.cashJournalId && <Link to={`/finance/journals/${refund.cashJournalId}`}>سند بازپرداخت وجه</Link>}
        </Card>
        <Card className="stack"><h2>آخرین تلاش‌های بازپرداخت</h2>
          {attempts.length ? <ul className="stack">{attempts.map(item => <li key={item.attempt}>
            <p>{item.attempt.toLocaleString('fa-IR')} · {state[item.status] ?? item.status} · {jalali(new Date(item.createdAtUtc))}</p>
            <p>{item.reason}</p><Link to={`/transactions/${item.intentId}`}>مشاهده نتیجه پرداخت</Link>
          </li>)}</ul> : <p>تلاشی برای بازپرداخت وجه ثبت نشده است.</p>}
        </Card>
        {canRetryCash && can('payments.refund.retry') && <CashRetry key={refund.id} id={refund.id} refresh={refresh} />}
      </>}
    </Resource>
  </section>
}
