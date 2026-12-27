import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { formatToman } from '@ry/localization'
import { Button, Card, EmptyState, PageHeader } from '@ry/ui'
import { admin, date, Facts, Resource, useStaff } from './common'

type Payable = {
  orderId: string
  merchantId: string
  branchId: string
  agreementId: string
  journalId: string
  eligibleOn: string | null
  held: boolean
  batchId: string | null
  grossRial: string
  commissionRial: string
  netRial: string
  adjustedRial: string
  remainingRial: string
  paidRial: string
  receivableRial: string
  currency: 'IRR'
}
type PayableResult = { payable: Payable | null }
type Allocation = {
  orderId: string
  sourceId: string
  sourceCode: string
  sourceName: string
  sourceType: string
  agreementReference: string
  createdAtUtc: string
  amountRial: string
  currency: 'IRR'
}
type AllocationPage = { items: Allocation[]; hasNext: boolean }

const payablePath = (orderId: string) => `/settlement/payables/${encodeURIComponent(orderId)}`
const allocationsPath = (orderId: string) => `/treasury/allocations/${encodeURIComponent(orderId)}`
const money = (amountRial: string, currency: 'IRR') => formatToman({ amountRial, currency })
const reference = (value: string | null) => value && <span className="break-all">{value}</span>
const noPayable = 'برای این سفارش بدهی پذیرنده ثبت نشده است.'
const noAllocations = 'برای این سفارش تخصیص منابع مالی ثبت نشده است.'

export function OrderFinancialTrace({ orderId }: { orderId: string }) {
  const { can } = useStaff()
  return (
    <>
      {can('settlement.read') && (
        <Card className="stack">
          <h2>بدهی به پذیرنده</h2>
          <Resource<PayableResult> path={`${admin}${payablePath(orderId)}`}>
            {({ payable }) =>
              payable ? <Link to={payablePath(orderId)}>جزئیات بدهی پذیرنده</Link> : <p>{noPayable}</p>
            }
          </Resource>
        </Card>
      )}
      {can('treasury.read') && (
        <Card className="stack">
          <h2>تخصیص منابع مالی</h2>
          <Resource<AllocationPage> path={`${admin}${allocationsPath(orderId)}`}>
            {({ items }) =>
              items.length ? (
                <Link to={allocationsPath(orderId)}>جزئیات تخصیص منابع مالی</Link>
              ) : (
                <p>{noAllocations}</p>
              )
            }
          </Resource>
        </Card>
      )}
    </>
  )
}

function TraceNavigation({ orderId, owner }: { orderId: string; owner: 'settlement' | 'treasury' }) {
  const { can } = useStaff()
  return (
    <div className="row">
      <Link to={`/${owner}`}>{owner === 'settlement' ? 'بازگشت به تسویه‌ها' : 'بازگشت به منابع مالی'}</Link>
      {can('orders.read') && <Link to={`/orders/${encodeURIComponent(orderId)}`}>جزئیات سفارش</Link>}
    </div>
  )
}

export function OrderPayableDetail() {
  const { orderId = '' } = useParams()
  const { can } = useStaff()
  return (
    <section className="stack">
      <PageHeader title="جزئیات بدهی پذیرنده" />
      <TraceNavigation orderId={orderId} owner="settlement" />
      <Resource<PayableResult> path={`${admin}${payablePath(orderId)}`}>
        {({ payable }) => {
          if (!payable) return <EmptyState title="بدهی پذیرنده یافت نشد">{noPayable}</EmptyState>
          const amount = (value: string) => money(value, payable.currency)
          return (
            <Card className="stack">
              <Facts
                values={{
                  'شناسه سفارش': reference(payable.orderId),
                  'شناسه پذیرنده': reference(payable.merchantId),
                  'شناسه شعبه': reference(payable.branchId),
                  'شناسه قرارداد پذیرنده': reference(payable.agreementId),
                  'شناسه دسته تسویه': reference(payable.batchId),
                  'تاریخ احراز شرایط تسویه': date(payable.eligibleOn),
                  'در حال تسویه': payable.held ? 'بله' : 'خیر',
                  'مبلغ ناخالص': amount(payable.grossRial),
                  'کارمزد': amount(payable.commissionRial),
                  'مبلغ خالص اولیه': amount(payable.netRial),
                  'کاهش ناشی از برگشت وجه': amount(payable.adjustedRial),
                  'مانده بدهی': amount(payable.remainingRial),
                  'مبلغ پرداخت‌شده': amount(payable.paidRial),
                  'مطالبات از پذیرنده': amount(payable.receivableRial),
                  'شناسه سند حسابداری خرید': reference(payable.journalId),
                }}
              />
              {can('finance.journals.read') && (
                <Link to={`/finance/journals/${encodeURIComponent(payable.journalId)}`}>سند حسابداری خرید</Link>
              )}
            </Card>
          )
        }}
      </Resource>
    </section>
  )
}

const sourceTypes: Record<string, string> = {
  InternalCapital: 'سرمایه داخلی',
  ExternalBank: 'بانک',
  ExternalInvestor: 'سرمایه‌گذار',
  OtherApprovedPartner: 'سایر شرکای مورد تأیید',
}

function AllocationList({ orderId }: { orderId: string }) {
  const [page, setPage] = useState(1)
  const path = `${admin}${allocationsPath(orderId)}${page === 1 ? '' : `?page=${page}`}`
  return (
    <Resource<AllocationPage> path={path}>
      {({ items, hasNext }) => (
        <>
          {!items.length && (
            <EmptyState title="تخصیصی یافت نشد">
              {page === 1 ? noAllocations : 'این صفحه تخصیصی ندارد.'}
            </EmptyState>
          )}
          {items.map((item) => (
            <Card className="stack" key={item.sourceId}>
              <h2>{item.sourceName} · <bdi>{item.sourceCode}</bdi></h2>
              <Facts
                values={{
                  'شناسه منبع مالی': reference(item.sourceId),
                  'نوع منبع مالی': sourceTypes[item.sourceType] ?? item.sourceType,
                  'مرجع قرارداد تأمین مالی': reference(item.agreementReference),
                  'مبلغ تخصیص‌یافته': money(item.amountRial, item.currency),
                  'زمان تخصیص': date(item.createdAtUtc),
                }}
              />
            </Card>
          ))}
          {(page > 1 || hasNext) && (
            <div className="between">
              <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
              <span>صفحه {page.toLocaleString('fa-IR')}</span>
              <Button disabled={!hasNext} onClick={() => setPage(page + 1)}>بعدی</Button>
            </div>
          )}
        </>
      )}
    </Resource>
  )
}

export function OrderAllocationsDetail() {
  const { orderId = '' } = useParams()
  return (
    <section className="stack">
      <PageHeader title="جزئیات تخصیص منابع مالی" />
      <TraceNavigation orderId={orderId} owner="treasury" />
      <p>شناسه سفارش: <bdi className="break-all">{orderId}</bdi></p>
      <AllocationList key={orderId} orderId={orderId} />
    </section>
  )
}
