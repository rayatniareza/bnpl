import { Link } from 'react-router'
import { Building2, ChevronLeft, Wallet } from 'lucide-react'
import { formatToman, jalali } from '@ry/localization'
import { Button, Card, ErrorState, Spinner } from '@ry/ui'
import { me, message, usePrivate } from './api'
import { RecentNotices } from './Notifications'
import { MerchantPreview } from './Stores'
import { creditOffersPath, offerHref, offerKey, type Offer } from './CreditOffers'

type Credit = { creditLimitRial: string; spendableRial: string; utilizedAmountRial: string; reservedAmountRial: string }
type Part = { id: string; dueDate: string; remainingRial: string; daysPastDue: number; checkout: boolean }
type Loan = { id: string; outstandingRial: string; installments: Part[] }
type Purchase = { id: string; merchantName: string; number: string; grossRial: string }
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })

function CreditOverview() {
  const credit = usePrivate<Credit>(`${me}/credit/summary`)
  return <Card className="home-credit stack">
    <h2>اعتبار شما</h2>
    {credit.isPending ? <Spinner /> : credit.isError ? <ErrorState message={message(credit.error)} retry={credit.refetch} /> : <>
      <dl className="credit-facts home-credit-facts">
        <div><dt>اعتبار قابل استفاده</dt><dd className="credit-balance">{money(credit.data.spendableRial)}</dd></div>
        <div><dt>اعتبار مصرف‌شده</dt><dd>{money(credit.data.utilizedAmountRial)}</dd></div>
        <div><dt>اعتبار رزروشده</dt><dd>{money(credit.data.reservedAmountRial)}</dd></div>
      </dl>
      {BigInt(credit.data.spendableRial) > 0n ? <Button asChild><Link to="/stores">استفاده از اعتبار</Link></Button>
        : BigInt(credit.data.creditLimitRial) > 0n && <p>در حال حاضر اعتبار قابل استفاده نیست. برای بررسی وضعیت، جزئیات خط اعتباری را ببینید.</p>}
    </>}
    <Link to="/credit">جزئیات اعتبار</Link>
  </Card>
}

function Obligations() {
  const loans = usePrivate<Loan[]>(`${me}/loans`)
  const outstanding = loans.data?.reduce((sum, loan) => sum + BigInt(loan.outstandingRial), 0n) ?? 0n
  const open = loans.data?.flatMap(loan => loan.installments.filter(part => !part.checkout && BigInt(part.remainingRial) > 0n)
    .map(part => ({ ...part, contract: loan.id }))).sort((a, b) => a.dueDate.localeCompare(b.dueDate) || a.id.localeCompare(b.id)) ?? []
  const next = open[0]
  const overdue = open.filter(part => part.daysPastDue > 0).reduce((sum, part) => sum + BigInt(part.remainingRial), 0n)
  if (loans.isSuccess && !next && outstanding <= 0n) return null
  return <Card className="stack">
    <h2>{next || !loans.isSuccess ? 'اقساط پیش رو و معوق' : 'مانده بدهی قراردادهای اخیر'}</h2>
    {loans.isPending ? <Spinner /> : loans.isError ? <ErrorState message={message(loans.error)} retry={loans.refetch} /> : <>
      {outstanding > 0n && <p>مانده اصل بدهی این قراردادها: {money(outstanding.toString())}</p>}
      {overdue > 0n && <p>مانده اقساط معوق: {money(overdue.toString())}</p>}
      {next ? <>
        <p>{next.daysPastDue > 0 ? 'قدیمی‌ترین قسط معوق' : 'نزدیک‌ترین سررسید'}: {jalali(new Date(`${next.dueDate}T00:00:00Z`))} · {money(next.remainingRial)}</p>
        <Button asChild><Link to={`/installments?contract=${next.contract}`}>بررسی و پرداخت قسط</Link></Button>
      </> : null}
    </>}
    <Link to="/installments">مشاهده اقساط</Link>
  </Card>
}

function RecentPurchases() {
  const purchases = usePrivate<{ items: Purchase[] }>(`${me}/purchases?page=1`)
  if (purchases.isSuccess && !purchases.data.items.length) return null
  return <Card className="stack">
    <h2>خریدهای اخیر</h2>
    {purchases.isPending ? <Spinner /> : purchases.isError ? <ErrorState message={message(purchases.error)} retry={purchases.refetch} />
      : <ul className="stack">{purchases.data.items.slice(0, 3).map(row => <li className="between" key={row.id}>
        <Link to={`/purchases/${row.id}`}>{row.merchantName} · <bdi>{row.number}</bdi></Link>
        <span>{money(row.grossRial)}</span>
      </li>)}</ul>}
    <Link to="/purchases">همه خریدها</Link>
  </Card>
}

function EligibleOffers() {
  const offers = usePrivate<Offer[]>(creditOffersPath)
  const available = offers.data?.flatMap(offer => offer.eligible && offer.maximumEligibleAmountRial != null ? [{ ...offer, maximumEligibleAmountRial: offer.maximumEligibleAmountRial }] : []) ?? []
  if (offers.isSuccess && !available.length) return null
  return <section className="stack" aria-labelledby="home-offers-title" data-testid="home-credit-offers">
    <div className="between"><h2 id="home-offers-title">طرح‌های اعتباری مناسب شما</h2><Link className="home-text-link" to="/credit/products">همه طرح‌ها</Link></div>
    {offers.isPending ? <Spinner /> : offers.isError ? <ErrorState message={message(offers.error)} retry={offers.refetch} /> :
      <ul className="home-offers-grid">
        {available.slice(0, 4).map(offer => {
          const Icon = offer.applicationType === 'Corporate' ? Building2 : Wallet
          return <li key={offerKey(offer)}>
            <Link to={offerHref(offer)} className="panel home-offer stack" data-testid={`home-credit-offer-${offer.productVersionId}`}>
              <div className="between"><Icon className="tile" aria-hidden="true" /><small>{offer.organizationName || (offer.applicationType === 'Corporate' ? 'اعتبار سازمانی' : 'اعتبار شخصی')}</small></div>
              <h3>{offer.displayName}</h3>
              <p>{offer.installmentCount.toLocaleString('fa-IR')} قسط · حداکثر مبلغ درخواست {money(offer.maximumEligibleAmountRial)}</p>
              <span className="home-offer-action">جزئیات طرح <ChevronLeft size={16} aria-hidden="true" /></span>
            </Link>
          </li>
        })}
      </ul>}
  </section>
}

export function HomeFinances() {
  return <section className="stack" aria-label="خلاصه مالی">
    <EligibleOffers />
    <div className="home-finance-grid"><CreditOverview /><Obligations /></div>
    <RecentPurchases />
    <div className="cards"><RecentNotices /><MerchantPreview /></div>
  </section>
}
