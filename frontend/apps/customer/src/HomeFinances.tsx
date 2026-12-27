import { Link } from 'react-router'
import { formatToman, jalali } from '@ry/localization'
import { Button, Card, ErrorState, Spinner } from '@ry/ui'
import { me, message, usePrivate } from './api'
import { RecentNotices } from './Notifications'
import { MerchantPreview } from './Stores'

type Credit = { creditLimitRial: string; spendableRial: string; utilizedAmountRial: string; reservedAmountRial: string }
type Part = { id: string; dueDate: string; remainingRial: string; daysPastDue: number; checkout: boolean }
type Loan = { id: string; outstandingRial: string; installments: Part[] }
type Purchase = { id: string; merchantName: string; number: string; grossRial: string }
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })

function CreditOverview() {
  const credit = usePrivate<Credit>(`${me}/credit/summary`)
  return <Card className="stack">
    <h2>اعتبار شما</h2>
    {credit.isPending ? <Spinner /> : credit.isError ? <ErrorState message={message(credit.error)} retry={credit.refetch} /> : <>
      <dl className="credit-facts">
        <div><dt>اعتبار قابل استفاده</dt><dd className="credit-balance">{money(credit.data.spendableRial)}</dd></div>
        <div><dt>اعتبار مصرف‌شده</dt><dd>{money(credit.data.utilizedAmountRial)}</dd></div>
        <div><dt>اعتبار رزروشده</dt><dd>{money(credit.data.reservedAmountRial)}</dd></div>
      </dl>
      {BigInt(credit.data.spendableRial) > 0n ? <Button asChild><Link to="/stores">استفاده از اعتبار</Link></Button>
        : BigInt(credit.data.creditLimitRial) === 0n ? <Button asChild><Link to="/credit/products">درخواست اعتبار</Link></Button>
        : <p>در حال حاضر اعتبار قابل استفاده نیست. برای بررسی وضعیت، جزئیات خط اعتباری را ببینید.</p>}
    </>}
    <Link to="/credit">جزئیات اعتبار</Link>
  </Card>
}

function Obligations() {
  const loans = usePrivate<Loan[]>(`${me}/loans`)
  const open = loans.data?.flatMap(loan => loan.installments.filter(part => !part.checkout && BigInt(part.remainingRial) > 0n)
    .map(part => ({ ...part, contract: loan.id }))).sort((a, b) => a.dueDate.localeCompare(b.dueDate) || a.id.localeCompare(b.id)) ?? []
  const next = open[0]
  const overdue = open.filter(part => part.daysPastDue > 0).reduce((sum, part) => sum + BigInt(part.remainingRial), 0n)
  return <Card className="stack">
    <h2>اقساط قراردادهای اخیر</h2>
    {loans.isPending ? <Spinner /> : loans.isError ? <ErrorState message={message(loans.error)} retry={loans.refetch} /> : <>
      <p>مانده اصل بدهی این قراردادها: {money(loans.data.reduce((sum, loan) => sum + BigInt(loan.outstandingRial), 0n).toString())}</p>
      {overdue > 0n && <p>مانده اقساط معوق: {money(overdue.toString())}</p>}
      {next ? <>
        <p>{next.daysPastDue > 0 ? 'قدیمی‌ترین قسط معوق' : 'نزدیک‌ترین سررسید'}: {jalali(new Date(`${next.dueDate}T00:00:00Z`))} · {money(next.remainingRial)}</p>
        <Button asChild><Link to={`/installments?contract=${next.contract}`}>بررسی و پرداخت قسط</Link></Button>
      </> : <p>در قراردادهای اخیر قسط پرداخت‌نشده‌ای دیده نمی‌شود.</p>}
    </>}
    <Link to="/installments">مشاهده اقساط</Link>
  </Card>
}

function RecentPurchases() {
  const purchases = usePrivate<{ items: Purchase[] }>(`${me}/purchases?page=1`)
  return <Card className="stack">
    <h2>خریدهای اخیر</h2>
    {purchases.isPending ? <Spinner /> : purchases.isError ? <ErrorState message={message(purchases.error)} retry={purchases.refetch} />
      : purchases.data.items.length ? <ul className="stack">{purchases.data.items.slice(0, 3).map(row => <li className="between" key={row.id}>
        <Link to={`/purchases/${row.id}`}>{row.merchantName} · <bdi>{row.number}</bdi></Link>
        <span>{money(row.grossRial)}</span>
      </li>)}</ul> : <p>هنوز خرید تأییدشده‌ای ثبت نشده است.</p>}
    <Link to="/purchases">همه خریدها</Link>
  </Card>
}

export function HomeFinances() {
  return <section className="stack" aria-label="خلاصه مالی">
    <div className="cards"><CreditOverview /><Obligations /></div>
    <RecentPurchases />
    <div className="cards"><RecentNotices /><MerchantPreview /></div>
  </section>
}
