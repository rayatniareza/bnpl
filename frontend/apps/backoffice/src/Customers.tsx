import { Link } from 'react-router'
import { Button, Card, Select, Table, Tabs } from '@ry/ui'
import { admin, api, Confirm, date, Facts, Listing, Resource, useStaff, type Page } from './common'
import {
  Documents,
  Filters,
  History,
  name,
  Personal,
  Sensitive,
  Status,
  type Application,
  type DocumentInfo,
  type Identity,
} from './Reviews'

const customers = `${admin}/customers`
type Customer = Identity & {
  id: string
  version: number
  mobile: string
  status: string
  kycStatus: string
  createdAt: string
  updatedAt: string
  verifiedAt: string | null
  documents: DocumentInfo[]
  history: Application[]
  onboarding: { percentage: number }
}
type Activity = {
  action: string
  occurredAt: string
  actorId: string | null
  previousStatus: string | null
  status: string
  reason: string | null
}
type Login = {
  device: string
  ipAddress: string
  createdAt: string
  lastSeenAt: string
  expiresAt: string
}
const metrics = {
  totalCustomers: 'کل مشتریان',
  registeredToday: 'عضویت امروز',
  pendingKyc: 'در انتظار احراز هویت',
  approvedKyc: 'تأیید آزمایشی',
  suspendedCustomers: 'حساب‌های تعلیق‌شده',
}
export function Metrics() {
  return (
    <Resource<Record<keyof typeof metrics, number>> path={`${customers}/metrics`}>
      {(data) => (
        <section className="bo-metrics" aria-label="آمار مشتریان">
          {(Object.keys(metrics) as Array<keyof typeof metrics>).map((key) => (
            <Card key={key} className="stack">
              <h3>{metrics[key]}</h3>
              <strong>{data[key].toLocaleString('fa-IR')}</strong>
            </Card>
          ))}
        </section>
      )}
    </Resource>
  )
}
export function Customers() {
  const { can } = useStaff()
  return (
    <Listing<Customer>
      path={customers}
      caption="فهرست مشتریان"
      search={can('customers.read_sensitive') ? 'نام، شماره مشتری یا موبایل' : 'نام یا شماره مشتری'}
      submit={(params, page) =>
        api.post<Page<Customer>>(`${customers}/search`, { ...params, page, pageSize: 20 })
      }
      filters={
        <>
          <Select name="status" label="وضعیت حساب">
            <option value="">همه</option>
            <option value="PendingOnboarding">در انتظار تکمیل</option>
            <option value="Active">فعال</option>
            <option value="Suspended">تعلیق شده</option>
          </Select>
          <Filters />
        </>
      }
      headers={[
        'شماره مشتری',
        'نام و نام خانوادگی',
        'شماره موبایل',
        'وضعیت حساب',
        'وضعیت احراز هویت',
        'تاریخ عضویت',
        'عملیات',
      ]}
      row={(c) => [
        <bdi>{c.customerNumber}</bdi>,
        name(c),
        <bdi dir="ltr">{c.mobile}</bdi>,
        <Status value={c.status} />,
        <Status value={c.kycStatus} />,
        date(c.createdAt),
        <Button asChild variant="outline">
          <Link to={`/customers/${c.id}`}>جزئیات</Link>
        </Button>,
      ]}
    />
  )
}
export function Sessions({ path }: { path: string }) {
  return (
    <Resource<Login[]> path={`${path}/sessions`}>
      {(items) =>
        items.length ? (
          <Table
            caption="نشست‌های فعال"
            headers={['دستگاه', 'نشانی شبکه', 'شروع', 'آخرین فعالیت', 'انقضا']}
            rows={items.map((s) => [
              <bdi>{s.device}</bdi>,
              <bdi>{s.ipAddress}</bdi>,
              date(s.createdAt),
              date(s.lastSeenAt),
              date(s.expiresAt),
            ])}
          />
        ) : (
          <p>نشست فعالی وجود ندارد.</p>
        )
      }
    </Resource>
  )
}
export function Revoke({ path }: { path: string }) {
  const { can } = useStaff()
  return can('identity.sessions.revoke') ? (
    <Confirm
      title="قطع نشست‌ها"
      reason
      danger
      run={(form) => api.post(`${path}/sessions/revoke`, { reason: form.get('reason') })}
    />
  ) : null
}
export function CustomerDetail({ id }: { id: string }) {
  const { can } = useStaff()
  const path = `${customers}/${id}`
  return (
    <Resource<Customer> path={path}>
      {(c) => {
        const suspended = c.status === 'Suspended'
        const action = suspended ? 'activate' : 'suspend'
        return (
          <>
            <Card className="stack">
              <div className="between">
                <h2>
                  {name(c)} · <bdi>{c.customerNumber}</bdi>
                </h2>
                <Status value={c.status} />
              </div>
              <div className="bo-actions">
                {can(`customers.${action}`) && (
                  <Confirm
                    key={action}
                    title={suspended ? 'فعال‌سازی حساب' : 'تعلیق حساب'}
                    danger={!suspended}
                    reason
                    run={(form) =>
                      api.post(`${path}/${action}`, {
                        reason: form.get('reason'),
                        version: c.version,
                      })
                    }
                  >
                    {name(c)} · {c.customerNumber}
                  </Confirm>
                )}
                <Revoke path={path} />
              </div>
            </Card>
            <Tabs
              label="پرونده مشتری"
              items={{
                'نمای کلی': (
                  <Card>
                    <Facts
                      values={{
                        'شماره موبایل': <bdi dir="ltr">{c.mobile}</bdi>,
                        'احراز هویت': <Status value={c.kycStatus} />,
                        'تکمیل پرونده': `${c.onboarding.percentage.toLocaleString('fa-IR')}٪`,
                        عضویت: date(c.createdAt),
                        'آخرین تغییر': date(c.updatedAt),
                        تأیید: date(c.verifiedAt),
                      }}
                    />
                  </Card>
                ),
                'اطلاعات فردی': (
                  <Card className="stack">
                    <Personal person={c} />
                    <Sensitive path={path} />
                  </Card>
                ),
                ...(can('customers.kyc.read')
                  ? { 'احراز هویت': <History items={c.history} /> }
                  : {}),
                ...(can('customers.documents.read')
                  ? { مدارک: <Documents items={c.documents} /> }
                  : {}),
                ...(can('identity.sessions.read')
                  ? {
                      'نشست‌های فعال': (
                        <Card>
                          <Sessions path={path} />
                        </Card>
                      ),
                    }
                  : {}),
                'تاریخچه فعالیت': (
                  <Listing<Activity>
                    path={`${path}/activity`}
                    caption="تاریخچه فعالیت"
                    headers={['تاریخ', 'فعالیت', 'کاربر', 'وضعیت پیشین', 'وضعیت', 'دلیل']}
                    row={(a) => [
                      date(a.occurredAt),
                      a.action,
                      <bdi>{a.actorId}</bdi>,
                      a.previousStatus && <Status value={a.previousStatus} />,
                      <Status value={a.status} />,
                      a.reason,
                    ]}
                  />
                ),
              }}
            />
          </>
        )
      }}
    </Resource>
  )
}
