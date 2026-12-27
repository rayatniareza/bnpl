import { Badge, Card } from '@ry/ui'
import { api, Confirm, date, Facts, Resource, useStaff } from './common'

type FollowUp = {
  trackingReference: string
  status: 'Open' | 'Resolved'
  createdAt: string
  resolvedAt: string | null
}

export function ReviewFollowUps({ applicationPath, assignedReviewerId }: {
  applicationPath: string
  assignedReviewerId: string | null
}) {
  const { can, id } = useStaff()
  if (!can('customers.kyc.read')) return null
  const canResolve = can('customers.kyc.review') && (!assignedReviewerId || assignedReviewerId === id)
  const path = `${applicationPath}/follow-ups`
  return (
    <Card className="stack">
      <h2>درخواست‌های پیگیری احراز هویت</h2>
      <Resource<FollowUp[]> path={path}>
        {(items) => items.length ? items.map((item) => (
          <div className="stack border-t border-line pt-3" key={item.trackingReference}>
            <div className="row">
              <Badge tone={item.status === 'Open' ? 'warning' : 'success'}>
                {item.status === 'Open' ? 'در انتظار رسیدگی' : 'رسیدگی‌شده'}
              </Badge>
            </div>
            <Facts values={{
              'کد پیگیری': <span dir="ltr" className="[overflow-wrap:anywhere]">{item.trackingReference}</span>,
              'زمان ثبت': date(item.createdAt),
              'زمان رسیدگی': date(item.resolvedAt),
            }} />
            {item.status === 'Open' && canResolve && (
              <Confirm title="اتمام رسیدگی به پیگیری" run={() => api.post(`${path}/${item.trackingReference}/resolve`)}>
                <p>کد پیگیری: <bdi dir="ltr" className="[overflow-wrap:anywhere]">{item.trackingReference}</bdi></p>
                <p>این اقدام فقط درخواست پیگیری را می‌بندد و تصمیم احراز هویت را تغییر نمی‌دهد.</p>
              </Confirm>
            )}
          </div>
        )) : <p>درخواست پیگیری ثبت نشده است.</p>}
      </Resource>
    </Card>
  )
}
