import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { formatToman, jalali } from '@ry/localization'
import { Button, Card, EmptyState, PageHeader } from '@ry/ui'
import { admin, Resource, useStaff } from './common'
import { OrderFinancialTrace } from './OrderFinancialTrace'

export { OrderAllocationsDetail, OrderPayableDetail } from './OrderFinancialTrace'

type Order = { id: string; number: string; reference: string; merchantName: string; description: string;
  status: string; grossRial: string; commissionRial: string; merchantNetRial: string; contractId: string | null; journalId: string | null }
type Detail = { order: Order; facilityId: string | null; reservationId: string | null; drawId: string | null;
  initialPaymentId: string | null; history: { status: string; atUtc: string }[] }
const path = `${admin}/orders`
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })

export function OrderOperations() {
  const [page, setPage] = useState(1)
  return <section className="stack"><PageHeader title="سفارش‌ها" />
    <Resource<{ items: Order[]; hasNext: boolean }> path={`${path}?page=${page}`}>
      {({ items, hasNext }) => <>
        {!items.length && <EmptyState title="سفارشی در این صفحه نیست">سفارش‌های ثبت‌شده پذیرندگان در این بخش نمایش داده می‌شوند.</EmptyState>}
        {items.map(row => <Card className="stack" key={row.id}>
          <h2>{row.merchantName} · <bdi>{row.number}</bdi></h2>
          <p>{money(row.grossRial)} · <bdi>{row.status}</bdi></p>
          <Link to={`/orders/${row.id}`}>جزئیات سفارش <bdi>{row.number}</bdi></Link>
        </Card>)}
        {(page > 1 || hasNext) && <div className="between">
          <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
          <Button disabled={!hasNext} onClick={() => setPage(page + 1)}>بعدی</Button>
        </div>}
      </>}
    </Resource>
  </section>
}

export function OrderDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  return <section className="stack"><PageHeader title="جزئیات سفارش" /><Link to="/orders">بازگشت به سفارش‌ها</Link>
    <Resource<Detail> path={`${path}/${encodeURIComponent(id ?? '')}`}>
      {({ order, facilityId, reservationId, drawId, initialPaymentId, history }) => <>
        <Card className="stack">
          <h2>{order.merchantName} · <bdi>{order.number}</bdi></h2>
          <p>{order.description} · فاکتور <bdi>{order.reference}</bdi></p>
          <p>مبلغ خرید: {money(order.grossRial)} · کارمزد: {money(order.commissionRial)} · خالص پذیرنده: {money(order.merchantNetRial)}</p>
          {reservationId && (can('credit.reservations.read')
            ? <Link to={`/credit/reservations/${reservationId}`}>جزئیات رزرو و برداشت اعتبار</Link>
            : <p className="break-all">شناسه رزرو اعتبار: <bdi>{reservationId}</bdi></p>)}
          {drawId && <p className="break-all">شناسه برداشت اعتبار: <bdi>{drawId}</bdi></p>}
          {facilityId && can('credit.facilities.read') && <Link to={`/credit/${facilityId}`}>خط اعتباری و گردش مصرف</Link>}
          {initialPaymentId && can('payments.read') && <Link to={`/transactions/${initialPaymentId}`}>پرداخت اولیه و مدرک ارائه‌دهنده</Link>}
          {can('payments.read') && <Link to={`/refunds?orderId=${order.id}`}>مرجوعی‌های سفارش</Link>}
          {order.contractId && can('lending.read') && <Link to={`/contracts/${order.contractId}`}>قرارداد و اقساط</Link>}
          {order.journalId && can('finance.journals.read') && <Link to={`/finance/journals/${order.journalId}`}>سند حسابداری خرید</Link>}
        </Card>
        <OrderFinancialTrace orderId={order.id} />
        <Card className="stack"><h2>گردش وضعیت سفارش</h2><ol className="stack">{history.map((event, index) =>
          <li key={`${index}-${event.status}`}><bdi>{event.status}</bdi> · {jalali(new Date(event.atUtc))}</li>)}</ol></Card>
      </>}
    </Resource>
  </section>
}
