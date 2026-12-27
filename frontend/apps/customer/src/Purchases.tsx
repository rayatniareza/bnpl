import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { formatToman, jalali } from '@ry/localization'
import { Badge, Button, Card, EmptyState, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { me, message, usePrivate } from './api'

const path = `${me}/purchases`
type Purchase = {
  id: string; number: string; reference: string; merchantName: string; description: string;
  grossRial: string; initialPaymentRial: string; principalRial: string; currency: 'IRR';
  status: string; confirmedAtUtc: string; contractId: string; facilityId: string; initialPaymentId: string | null;
}
const labels: Record<string, string> = { Confirmed: 'تأیید شده', PartiallyRefunded: 'مرجوعی جزئی', Refunded: 'مرجوع شده' }
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })

export function Purchases() {
  const [page, setPage] = useState(1)
  const result = usePrivate<{ items: Purchase[]; hasNext: boolean }>(`${path}?page=${page}`)
  return <><PageHeader title="خریدهای من" />
    {result.isPending ? <Spinner /> : result.isError ? <ErrorState message={message(result.error)} retry={result.refetch} /> : <>
      {!result.data.items.length && <EmptyState title="خرید تأییدشده‌ای ثبت نشده است">
        برای خرید اعتباری، لینک پرداخت را از پذیرنده دریافت کنید.
      </EmptyState>}
      {result.data.items.map(row => <Card className="stack" key={row.id}>
        <h2>{row.merchantName}</h2>
        <p><bdi>{row.number}</bdi> · {jalali(new Date(row.confirmedAtUtc))}</p>
        <p>{money(row.grossRial)} · {labels[row.status] ?? row.status}</p>
        <Button asChild variant="outline"><Link to={`/purchases/${row.id}`}>جزئیات خرید <bdi>{row.number}</bdi></Link></Button>
      </Card>)}
      {(page > 1 || result.data.hasNext) && <div className="between">
        <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
        <Button disabled={!result.data.hasNext} onClick={() => setPage(page + 1)}>بعدی</Button>
      </div>}
    </>}
  </>
}

export function PurchaseDetail() {
  const { id } = useParams()
  const result = usePrivate<Purchase>(`${path}/${encodeURIComponent(id ?? '')}`)
  if (result.isPending) return <Spinner />
  if (result.isError) return <ErrorState message={message(result.error)} retry={result.refetch} />
  const row = result.data
  return <><PageHeader title="جزئیات خرید" />
    <Card className="stack">
      <div className="between"><h2>{row.merchantName}</h2><Badge>{labels[row.status] ?? row.status}</Badge></div>
      <p>{row.description}</p>
      <dl className="credit-facts">
        <div><dt>شماره سفارش</dt><dd><bdi>{row.number}</bdi></dd></div>
        <div><dt>شماره فاکتور</dt><dd><bdi>{row.reference}</bdi></dd></div>
        <div><dt>تاریخ تأیید</dt><dd>{jalali(new Date(row.confirmedAtUtc))}</dd></div>
        <div><dt>مبلغ خرید</dt><dd>{money(row.grossRial)}</dd></div>
        <div><dt>پرداخت هنگام خرید</dt><dd>{money(row.initialPaymentRial)}</dd></div>
        <div><dt>اصل اعتبار مصرف‌شده در خرید</dt><dd>{money(row.principalRial)}</dd></div>
      </dl>
      <Button asChild><Link to={`/installments?contract=${row.contractId}`}>قرارداد و اقساط این خرید</Link></Button>
      {row.initialPaymentId && <Link to={`/purchases/${row.id}/receipt`}>رسید پرداخت اولیه</Link>}
      <Link to={`/credit/facilities/${row.facilityId}`}>خط اعتباری این خرید</Link>
      <Link to="/purchases">بازگشت به خریدهای من</Link>
    </Card>
  </>
}

export function InitialPaymentReceipt() {
  const { id } = useParams()
  const result = usePrivate<{ orderNumber: string; amountRial: string; currency: 'IRR'; providerReference: string; confirmedAtUtc: string }>(
    `${path}/${encodeURIComponent(id ?? '')}/initial-payment-receipt`,
  )
  return <section className="stack"><PageHeader title="رسید پرداخت اولیه" />
    <Link to={`/purchases/${id}`}>بازگشت به جزئیات خرید</Link>
    {result.isPending ? <Spinner /> : result.isError ? <ErrorState message={message(result.error)} retry={result.refetch} /> : <Card className="stack">
      <h2>پرداخت اولیه تأییدشده آزمایشی</h2>
      <dl className="credit-facts">
        <div><dt>شماره سفارش</dt><dd><bdi>{result.data.orderNumber}</bdi></dd></div>
        <div><dt>مبلغ پرداخت‌شده</dt><dd>{money(result.data.amountRial)}</dd></div>
        <div><dt>مرجع ارائه‌دهنده</dt><dd className="break-all"><bdi>{result.data.providerReference}</bdi></dd></div>
        <div><dt>تاریخ تأیید سفارش</dt><dd>{jalali(new Date(result.data.confirmedAtUtc))}</dd></div>
      </dl>
    </Card>}
  </section>
}
