import { useState } from 'react'
import { secureUuid } from '@ry/api-client'
import { Link, useParams } from 'react-router'
import { Alert, Button, Card, Input, PageHeader, Select, Spinner } from '@ry/ui'
import { useMutation } from '@tanstack/react-query'
import {
  api,
  Confirm,
  date,
  errorText,
  Facts,
  FormValidation,
  Listing,
  Resource,
  useStaff,
} from '../common'
import { base, field, label, money, Open, Results, rial, State, uuid } from './Common'

type Facility = {
  id: string
  facilityNumber: string
  customerId: string
  facilityType: string
  status: string
  organizationId?: string
  creditLimitRial: string
  utilizedAmountRial: string
  reservedAmountRial: string
  blockedAmountRial: string
  spendableRial: string
  expiresAtUtc?: string
}
type Movement = {
  movementType: string
  amountRial: string
  createdAtUtc: string
  reasonCode: string
  facilityId: string
}
type Adjustment = {
  id: string
  action: string
  amountRial: string
  reason: string
  status: string
  requestedBy: string
  createdAtUtc: string
}
type Reservation = {
  id: string
  reservationNumber: string
  facilityId: string
  status: string
  reservedPrincipalRial: string
  expiresAtUtc: string
}
type Exposure = {
  approvedLimitRial: string
  utilizedRial: string
  reservedRial: string
  blockedRial: string
  allocatedLimitCeilingRial?: string
  exposureCeilingRial?: string
}
type Integrity = {
  verifiedAtUtc: string
  facilitiesChecked: number
  valid: boolean
  findings: { facilityId?: string; code: string; sequenceNumber?: number }[]
}
const facilities = `${base}/facilities`
const adjustments = `${base}/adjustments`
const states = ['Active', 'Frozen', 'Suspended', 'Expired', 'Closed', 'PendingActivation']

