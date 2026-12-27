import { useState } from 'react'
import { useMutation } from '@tanstack/react-query'
import { Link } from 'react-router'
import { Button, Card, EmptyState, Input, Select } from '@ry/ui'
import { jalali } from '@ry/localization'
import { admin, api, errorText, Resource, useStaff } from './common'

const root = `${admin}/reconciliation`
export type StatementCase = { id: string; statementId: string; rowNumber: number; reference: string; status: string }
type History = { action: string; actorId: string; reasonCode: string; note: string | null; atUtc: string }
type Decision = { reasonCode: string; note: string | null }

export function ReconciliationCase({ statementId, row, issue, refresh }: {
  statementId: string; row: number; issue?: StatementCase | null; refresh: () => void
}) {
  const { can } = useStaff()
  const [history, setHistory] = useState(false)
  const [decision, setDecision] = useState<Decision>()
  const [revision, setRevision] = useState(0)
  const path = `${root}/statements/${statementId}/rows/${row}`
  const correctionParams = new URLSearchParams({ statement: statementId, row: String(row) })
  const action = !issue ? 'investigate' : issue.status === 'Investigating' ? 'resolve' : null
  const save = useMutation({
    mutationFn: (command: Decision) => api.post<StatementCase>(`${path}/${action}`, command),
    retry: false,
    onSuccess: () => { setDecision(undefined); setRevision(value => value + 1); refresh() },
  })
  return <div className="stack">
    <p>{issue?.status === 'Resolved' ? 'رسیدگی بسته شده است' : issue ? 'در دست بررسی' : 'رسیدگی آغاز نشده است'}</p>
    {can('reconciliation.resolve') && action && (!decision ? <form className="stack" onSubmit={event => {
      event.preventDefault()
      save.reset()
      const data = new FormData(event.currentTarget)
      const reasonCode = String(data.get('reason') ?? '').trim()
      const note = String(data.get('note') ?? '').trim()
      if (/^[A-Za-z0-9._-]{1,80}$/.test(reasonCode)) setDecision({ reasonCode, note: note || null })
    }}>
      <Input name="reason" label="کد دلیل رسیدگی (لاتین)" dir="ltr" pattern="[A-Za-z0-9._\-]{1,80}" maxLength={80} required />
      <Input name="note" label="یادداشت رسیدگی" maxLength={500} />
      <Button type="submit">{action === 'investigate' ? 'بازبینی آغاز رسیدگی' : 'بازبینی نتیجه رسیدگی'}</Button>
    </form> : <>
      <p>کد دلیل: <bdi>{decision.reasonCode}</bdi>{decision.note && <> · {decision.note}</>}</p>
      <p>این اقدام فقط وضعیت رسیدگی و سابقه آن را ثبت می‌کند و سند یا مانده مالی را تغییر نمی‌دهد.</p>
      <Button disabled={save.isPending} onClick={() => save.mutate(decision)}>تأیید ثبت رسیدگی</Button>
      <Button variant="ghost" disabled={save.isPending} onClick={() => { setDecision(undefined); save.reset() }}>ویرایش</Button>
    </>)}
    {save.isError && <p role="alert">{errorText(save.error)}</p>}
    {issue && can('finance.journals.create') && <section className="stack" aria-label="اصلاح حسابداری">
      <p>اگر اصلاح مالی لازم است، جداگانه پیش‌نویس سند تعدیلی بسازید. ثبت یا بستن پرونده جایگزین تأیید سند نیست.</p>
      <Link to={`/finance/journals/new?${correctionParams}`}>ایجاد پیش‌نویس سند تعدیلی</Link>
    </section>}
    {issue && <Button variant="outline" onClick={() => setHistory(value => !value)} aria-expanded={history}>سابقه رسیدگی</Button>}
    {issue && history && <Resource<History[]> path={`${path}/history`} revision={revision}>
      {items => <ul className="stack">{items.map(item => <li key={`${item.action}-${item.atUtc}`}>
        {item.action === 'InvestigationStarted' ? 'آغاز رسیدگی' : item.action === 'DiscrepancyResolved' ? 'ثبت نتیجه رسیدگی' : item.action}
        {' · '}{jalali(new Date(item.atUtc))} · <bdi>{item.reasonCode}</bdi>{item.note && <> · {item.note}</>}
      </li>)}</ul>}
    </Resource>}
  </div>
}

export function ReconciliationCases({ revision }: { revision: number }) {
  const [status, setStatus] = useState('Investigating')
  const [page, setPage] = useState(1)
  const params = new URLSearchParams({ status, page: String(page) })
  return <Card className="stack"><h2>پرونده‌های مغایرت</h2>
    <Select label="وضعیت پرونده مغایرت" value={status} onChange={event => { setStatus(event.currentTarget.value); setPage(1) }}>
      <option value="Investigating">در دست بررسی</option><option value="Resolved">بسته‌شده</option>
    </Select>
    <Resource<StatementCase[]> path={`${root}/cases?${params}`} revision={revision}>
      {items => <>
        {items.length ? <ul className="stack">{items.map(item => <li key={item.id}>
          <Link to={`/reconciliation?statement=${item.statementId}&row=${item.rowNumber}`}>باز کردن ردیف <bdi>{item.reference}</bdi></Link>
        </li>)}</ul> : <EmptyState title="پرونده‌ای در این صفحه نیست">برای مشاهده سوابق، وضعیت پرونده را تغییر دهید.</EmptyState>}
        {(page > 1 || items.length === 100) && <div className="between">
          <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
          <Button disabled={items.length < 100 || page >= 100000} onClick={() => setPage(page + 1)}>بعدی</Button>
        </div>}
      </>}
    </Resource>
  </Card>
}
