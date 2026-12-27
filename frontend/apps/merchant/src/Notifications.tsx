import { useMutation } from '@tanstack/react-query'
import { Link } from 'react-router'
import { jalali } from '@ry/localization'
import { Badge, Button, Card, EmptyState, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { api, merchantPath, message, useMerchant, useMerchantQuery } from './api'

type Notice = { id: string; kind: string; reference: string; createdAtUtc: string; readAtUtc: string | null }

export function MerchantNotifications() {
  const { merchantId } = useMerchant()
  const notices = useMerchantQuery<Notice[]>('notifications')
  const mark = useMutation({
    mutationFn: (id: string) => api.post<void>(merchantPath(merchantId, `notifications/${encodeURIComponent(id)}/read`)),
    retry: false,
    onSuccess: async () => { await notices.refetch() },
  })
  return <section className="stack">
    <PageHeader title="اعلان‌های پذیرنده" />
    {mark.isError && <p role="alert">{message(mark.error)}</p>}
    {notices.isPending ? <Spinner /> : notices.isError ? <ErrorState message={message(notices.error)} retry={notices.refetch} />
      : notices.data.length ? <ul className="stack" aria-label="صندوق اعلان‌های پذیرنده">
        {notices.data.map(item => <li key={item.id}><Card className="stack">
          <div className="between">
            <h2>{item.kind === 'SettlementCompleted' ? 'تسویه تکمیل شد' : 'اعلان پذیرنده'}</h2>
            <Badge>{item.readAtUtc ? 'خوانده شده' : 'خوانده نشده'}</Badge>
          </div>
          <time dateTime={item.createdAtUtc}>{jalali(new Date(item.createdAtUtc))}</time>
          {item.kind === 'SettlementCompleted' && <>
            <p className="break-all">شناسه دسته: <bdi>{item.reference}</bdi></p>
            <Link to={`/settlement/statements/${encodeURIComponent(item.reference)}`}>مشاهده صورت‌حساب تسویه</Link>
          </>}
          {!item.readAtUtc && <Button variant="outline" disabled={mark.isPending} onClick={() => mark.mutate(item.id)}>علامت‌گذاری به‌عنوان خوانده شده</Button>}
        </Card></li>)}
      </ul> : <EmptyState title="اعلانی ثبت نشده است">نتیجه تسویه‌های تکمیل‌شده در این بخش نمایش داده می‌شود.</EmptyState>}
  </section>
}
