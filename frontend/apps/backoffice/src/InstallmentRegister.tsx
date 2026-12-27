import { useState } from 'react'
import { Link } from 'react-router'
import { jalali } from '@ry/localization'
import { Button, Card, EmptyState, Select } from '@ry/ui'
import { admin, Resource, useStaff } from './common'
import { amountText, labels } from './finance/amount'

type Entry = { loanId: string; orderId: string; installment: {
  id: string; number: number; dueDate: string; originalRial: string; remainingRial: string; status: string; checkout: boolean
} }
const states: Record<string, string> = { Paid: 'پرداخت‌شده', Cancelled: 'لغوشده', Overdue: 'معوق', PartiallyPaid: 'پرداخت بخشی', Due: 'سررسید امروز', Scheduled: 'آتی' }
const money = (ril: string) => `${amountText(ril, 'IRR')} ${labels.IRR}`

export function InstallmentRegister() {
  const { can } = useStaff()
  const [page, setPage] = useState(1)
  const [balance, setBalance] = useState('open')
  const params = new URLSearchParams({ page: String(page), balance })
  return <section className="stack" aria-label="دفتر اقساط">
    <Card><Select label="وضعیت مانده" value={balance} onChange={event => { setBalance(event.currentTarget.value); setPage(1) }}>
      <option value="open">مانده‌دار</option><option value="overdue">معوق</option>
      <option value="closed">بدون مانده</option><option value="all">همه اقساط</option>
    </Select></Card>
    <Resource<{ items: Entry[]; hasNext: boolean }> path={`${admin}/installments?${params}`}>
      {({ items, hasNext }) => <>
        {items.length > 0 ? <div className="overflow-x-auto" tabIndex={0} role="region" aria-label="جدول دفتر اقساط">
          <table><caption>اقساط به ترتیب سررسید</caption>
            <thead><tr>{['قسط', 'سررسید', 'وضعیت', 'مبلغ اولیه', 'مانده', 'سوابق مرتبط'].map(title => <th scope="col" key={title}>{title}</th>)}</tr></thead>
            <tbody>{items.map(({ loanId, orderId, installment: part }) => <tr key={part.id}>
              <th scope="row">{part.number.toLocaleString('fa-IR')}{part.checkout ? ' · پیش‌پرداخت' : ''}</th>
              <td>{jalali(new Date(`${part.dueDate}T00:00:00Z`))}</td><td>{states[part.status] ?? 'وضعیت نامشخص'}</td>
              <td>{money(part.originalRial)}</td><td>{money(part.remainingRial)}</td>
              <td><div className="row"><Link to={`/contracts/${loanId}`}>قرارداد</Link>
                {can('orders.read') && <Link to={`/orders/${orderId}`}>سفارش</Link>}</div></td>
            </tr>)}</tbody>
          </table>
        </div> : <EmptyState title="قسطی در این صفحه نیست">برای مشاهده اقساط دیگر، فیلتر یا صفحه را تغییر دهید.</EmptyState>}
        {(page > 1 || hasNext) && <div className="between">
          <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
          <span>صفحه {page.toLocaleString('fa-IR')}</span>
          <Button disabled={!hasNext || page >= 100000} onClick={() => setPage(page + 1)}>بعدی</Button>
        </div>}
      </>}
    </Resource>
  </section>
}
