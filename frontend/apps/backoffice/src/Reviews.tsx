import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { Alert, Badge, Button, Card, Checkbox, Input, Select, Spinner, Textarea } from '@ry/ui'
import { admin, api, Confirm, date, errorText, Facts, Listing, Resource, useStaff } from './common'
import { ReviewFollowUps } from './ReviewFollowUps'

export type Identity = {
  customerNumber: string
  firstName: string | null
  lastName: string | null
  nationalId: string | null
  birthDate: string | null
}
export type DocumentInfo = {
  id: string
  documentType: string
  version: number
  reviewStatus: string
  reviewReason: string | null
  uploadedAt: string
  reviewedAt: string | null
}
export type Application = Identity & {
  id: string
  customerId: string
  status: string
  assignedReviewerId: string | null
  hasOpenFollowUp?: boolean
  internalReviewNotes: string | null
  customerVisibleMessage: string | null
  applicationVersion: number
  version: number
  submittedAt: string | null
  reviewedAt: string | null
  decidedAt: string | null
  documents: DocumentInfo[]
  history: Application[]
}
const applications = `${admin}/kyc/applications`
export const kycStates = {
  NotStarted: 'شروع نشده',
  Draft: 'پیش‌نویس',
  Submitted: 'در انتظار بررسی',
  UnderReview: 'در حال بررسی',
  Approved: 'تأیید آزمایشی',
  Rejected: 'رد شده',
  ChangesRequested: 'نیازمند اصلاح',
}
const labels: Record<string, string> = {
  ...kycStates,
  PendingOnboarding: 'در انتظار تکمیل',
  Active: 'فعال',
  Suspended: 'تعلیق شده',
  Pending: 'در انتظار بررسی',
  ReplacementRequested: 'نیازمند جایگزینی',
}
export function Status({ value }: { value: string }) {
  return (
    <Badge
      tone={
        ['Approved', 'Active'].includes(value)
          ? 'success'
          : ['Suspended', 'Rejected'].includes(value)
            ? 'danger'
            : 'warning'
      }
    >
      {labels[value] ?? value}
    </Badge>
  )
}
export const name = (person: Pick<Identity, 'firstName' | 'lastName'>) =>
  [person.firstName, person.lastName].filter(Boolean).join(' ') || '—'
