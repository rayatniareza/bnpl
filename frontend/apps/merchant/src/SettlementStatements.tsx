import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { formatToman, jalali, persianDigits } from '@ry/localization'
import { Badge, Button, Card, EmptyState, PageHeader } from '@ry/ui'
import { useMerchantQuery } from './api'
import { QueryView } from './Details'

type Batch = { id: string; status: string; amountRial: string; createdAtUtc: string }
type Item = { orderId: string; grossRial: string; commissionRial: string; amountRial: string }
type Page<T> = { items: T[]; hasNext: boolean }
const path = 'settlement-statements'
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
const states: Record<string, string> = {
  PendingApproval: 'در انتظار تأیید', Approved: 'تأییدشده', Processing: 'در حال پردازش',
  PendingResolution: 'در انتظار تعیین تکلیف', Completed: 'تسویه‌شده', Failed: 'ناموفق',
}

function BatchSummary({ batch }: { batch: Batch }) {
  return <>
    <p className="break-all">شناسه دسته: <bdi>{batch.id}</bdi></p>
    <p>تاریخ ایجاد: {jalali(new Date(batch.createdAtUtc))}</p>
    <p>{batch.status === 'Completed' ? 'مبلغ تسویه‌شده' : 'مبلغ دسته'}: <strong>{money(batch.amountRial)}</strong></p>
    <div><Badge tone={batch.status === 'Completed' ? 'success' : batch.status === 'Failed' ? 'danger' : 'neutral'}>{states[batch.status] ?? 'وضعیت نیازمند بررسی'}</Badge></div>
  </>
}

function Pagination({ page, hasNext, setPage }: { page: number; hasNext: boolean; setPage: (page: number) => void }) {
  if (page === 1 && !hasNext) return null
  return <div className="between">
    <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
    <span>صفحه {persianDigits(String(page))}</span>
    <Button disabled={!hasNext || page >= 100000} onClick={() => setPage(page + 1)}>بعدی</Button>
  </div>
}

export function SettlementStatements() {
  const [page, setPage] = useState(1)
  const result = useMerchantQuery<Page<Batch>>(path, true, { page: String(page) })
  return <section className="stack"><PageHeader title="صورت‌حساب‌های تسویه" />
    <Link to="/settlement">مطالبات و تسویه‌حساب</Link>
    <QueryView query={result}>{data => <>
      {data.items.length ? <ul className="stack" aria-label="دسته‌های تسویه">
        {data.items.map(batch => <li key={batch.id}><Card className="stack">
          <BatchSummary batch={batch} />
          <Link to={`/settlement/statements/${batch.id}`}>مشاهده صورت‌حساب <bdi>{batch.id}</bdi></Link>
        </Card></li>)}
      </ul> : <EmptyState title="دسته تسویه‌ای در این صفحه نیست">پس از ایجاد دسته، وضعیت آن در این بخش نمایش داده می‌شود.</EmptyState>}
      <Pagination page={page} hasNext={data.hasNext} setPage={setPage} />
    </>}</QueryView>
  </section>
}

function Statement({ id }: { id: string }) {
  const [page, setPage] = useState(1)
  const result = useMerchantQuery<Page<Item> & { batch: Batch }>(`${path}/${encodeURIComponent(id)}`, true, { page: String(page) })
  return <section className="stack"><PageHeader title="صورت‌حساب تسویه" />
    <Link to="/settlement/statements">همه صورت‌حساب‌ها</Link>
    <QueryView query={result}>{data => <>
      <Card className="stack"><BatchSummary batch={data.batch} /></Card>
      <h2>خریدهای این دسته</h2>
      <p>مبلغ خرید و کارمزد، مقادیر اولیه‌اند. مبلغ ردیف، سهم خرید در زمان ایجاد این دسته است.</p>
      {data.items.length ? <ul className="stack">{data.items.map(item => <li key={item.orderId}><Card className="stack">
        <Link to={`/orders/${item.orderId}`}>جزئیات سفارش <bdi className="break-all">{item.orderId}</bdi></Link>
        <p>مبلغ خرید: {money(item.grossRial)} · کارمزد اولیه: {money(item.commissionRial)}</p>
        <p>مبلغ ردیف در دسته: <strong>{money(item.amountRial)}</strong></p>
      </Card></li>)}</ul> : <EmptyState title="ردیفی در این صفحه نیست">برای مشاهده ردیف‌های دیگر به صفحه قبل برگردید.</EmptyState>}
      <Pagination page={page} hasNext={data.hasNext} setPage={setPage} />
    </>}</QueryView>
  </section>
}

export function SettlementStatement() {
  const { id } = useParams()
  return id ? <Statement key={id} id={id} /> : null
}