function StatusFilter({ states }: { states: string[] }) {
  return (
    <Select name="status" label="وضعیت">
      <option value="">همه وضعیت‌ها</option>
      {states.map((value) => (
        <option key={value} value={value}>
          {label(value)}
        </option>
      ))}
    </Select>
  )
}
export function Facilities({ customerId }: { customerId?: string }) {
  const query = customerId ? `?customerId=${customerId}` : ''
  return (
    <Listing<Facility>
      path={facilities + query}
      caption="خطوط اعتباری"
      search={false}
      filters={<StatusFilter states={states} />}
      headers={['شماره اعتبار', 'نوع', 'وضعیت', 'سقف', 'قابل استفاده', 'عملیات']}
      row={(item) => [
        <bdi>{item.facilityNumber}</bdi>,
        label(item.facilityType),
        <State value={item.status} />,
        money(item.creditLimitRial),
        money(item.spendableRial),
        <Open to={`/credit/${item.id}`} />,
      ]}
    />
  )
}
const movementNames: Record<string, string> = {
  Activated: 'فعال‌سازی',
  LimitIncreased: 'افزایش سقف',
  LimitDecreased: 'کاهش سقف',
  Reserved: 'رزرو',
  Released: 'آزادسازی رزرو',
  ReservationExpired: 'انقضای رزرو',
  Captured: 'مصرف',
  Restored: 'بازگشت',
  Reversed: 'برگشت مصرف',
  Blocked: 'مسدودی',
  Unblocked: 'رفع مسدودی',
  FacilityFrozen: 'مسدودسازی',
  FacilityUnfrozen: 'رفع انسداد',
  FacilitySuspended: 'تعلیق',
  FacilityReactivated: 'فعال‌سازی مجدد',
  FacilityExpired: 'انقضا',
  FacilityClosed: 'بستن',
  AmountBlocked: 'مسدودی مبلغ',
  AmountUnblocked: 'رفع مسدودی مبلغ',
}
function Movements({ facilityId }: { facilityId: string }) {
  return (
    <Listing<Movement>
      path={`${facilities}/${facilityId}/movements`}
      caption="گردش اعتبار"
      search={false}
      headers={['عملیات', 'مبلغ', 'زمان', 'دلیل']}
      row={(item) => [
        movementNames[item.movementType] ?? label(item.movementType),
        money(item.amountRial),
        date(item.createdAtUtc),
        <bdi>{item.reasonCode}</bdi>,
      ]}
    />
  )
}
const key = secureUuid
function CapacityActions({ item }: { item: Facility }) {
  const { can } = useStaff()
  const change = (form: FormData, action: string) =>
    api.post(`${facilities}/${item.id}/${action}`, {
      reason: field(form, 'reason'),
      idempotencyKey: key(),
      ...(['block', 'unblock'].includes(action) ? { amountRial: rial(form, 'amountRial') } : {}),
    })
  const make = ({ action, title }: { action: string; title: string }) => (
    <Confirm
      key={action}
      title={title}
      reason
      testId={`credit-${action === 'unfreeze' ? 'reactivate' : action}`}
      danger={['freeze', 'suspend', 'block'].includes(action)}
      run={(form) => change(form, action)}
    >
      {['block', 'unblock'].includes(action) && (
        <Input label="مبلغ (ریال)" name="amountRial" dir="ltr" inputMode="numeric" required />
      )}
    </Confirm>
  )
  const options =
    item.status === 'Active'
      ? [
          { action: 'freeze', title: 'مسدودسازی خط اعتباری' },
          { action: 'suspend', title: 'تعلیق اعتبار' },
        ]
      : item.status === 'Frozen'
        ? [{ action: 'unfreeze', title: 'رفع مسدودی خط اعتباری' }]
        : item.status === 'Suspended'
          ? [{ action: 'reactivate', title: 'فعال‌سازی مجدد' }]
          : []
  return (
    <div className="row">
      {can('credit.facilities.freeze') && options.map(make)}
      {can('credit.facilities.adjust') &&
        ['Active', 'Frozen', 'Suspended'].includes(item.status) &&
        make({ action: 'block', title: 'مسدودسازی مبلغ' })}
      {can('credit.facilities.adjust') &&
        BigInt(item.blockedAmountRial) > 0n &&
        make({ action: 'unblock', title: 'رفع مسدودی مبلغ' })}
      {can('credit.facilities.adjust') && item.status === 'Active' && (
        <Confirm
          title="درخواست تغییر سقف"
          testId="credit-request-adjustment"
          reason
          run={(form) =>
            api.post(adjustments, {
              facilityId: item.id,
              action: field(form, 'action'),
              amountRial: rial(form, 'amountRial'),
              reason: field(form, 'reason'),
              idempotencyKey: key(),
            })
          }
        >
          <Select label="نوع تغییر" name="action">
            <option value="IncreaseLimit">افزایش سقف</option>
            <option value="DecreaseLimit">کاهش سقف</option>
          </Select>
          <Input
            label="مبلغ تغییر (ریال)"
            name="amountRial"
            dir="ltr"
            inputMode="numeric"
            required
          />
        </Confirm>
      )}
    </div>
  )
}
function Adjustments({ facilityId }: { facilityId: string }) {
  const staff = useStaff()
  return (
    <Listing<Adjustment>
      path={`${adjustments}?facilityId=${facilityId}`}
      caption="درخواست‌های تغییر سقف"
      search={false}
      headers={['نوع', 'مبلغ', 'دلیل', 'تاریخ', 'وضعیت', 'عملیات']}
      row={(item) => [
        label(item.action),
        money(item.amountRial),
        item.reason,
        date(item.createdAtUtc),
        <State value={item.status} />,
        ['Pending', 'PendingApproval'].includes(item.status) &&
        item.requestedBy !== staff.id &&
        staff.can('credit.adjustments.approve') ? (
          <Confirm
            title="تأیید تغییر سقف"
            testId="credit-approve-adjustment"
            run={() => api.post(`${adjustments}/${item.id}/approve`, { idempotencyKey: key() })}
          />
        ) : (
          '—'
        ),
      ]}
    />
  )
}
export function FacilityDetail() {
  const { id } = useParams()
  if (!id || !uuid.test(id)) return <Alert>شناسه اعتبار معتبر نیست.</Alert>
  return (
    <Resource<Facility> path={`${facilities}/${id}`}>
      {(item) => (
        <div className="stack" key={id}>
          <Card className="stack">
            <h2>
              جزئیات خط اعتباری <bdi>{item.facilityNumber}</bdi>
            </h2>
            <Facts
              values={{
                وضعیت: <State value={item.status} />,
                نوع: label(item.facilityType),
                مشتری: item.customerId,
                سازمان: item.organizationId,
                'سقف اعتبار': money(item.creditLimitRial),
                'قابل استفاده': money(item.spendableRial),
                مصرف‌شده: money(item.utilizedAmountRial),
                رزروشده: money(item.reservedAmountRial),
                مسدودشده: money(item.blockedAmountRial),
                'اعتبار تا': date(item.expiresAtUtc),
              }}
            />
            <CapacityActions item={item} />
          </Card>
          <h2>درخواست‌های تغییر سقف</h2>
          <Adjustments facilityId={id} />
          <h2>تاریخچه تغییرات</h2>
          <Movements facilityId={id} />
        </div>
      )}
    </Resource>
  )
}
export function Reservations() {
  const { can } = useStaff()
  return (
    <Listing<Reservation>
      path={`${base}/reservations`}
      caption="رزروهای اعتبار"
      search={false}
      filters={
        <StatusFilter states={['Active', 'Captured', 'Released', 'Expired', 'PendingResolution']} />
      }
      headers={['رزرو', 'وضعیت', 'اصل رزروشده', 'انقضا', 'خط اعتباری']}
      row={(item) => [
        <Link to={`/credit/reservations/${item.id}`}><bdi>{item.reservationNumber}</bdi></Link>,
        <State value={item.status} />,
        money(item.reservedPrincipalRial),
        date(item.expiresAtUtc),
        can('credit.facilities.read') ? (
          <Open to={`/credit/${item.facilityId}`} />
        ) : (
          <bdi>{item.facilityId}</bdi>
        ),
      ]}
    />
  )
}
export function ReservationDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  return <section className="stack"><PageHeader title="جزئیات رزرو اعتبار" />
    <Link to="/credit/reservations">همه رزروها</Link>
    <Resource<Reservation & {
      sourceReferenceId: string; purchaseAmountRial: string; immediatePaymentRial: string;
      drawId: string | null; capturedAtUtc: string | null;
    }> path={`${base}/reservations/${encodeURIComponent(id ?? '')}`}>
      {row => <Card className="stack">
        <h2><bdi>{row.reservationNumber}</bdi> · <State value={row.status} /></h2>
        <Facts values={{
          'مرجع سفارش': <bdi>{row.sourceReferenceId}</bdi>,
          'مبلغ خرید': money(row.purchaseAmountRial),
          'اصل رزروشده': money(row.reservedPrincipalRial),
          'پرداخت اولیه': money(row.immediatePaymentRial),
          'زمان انقضا': date(row.expiresAtUtc),
          ...(row.capturedAtUtc && { 'زمان ثبت مصرف اعتبار': date(row.capturedAtUtc) }),
          ...(row.drawId && { 'شناسه برداشت اعتبار': <bdi>{row.drawId}</bdi> }),
        }} />
        {can('credit.facilities.read') && <Link to={`/credit/${row.facilityId}`}>خط اعتباری و گردش مصرف</Link>}
      </Card>}
    </Resource>
  </section>
}
function ExposureFacts({ data }: { data: Exposure }) {
  const used = BigInt(data.utilizedRial) + BigInt(data.reservedRial)
  const remaining =
    data.exposureCeilingRial == null ? null : BigInt(data.exposureCeilingRial) - used
  return (
    <Facts
      values={{
        'سقف تخصیص': money(data.allocatedLimitCeilingRial),
        'سقف تعهدات': money(data.exposureCeilingRial),
        'اعتبار تخصیص‌یافته': money(data.approvedLimitRial),
        مصرف‌شده: money(data.utilizedRial),
        رزروشده: money(data.reservedRial),
        مسدودشده: money(data.blockedRial),
        'ظرفیت تعهدات باقی‌مانده': money(remaining?.toString()),
      }}
    />
  )
}
export function ExposureReport({ organizationId }: { organizationId?: string }) {
  const [query, setQuery] = useState(
    organizationId ? `scope=organization&scopeId=${organizationId}` : '',
  )
  const [invalid, setInvalid] = useState(false)
  return (
    <div className="stack">
      <Card>
        <form
          className="bo-fields"
          onSubmit={(event) => {
            event.preventDefault()
            const form = new FormData(event.currentTarget)
            const scopeId = field(form, 'scopeId')
            if (!uuid.test(scopeId)) {
              setInvalid(true)
              return
            }
            setInvalid(false)
            setQuery(new URLSearchParams({ scope: field(form, 'scope'), scopeId }).toString())
          }}
        >
          <Select
            label="گستره گزارش"
            name="scope"
            defaultValue={organizationId ? 'organization' : 'customer'}
          >
            {Object.entries({
              customer: 'مشتری',
              organization: 'سازمان',
              program: 'برنامه',
              agreement: 'قرارداد',
              facility: 'خط اعتباری',
            }).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </Select>
          <Input
            label="شناسه گستره"
            name="scopeId"
            defaultValue={organizationId}
            required
            dir="ltr"
            error={invalid ? 'شناسه معتبر وارد کنید.' : undefined}
          />
          <Button type="submit">نمایش گزارش</Button>
        </form>
      </Card>
      {query && (
        <Resource<Exposure> path={`${base}/exposure?${query}`}>
          {(data) => (
            <Card>
              <ExposureFacts data={data} />
            </Card>
          )}
        </Resource>
      )}
    </div>
  )
}
export function IntegrityCheck() {
  const execute = useMutation({
    mutationFn: (id: string) => {
      if (id && !uuid.test(id)) throw new FormValidation('شناسه خط اعتباری معتبر نیست.')
      return api.post<Integrity>(`${base}/integrity${id ? `?facilityId=${id}` : ''}`)
    },
  })
  return (
    <div className="stack">
      <Card>
        <form
          className="bo-fields"
          onSubmit={(event) => {
            event.preventDefault()
            execute.mutate(field(new FormData(event.currentTarget), 'facilityId'))
          }}
        >
          <Input label="شناسه خط اعتباری (اختیاری)" name="facilityId" dir="ltr" />
          <Button type="submit" disabled={execute.isPending}>
            اجرای کنترل یکپارچگی
          </Button>
        </form>
      </Card>
      {execute.isPending && <Spinner />}
      {execute.isError && <Alert tone="danger">{errorText(execute.error)}</Alert>}
      {execute.data && (
        <Card className="stack">
          <Alert tone={execute.data.valid ? 'success' : 'danger'}>
            {execute.data.valid ? 'ناسازگاری ثبت نشد.' : 'ناسازگاری پیدا شد.'}
          </Alert>
          <Facts
            values={{
              'زمان بررسی': date(execute.data.verifiedAtUtc),
              'تعداد خطوط بررسی‌شده': execute.data.facilitiesChecked.toLocaleString('fa-IR'),
            }}
          />
          {!!execute.data.findings.length && (
            <Results
              caption="یافته‌ها"
              headers={['شناسه اعتبار', 'کد', 'ترتیب']}
              rows={execute.data.findings.map((item) => [
                <bdi>{item.facilityId}</bdi>,
                <bdi>{item.code}</bdi>,
                item.sequenceNumber?.toLocaleString('fa-IR'),
              ])}
            />
          )}
        </Card>
      )}
    </div>
  )
}
