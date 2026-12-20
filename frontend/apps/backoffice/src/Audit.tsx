import { Button, Dialog, Input } from '@ry/ui'
import { admin, api, date, Facts, Listing, Resource, type Page } from './common'
import { DateRange } from './Reviews'

const events = `${admin}/audit-events`
type Event = {
  id: string
  occurredAt: string
  actorId: string | null
  actorType: string
  module: string
  action: string
  targetType: string
  targetId: string
  outcome: string
  reasonCode: string | null
  correlationId: string
  traceId: string | null
  sanitizedMetadata: { requestMethod: string | null } | null
}
export function auditQuery(params: Record<string, string>, page: number) {
  const query = new URLSearchParams({ ...params, page: String(page), pageSize: '20' })
  if (params.from) query.set('from', `${params.from}T00:00:00+03:30`)
  if (params.to) {
    const tomorrow = new Date(params.to)
    tomorrow.setUTCDate(tomorrow.getUTCDate() + 1)
    query.set('to', `${tomorrow.toISOString().slice(0, 10)}T00:00:00+03:30`)
  }
  return query
}
export function Audit() {
  return (
    <Listing<Event>
      path={events}
      caption="تاریخچه رویدادها"
      submit={(params, page) => api.get<Page<Event>>(`${events}?${auditQuery(params, page)}`)}
      filters={
        <>
          <DateRange />
          <Input label="شناسه کاربر" name="actorId" dir="ltr" />
          <Input label="عملیات" name="action" />
          <Input label="ماژول" name="module" />
          <Input label="نوع هدف" name="targetType" />
          <Input label="شناسه هدف" name="targetId" dir="ltr" />
          <Input label="شناسه پیگیری" name="correlationId" dir="ltr" />
        </>
      }
      headers={['زمان', 'ماژول', 'عملیات', 'عامل', 'هدف', 'نتیجه', 'شناسه پیگیری', 'جزئیات']}
      row={(e) => [
        date(e.occurredAt),
        e.module,
        e.action,
        e.actorType,
        e.targetType,
        e.outcome,
        <bdi>{e.correlationId}</bdi>,
        <Dialog
          key={e.id}
          title="جزئیات رویداد"
          trigger={<Button variant="outline">جزئیات</Button>}
        >
          <Resource<Event> path={`${events}/${e.id}`}>
            {(entry) => (
              <Facts
                values={{
                  زمان: date(entry.occurredAt),
                  'شناسه عامل': entry.actorId,
                  'شناسه هدف': entry.targetId,
                  عملیات: entry.action,
                  'کد دلیل': entry.reasonCode,
                  نتیجه: entry.outcome,
                  'شناسه پیگیری': entry.correlationId,
                  ...(entry.traceId ? { ردیابی: entry.traceId } : {}),
                  ...(entry.sanitizedMetadata
                    ? { 'روش درخواست': entry.sanitizedMetadata.requestMethod }
                    : {}),
                }}
              />
            )}
          </Resource>
        </Dialog>,
      ]}
    />
  )
}
