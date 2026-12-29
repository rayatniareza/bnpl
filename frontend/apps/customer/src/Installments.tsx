import { useState } from 'react'
import { secureUuid } from '@ry/api-client'
import { Link, useSearchParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { formatToman, jalali, latinDigits } from '@ry/localization'
import { Badge, Button, Card, EmptyState, ErrorState, Input, PageHeader, Select, Spinner } from '@ry/ui'
import { api } from './api'

const path = '/api/v1/customers/me/loans'
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
type Part = { id: string; number: number; dueDate: string; remainingRial: string; originalRial: string; checkout: boolean; status: string }
type Loan = { id: string; number: string; outstandingRial: string; installments: Part[] }
type Receipt = { id: string; amountRial: string; status: string; completedAtUtc: string | null }
type Payment = { amountRial: string; mode: 'Single' | 'Partial' | 'Multiple' | 'Early' }
const labels: Record<string, string> = { Paid: 'پرداخت‌شده', Cancelled: 'لغوشده', Overdue: 'معوق', PartiallyPaid: 'پرداخت بخشی', Due: 'سررسید امروز', Scheduled: 'آتی' }

function Contract({ loan }: { loan: Loan }) {
  const cache = useQueryClient()
  const [amount, setAmount] = useState('')
  const [key, setKey] = useState(secureUuid)
  const [review, setReview] = useState<Payment | null>(null)
  const [count, setCount] = useState('2')
  const receiptsPath = `${path}/${loan.id}/repayments`
  const receipts = useQuery({ queryKey: ['credit-loan-receipts', loan.id], queryFn: () => api.get<Receipt[]>(receiptsPath), retry: false, gcTime: 0,
    refetchInterval: q => q.state.data?.some(r => r.status === 'Pending') ? 3000 : false })
  const pending = receipts.data?.some(r => r.status === 'Pending')
  const pay = useMutation({ mutationFn: (command: Payment) => api.post<Receipt>(receiptsPath, command, key), retry: false,
    onSuccess: async () => {
      await receipts.refetch()
      await cache.invalidateQueries({ queryKey: ['credit-loans'] })
      setKey(secureUuid()); setAmount(''); setReview(null)
    } })
  const enabled = receipts.isSuccess && !pending && !pay.isPending
  const open = loan.installments.filter(p => !p.checkout && BigInt(p.remainingRial) > 0n)
  const next = open[0]
  const normalized = latinDigits(amount).replace(/[٬, ]/g, '')
  const partialValid = /^\d{1,19}$/.test(normalized) && BigInt(normalized) > 0n && BigInt(normalized) <= BigInt(loan.outstandingRial)
  const multiple = open.slice(0, Number(count)).reduce((sum, item) => sum + BigInt(item.remainingRial), 0n).toString()
  const projected = review ? BigInt(loan.outstandingRial) - BigInt(review.amountRial) : 0n
  return <Card className="stack">
    <h2>قرارداد <bdi>{loan.number}</bdi></h2>
    <p>مانده اصل بدهی: <strong>{money(loan.outstandingRial)}</strong></p>
    <ol className="stack" aria-label="جدول اقساط">{loan.installments.map(part => <li key={part.id} className="between">
      <span>{part.checkout ? 'پرداخت هنگام خرید' : `قسط ${part.number.toLocaleString('fa-IR')}`} · {jalali(new Date(part.dueDate + 'T00:00:00Z'))}</span>
      <span>{part.remainingRial === '0' ? `بدون مانده · ${money(part.originalRial)}` : money(part.remainingRial)}</span>
      <Badge tone={part.status === 'Overdue' ? 'danger' : part.status === 'Due' ? 'warning' : part.status === 'Paid' ? 'success' : 'neutral'}>{labels[part.status] ?? 'وضعیت نامشخص'}</Badge>
    </li>)}</ol>
    {next && !review && <form className="stack" onSubmit={e => { e.preventDefault(); if (enabled && partialValid) setReview({ amountRial: BigInt(normalized).toString(), mode: 'Partial' }) }}>
      <Input label="مبلغ پرداخت بخشی (ریال)" dir="ltr" inputMode="numeric" required value={amount} onChange={e => setAmount(e.target.value)} />
      {amount && !partialValid && <p>مبلغ ریالی باید عددی صحیح، بیشتر از صفر و حداکثر برابر مانده اصل بدهی باشد.</p>}
      <Button type="submit" disabled={!enabled || !partialValid}>پرداخت آزمایشی بخشی</Button>
      <Button type="button" variant="outline" disabled={!enabled} onClick={() => setReview({ amountRial: next.remainingRial, mode: 'Single' })}>پرداخت قسط بعدی</Button>
      {open.length > 1 && <>
        <Select label="تعداد اقساط متوالی" value={Math.min(Number(count), open.length).toString()} onChange={event => setCount(event.currentTarget.value)}>
          {open.slice(1).map((part, index) => <option key={part.id} value={index + 2}>{(index + 2).toLocaleString('fa-IR')}</option>)}
        </Select>
        <Button type="button" variant="outline" disabled={!enabled} onClick={() => setReview({ amountRial: multiple, mode: 'Multiple' })}>پرداخت چند قسط</Button>
      </>}
      <Button type="button" variant="outline" disabled={!enabled} onClick={() => setReview({ amountRial: loan.outstandingRial, mode: 'Early' })}>تسویه کامل آزمایشی</Button>
    </form>}
    {review && <section className="stack" aria-label="بازبینی پرداخت">
      <h3>بازبینی پرداخت آزمایشی</h3>
      <p>مبلغ پرداخت: <strong>{money(review.amountRial)}</strong></p>
      {projected >= 0n && <p>مانده برآوردی اصل بدهی پس از ثبت: {money(projected.toString())}</p>}
      <p>آزاد شدن اعتبار منوط به تأیید و ثبت پرداخت و شرایط خط اعتباری است.</p>
      {!pay.isError && <>
        <Button disabled={!enabled || BigInt(review.amountRial) > BigInt(loan.outstandingRial)} onClick={() => pay.mutate(review)}>تأیید مبلغ و پرداخت آزمایشی</Button>
        <Button variant="ghost" disabled={pay.isPending} onClick={() => setReview(null)}>بازگشت به گزینه‌های پرداخت</Button>
      </>}
    </section>}
    {pay.isError && <p role="alert">نتیجه ارسال روشن نیست. وضعیت پرداخت را بررسی کنید و تا مشخص شدن نتیجه، پرداخت دیگری انجام ندهید.</p>}
    {pending && <p role="status">در انتظار تأیید و ثبت پرداخت؛ دوباره پرداخت نکنید.</p>}
    {receipts.isError && <ErrorState message="دریافت تاریخچه پرداخت ممکن نشد" retry={receipts.refetch} />}
    {!!receipts.data?.length && <><h3>تاریخچه پرداخت</h3><ul className="stack">{receipts.data.map(receipt => <li key={receipt.id}>
      <bdi>{receipt.id}</bdi> · {money(receipt.amountRial)} · {receipt.status === 'Completed' ? 'ثبت‌شده' : receipt.status === 'Pending' ? 'در انتظار ثبت' : 'نتیجه نیازمند بررسی'}
      {receipt.completedAtUtc && <> · {jalali(new Date(receipt.completedAtUtc))}</>}
    </li>)}</ul></>}
    <Button variant="ghost" onClick={() => { void receipts.refetch(); void cache.invalidateQueries({ queryKey: ['credit-loans'] }) }}>بررسی وضعیت</Button>
  </Card>
}

export function Installments() {
  const [search] = useSearchParams()
  const contract = search.get('contract')
  const session = useQuery({ queryKey: ['loan-auth'], queryFn: () => api.get<{ authenticated: boolean }>('/api/v1/auth/customer/status'), retry: false, gcTime: 0 })
  const loans = useQuery({ queryKey: ['credit-loans', contract], enabled: session.data?.authenticated === true, queryFn: () => api.get<Loan[]>(contract ? `${path}?id=${encodeURIComponent(contract)}` : path), retry: false, gcTime: 0, refetchInterval: 10000 })
  return <><PageHeader title="اقساط و خریدهای من" />
    {contract && <Link to="/installments">مشاهده همه اقساط</Link>}
    {session.data?.authenticated === false ? <Button asChild><Link to="/login">ورود به حساب مشتری</Link></Button>
      : session.isError || loans.isError ? <ErrorState message="دریافت اقساط ممکن نشد" retry={session.isError ? session.refetch : loans.refetch} />
        : !loans.data ? <Spinner /> : !loans.data.length ? <EmptyState title="قرارداد خریدی ثبت نشده است">پس از تأیید خرید اعتباری، جدول اقساط در اینجا نمایش داده می‌شود.</EmptyState>
          : <><p>همه پرداخت‌ها در این محیط آزمایشی هستند.</p>{loans.data.map(loan => <Contract key={loan.id} loan={loan} />)}</>}
  </>
}
