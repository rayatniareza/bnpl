import { useMutation } from '@tanstack/react-query'
import { Link } from 'react-router'
import { jalali } from '@ry/localization'
import { Badge, Button, Card, EmptyState, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { api, me, message, usePrivate } from './api'

const path = `${me}/notifications`
type Notice = { id: string; kind: string; reference: string; createdAtUtc: string; readAtUtc: string | null }
const titles: Record<string, string> = {
  PurchaseConfirmed: 'خرید اعتباری تأیید شد', PurchaseFailed: 'خرید اعتباری انجام نشد',
  InstallmentDue: 'سررسید قسط', InstallmentOverdue: 'قسط معوق', RepaymentReceived: 'پرداخت قسط ثبت شد',
  RefundCompleted: 'مرجوعی تکمیل شد', PaymentRequiresInvestigation: 'نتیجه پرداخت در حال بررسی است',
}

function destination(item: Notice) {
  if (item.kind === 'PurchaseConfirmed') return { to: `/purchases/${item.reference}`, label: 'مشاهده خرید' }
  if (['InstallmentDue', 'InstallmentOverdue', 'RepaymentReceived'].includes(item.kind)) return { to: '/installments', label: 'مشاهده اقساط و پرداخت‌ها' }
  return null
}

export function RecentNotices() {
  const inbox = usePrivate<Notice[]>(path)
  if (inbox.isSuccess && !inbox.data.length) return null
  return <Card className="stack">
    <h2>اعلان‌های اخیر</h2>
    {inbox.isPending ? <Spinner /> : inbox.isError ? <ErrorState message={message(inbox.error)} retry={inbox.refetch} />
      : <ul className="stack" aria-label="اعلان‌های اخیر">
        {inbox.data.slice(0, 3).map(item => {
          const action = destination(item)
          const title = titles[item.kind] ?? 'اعلان حساب'
          return <li key={item.id} className="between">
            <Link to={action?.to ?? '/notifications'}>{title}</Link>
            {!item.readAtUtc && <Badge>خوانده نشده</Badge>}
          </li>
        })}
      </ul>}
    <Link to="/notifications">همه اعلان‌ها</Link>
  </Card>
}

export function Notifications() {
  const inbox = usePrivate<Notice[]>(path)
  const mark = useMutation({
    mutationFn: (id: string) => api.post<void>(`${path}/${encodeURIComponent(id)}/read`),
    retry: false,
    onSuccess: async () => { await inbox.refetch() },
  })
  return <section className="stack">
    <PageHeader title="اعلان‌ها" />
    {mark.isError && <p role="alert">{message(mark.error)}</p>}
    {inbox.isPending ? <Spinner /> : inbox.isError ? <ErrorState message={message(inbox.error)} retry={inbox.refetch} />
      : inbox.data.length ? <ul className="stack" aria-label="صندوق اعلان‌ها">
        {inbox.data.map(item => {
          const action = destination(item)
          return <li key={item.id}><Card className="stack">
            <div className="between"><h2>{titles[item.kind] ?? 'اعلان حساب'}</h2><Badge>{item.readAtUtc ? 'خوانده شده' : 'خوانده نشده'}</Badge></div>
            <time dateTime={item.createdAtUtc}>{jalali(new Date(item.createdAtUtc))}</time>
            {action && <Link to={action.to}>{action.label}</Link>}
            {!item.readAtUtc && <Button variant="outline" disabled={mark.isPending} onClick={() => mark.mutate(item.id)}>علامت‌گذاری به‌عنوان خوانده شده</Button>}
          </Card></li>
        })}
      </ul> : <EmptyState title="اعلانی ثبت نشده است">تأیید خرید و یادآوری اقساط در اینجا نمایش داده می‌شود.</EmptyState>}
  </section>
}
