import { useState } from 'react'
import { Link } from 'react-router'
import { formatToman, jalali, persianDigits } from '@ry/localization'
import { Button, Card, EmptyState, PageHeader, Select } from '@ry/ui'
import { useMerchant, useMerchantQuery } from './api'
import { QueryView } from './Details'

type Overview = {
  from: string; through: string; confirmedCount: number; pendingCount: number;
  grossRial: string; originalCommissionRial: string; originalNetRial: string;
  recent: { id: string; number: string; reference: string; grossRial: string }[];
}
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
const date = (value: string) => jalali(new Date(`${value}T00:00:00Z`))

export function SalesOverview({ standalone = false }: { standalone?: boolean }) {
  const [days, setDays] = useState('30')
  const membership = useMerchant()
  const overview = useMerchantQuery<Overview>('orders/overview', true, { days })
  return <section className="stack" aria-label="خلاصه فروش">
    {standalone ? <PageHeader title="گزارش فروش" /> : <h2>خلاصه فروش</h2>}
    <Select label="دوره گزارش" value={days} onChange={event => setDays(event.currentTarget.value)}>
      {[7, 30, 90].map(period => <option value={period} key={period}>{persianDigits(String(period))} روز اخیر</option>)}
    </Select>
    <QueryView query={overview}>{data => <>
      <p>{date(data.from)} تا {date(data.through)} · {membership.branchId ? 'شعبه مجاز شما' : 'همه شعب پذیرنده'}</p>
      <div className="cards">
        <Card><h3>فروش تأییدشده</h3><strong>{money(data.grossRial)}</strong><p>{persianDigits(String(data.confirmedCount))} خرید</p></Card>
        <Card><h3>سفارش‌های باز در این دوره</h3><strong>{persianDigits(String(data.pendingCount))}</strong></Card>
        <Card><h3>کارمزد اولیه</h3><strong>{money(data.originalCommissionRial)}</strong></Card>
        <Card><h3>خالص اولیه فروش</h3><strong>{money(data.originalNetRial)}</strong></Card>
      </div>
      <p>مبالغ بر اساس تأیید خرید و پیش از تعدیل مرجوعی هستند و مبلغ قابل تسویه را نشان نمی‌دهند.</p>
      <Card className="stack"><h3>آخرین خریدهای تأییدشده</h3>
        {data.recent.length ? <ul className="stack">{data.recent.map(item => <li className="between" key={item.id}>
          <Link to={`/orders/${item.id}`}><bdi>{item.number}</bdi> · فاکتور <bdi>{item.reference}</bdi></Link>
          <span>{money(item.grossRial)}</span>
        </li>)}</ul> : <EmptyState title="خرید تأییدشده‌ای در این دوره نیست">با اولین خرید تأییدشده، فروش در این بخش نمایش داده می‌شود.</EmptyState>}
        <div className="row"><Button asChild variant="outline"><Link to="/transactions">همه تراکنش‌ها</Link></Button><Link to="/settlement">مطالبات و تسویه‌ها</Link></div>
      </Card>
    </>}</QueryView>
  </section>
}