export function Personal({ person }: { person: Identity }) {
  return (
    <Facts
      values={{
        'شماره مشتری': person.customerNumber,
        'نام و نام خانوادگی': name(person),
        'کد ملی': person.nationalId,
        'تاریخ تولد': date(person.birthDate),
      }}
    />
  )
}
export function Sensitive({ path }: { path: string }) {
  const { can } = useStaff()
  const [open, setOpen] = useState(false)
  if (!can('customers.read_sensitive')) return null
  return (
    <>
      <Button variant="outline" onClick={() => setOpen(!open)}>
        {open ? 'پنهان کردن اطلاعات' : 'مشاهده اطلاعات حساس'}
      </Button>
      {open && (
        <Resource<
          Identity & {
            mobile?: string
            email?: string
            province?: string
            city?: string
            postalCode?: string
            address?: string
          }
        >
          path={`${path}?sensitive=true`}
        >
          {(person) => (
            <Facts
              values={{
                'کد ملی': person.nationalId,
                'تاریخ تولد': date(person.birthDate),
                ...(person.mobile
                  ? {
                      موبایل: person.mobile,
                      ایمیل: person.email,
                      استان: person.province,
                      شهر: person.city,
                      'کد پستی': person.postalCode,
                      نشانی: person.address,
                    }
                  : {}),
              }}
            />
          )}
        </Resource>
      )}
    </>
  )
}
export function DateRange() {
  return (
    <>
      <Input name="from" label="از تاریخ (میلادی)" type="date" />
      <Input name="to" label="تا تاریخ (میلادی)" type="date" />
    </>
  )
}
export function Filters({ kyc = false }: { kyc?: boolean }) {
  return (
    <>
      <Select name="kycStatus" label="وضعیت احراز هویت">
        <option value="">همه</option>
        {Object.entries(kycStates)
          .filter(([key]) => !kyc || !['NotStarted', 'Draft'].includes(key))
          .map(([key, title]) => (
            <option key={key} value={key}>
              {title}
            </option>
          ))}
      </Select>
      <DateRange />
      <Select label="مرتب‌سازی" name="sort">
        {kyc ? (
          <option value="submittedAt">تاریخ ارسال</option>
        ) : (
          <>
            <option value="createdAt">تاریخ عضویت</option>
            <option value="customerNumber">شماره مشتری</option>
          </>
        )}
        <option value="status">وضعیت</option>
      </Select>
      <Select label="ترتیب" name="direction">
        <option value="desc">نزولی</option>
        <option value="asc">صعودی</option>
      </Select>
    </>
  )
}
export function Queue() {
  const { id } = useStaff()
  return (
    <Listing<Application>
      path={applications}
      caption="صف بررسی احراز هویت"
      search="شماره مشتری"
      filters={
        <>
          <Filters kyc />
          <Checkbox name="assignedReviewerId" value={id} label="واگذارشده به من" />
        </>
      }
      headers={[
        'شماره مشتری',
        'نام و نام خانوادگی',
        'وضعیت',
        'تاریخ ارسال',
        'بررسی‌کننده',
        'عملیات',
      ]}
      row={(a) => [
        a.customerNumber,
        name(a),
        <div className="row">
          <Status value={a.status} />
          {a.hasOpenFollowUp && <Badge tone="warning">پیگیری باز</Badge>}
        </div>,
        date(a.submittedAt),
        a.assignedReviewerId === id ? 'من' : a.assignedReviewerId ? 'واگذارشده' : 'بدون مسئول',
        <Button asChild variant="outline">
          <Link to={`/kyc/${a.id}`}>جزئیات</Link>
        </Button>,
      ]}
    />
  )
}
function Preview({ path, title }: { path: string; title: string }) {
  const [url, setUrl] = useState('')
  const [failure, setFailure] = useState('')
  useEffect(() => {
    const request = new AbortController()
    let objectUrl = ''
    api
      .blob(path, request.signal)
      .then((blob) => {
        if (!request.signal.aborted) {
          objectUrl = URL.createObjectURL(blob)
          setUrl(objectUrl)
        }
      })
      .catch((e) => {
        if (!request.signal.aborted) setFailure(errorText(e))
      })
    return () => {
      request.abort()
      if (objectUrl) URL.revokeObjectURL(objectUrl)
    }
  }, [path])
  if (failure) return <Alert tone="danger">{failure}</Alert>
  return url ? <img className="bo-document" src={url} alt={title} /> : <Spinner />
}
function DocumentCard({ doc, review }: { doc: DocumentInfo; review: boolean }) {
  const [preview, setPreview] = useState(false)
  const title = doc.documentType === 'NationalCardFront' ? 'روی کارت ملی' : 'پشت کارت ملی'
  const path = `${admin}/documents/${doc.id}`
  return (
    <section className="stack" data-testid={`doc-${doc.documentType}`}>
      <div className="between">
        <h3>
          {title} · نسخه {doc.version.toLocaleString('fa-IR')}
        </h3>
        <Status value={doc.reviewStatus} />
      </div>
      <Facts
        values={{
          بارگذاری: date(doc.uploadedAt),
          بررسی: date(doc.reviewedAt),
          دلیل: doc.reviewReason,
        }}
      />
      <Button variant="outline" onClick={() => setPreview(!preview)}>
        {preview ? 'بستن تصویر' : 'نمایش مدرک'}
      </Button>
      {preview && <Preview path={path} title={title} />}
      {review && (
        <div className="bo-actions">
          {Object.entries({
            approve: 'تأیید مدرک',
            reject: 'رد مدرک',
            'request-replacement': 'درخواست جایگزینی',
          }).map(([action, label]) => (
            <Confirm
              key={action}
              title={label}
              danger={action === 'reject'}
              reason={action !== 'approve'}
              run={(form) =>
                api.post(`${path}/${action}`, { reason: form.get('reason'), version: doc.version })
              }
            >
              {title}
            </Confirm>
          ))}
        </div>
      )}
    </section>
  )
}
export function Documents({ items, review = false }: { items: DocumentInfo[]; review?: boolean }) {
  const { can } = useStaff()
  if (!can('customers.documents.read')) return null
  return (
    <Card className="stack">
      <h2>مدارک</h2>
      {items?.length
        ? items.map((doc) => (
            <DocumentCard
              key={`${doc.id}-${doc.version}`}
              doc={doc}
              review={review && doc.reviewStatus === 'Pending' && can('customers.documents.review')}
            />
          ))
        : 'مدرکی ثبت نشده است.'}
    </Card>
  )
}
export function History({ items }: { items: Application[] }) {
  return (
    <Card className="stack">
      <h2>سوابق احراز هویت</h2>
      {items?.length
        ? items.map((a) => (
            <div key={a.id} className="stack">
              <div className="between">
                <h3>نسخه {a.applicationVersion.toLocaleString('fa-IR')}</h3>
                <Status value={a.status} />
              </div>
              <Facts
                values={{ 'زمان تصمیم': date(a.decidedAt), 'پیام مشتری': a.customerVisibleMessage }}
              />
              <Button asChild variant="outline">
                <Link to={`/kyc/${a.id}`}>مشاهده درخواست احراز هویت</Link>
              </Button>
            </div>
          ))
        : 'درخواستی ثبت نشده است.'}
    </Card>
  )
}
export function Decisions({ application: a }: { application: Application }) {
  const { id, can } = useStaff()
  const path = `${applications}/${a.id}`
  if (!['Submitted', 'UnderReview'].includes(a.status)) return null
  if (!a.assignedReviewerId)
    return can('customers.kyc.review') ? (
      <Confirm title="شروع بررسی" run={() => api.post(`${path}/assign`, { version: a.version })} />
    ) : null
  if (a.assignedReviewerId !== id) return <Alert>بررسی به کاربر دیگری واگذار شده است.</Alert>
  const ready = a.documents?.length >= 2 && a.documents.every((d) => d.reviewStatus === 'Approved')
  return (
    <div className="stack">
      {!ready && can('customers.kyc.approve') && <Alert>ابتدا هر دو مدرک را تأیید کنید.</Alert>}
      <div className="bo-actions">
        {Object.entries({
          approve: 'تأیید درخواست',
          reject: 'رد درخواست',
          'request-changes': 'درخواست اصلاح اطلاعات',
        }).map(
          ([action, label]) =>
            can(`customers.kyc.${action.replace('-', '_')}`) && (
              <Confirm
                key={action}
                title={label}
                danger={action === 'reject'}
                disabled={action === 'approve' && !ready}
                reason={action !== 'approve'}
                run={(form) =>
                  api.post(`${path}/${action}`, {
                    reason: form.get('reason'),
                    internalReviewNotes: form.get('internalReviewNotes'),
                    version: a.version,
                  })
                }
              >
                <p>
                  مشتری {a.customerNumber} · نسخه {a.applicationVersion.toLocaleString('fa-IR')}
                </p>
                <Textarea
                  name="internalReviewNotes"
                  label="یادداشت داخلی (فقط برای همکاران)"
                  maxLength={500}
                />
                {action !== 'approve' && <Alert>دلیل برای مشتری نمایش داده می‌شود.</Alert>}
              </Confirm>
            ),
        )}
      </div>
    </div>
  )
}
export function Review({ id }: { id: string }) {
  const staff = useStaff()
  const path = `${applications}/${id}`
  return (
    <Resource<Application> path={path}>
      {(a) => (
        <>
          <Alert>بررسی دستی در محیط آزمایشی است و به معنای استعلام رسمی نیست.</Alert>
          <Card className="stack">
            <div className="between">
              <h2>اطلاعات ارسالی · نسخه {a.applicationVersion.toLocaleString('fa-IR')}</h2>
              <Status value={a.status} />
            </div>
            <Personal person={a} />
            <Sensitive path={path} />
            <Facts
              values={{
                'زمان ارسال': date(a.submittedAt),
                بررسی‌کننده: a.assignedReviewerId,
                'شروع بررسی': date(a.reviewedAt),
                'زمان تصمیم': date(a.decidedAt),
                'یادداشت داخلی': a.internalReviewNotes,
                'پیام مشتری': a.customerVisibleMessage,
              }}
            />
            {staff.can('customers.read') && (
              <Link to={`/customers/${a.customerId}`}>مشاهده پرونده مشتری</Link>
            )}
          </Card>
          <ReviewFollowUps applicationPath={path} assignedReviewerId={a.assignedReviewerId} />
          <Documents
            items={a.documents}
            review={a.status === 'UnderReview' && a.assignedReviewerId === staff.id}
          />
          <Decisions key={a.version} application={a} />
          <History items={a.history} />
        </>
      )}
    </Resource>
  )
}
