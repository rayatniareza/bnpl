import { Link, useParams } from 'react-router'
import { Alert, Card, Input, Select, Textarea } from '@ry/ui'
import { api, Confirm, date, Facts, Listing, Resource, useStaff } from '../common'
import { base, field, label, money, Open, Results, rial, State, uuid } from './Common'

type History = {
  version: number
  status: string
  atUtc: string
  customerVisibleMessage?: string
  reasonCode?: string
  internalNotes?: string
}
type Application = {
  id: string
  applicationNumber: string
  customerId: string
  productVersionId: string
  applicationType: string
  status: string
  organizationId?: string
  requestedAmountRial: string
  approvedAmountRial?: string
  recommendedAmountRial?: string
  maximumEligibleAmountRial?: string
  submittedAtUtc?: string
  customerVisibleMessage?: string
  version: number
  facilityId?: string
  riskAssessmentId?: string
  assignedOfficerId?: string
  internalNotes?: string
  reasonCode?: string
  reviewHistory: History[]
  productId: string
  product?: { displayName: string }
  membership?: { status: string; linkingStatus: string }
}
const applicationPath = `${base}/applications`
const states = [
  'Draft',
  'Submitted',
  'Assessing',
  'PendingReview',
  'InformationRequested',
  'Approved',
  'Rejected',
  'Activated',
  'Cancelled',
  'Expired',
]

export function Applications({ customerId }: { customerId?: string }) {
  return (
    <Listing<Application>
      path={`${applicationPath}${customerId ? `?customerId=${customerId}` : ''}`}
      caption="درخواست‌های اعتبار"
      search={false}
      filters={
        <>
          <Select name="status" label="وضعیت">
            <option value="">همه وضعیت‌ها</option>
            {states.map((value) => (
              <option key={value} value={value}>
                {label(value)}
              </option>
            ))}
          </Select>
          <Select name="applicationType" label="نوع اعتبار">
            <option value="">همه انواع</option>
            <option value="Individual">شخصی</option>
            <option value="Corporate">سازمانی</option>
          </Select>
        </>
      }
      headers={['درخواست', 'نوع', 'تاریخ ثبت', 'وضعیت', 'مبلغ درخواستی', 'عملیات']}
      row={(item) => [
        <bdi>{item.applicationNumber}</bdi>,
        label(item.applicationType),
        date(item.submittedAtUtc),
        <State value={item.status} />,
        money(item.requestedAmountRial),
        <Open to={`/applications/${item.id}`} />,
      ]}
    />
  )
}

function ApplicationActions({ item }: { item: Application }) {
  const staff = useStaff()
  const path = `${applicationPath}/${item.id}`
  const run = (action: string, body?: object) =>
    api.post(`${path}/${action}`, { version: item.version, ...body })
  const review = staff.can('credit.applications.review')
  const approver = staff.can('credit.applications.approve')
  const pending = item.status === 'PendingReview'
  const assigned = Boolean(item.assignedOfficerId)
  const notes = <Textarea name="internalNotes" label="یادداشت داخلی" maxLength={500} />
  const feedback = (required: boolean) => (
    <>
      <Input
        name="reasonCode"
        label="کد دلیل"
        dir="ltr"
        required
        pattern={'[A-Za-z][A-Za-z_.\\-]*'}
        maxLength={80}
      />
      <Textarea
        name="customerVisibleMessage"
        label="پیام قابل مشاهده مشتری"
        required={required}
        maxLength={1000}
      />
      {notes}
    </>
  )
  const decision = (form: FormData) => ({
    reasonCode: field(form, 'reasonCode'),
    customerVisibleMessage: field(form, 'customerVisibleMessage'),
    internalNotes: field(form, 'internalNotes') || undefined,
  })
  return (
    <div className="row">
      {pending && review && !assigned && (
        <Confirm title="ارجاع به کارشناس" testId="credit-assign" run={() => run('assign')} />
      )}
      {pending && review && item.assignedOfficerId === staff.id && (
        <Confirm
          title="درخواست اصلاح اطلاعات"
          testId="credit-request-information"
          run={(form) => run('request-information', decision(form))}
        >
          {feedback(true)}
        </Confirm>
      )}
      {pending && assigned && approver && (
        <Confirm
          title="تأیید اعتبار"
          testId="credit-approve"
          run={(form) =>
            run('approve', {
              approvedAmountRial: rial(form, 'approvedAmountRial'),
              internalNotes: field(form, 'internalNotes') || undefined,
            })
          }
        >
          <Input
            name="approvedAmountRial"
            label="مبلغ تأیید (ریال)"
            dir="ltr"
            inputMode="numeric"
            required
            defaultValue={item.recommendedAmountRial}
          />
          {notes}
        </Confirm>
      )}
      {pending && staff.can('credit.applications.reject') && (
        <Confirm
          title="رد درخواست"
          testId="credit-reject"
          danger
          run={(form) => run('reject', decision(form))}
        >
          {feedback(false)}
        </Confirm>
      )}
      {item.status === 'Approved' && approver && (
        <Confirm title="فعال‌سازی اعتبار" testId="credit-activate" run={() => run('activate')} />
      )}
    </div>
  )
}

export function ApplicationDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  if (!id || !uuid.test(id)) return <Alert>شناسه درخواست معتبر نیست.</Alert>
  return (
    <Resource<Application> path={`${applicationPath}/${id}`}>
      {(item) => (
        <div className="stack" key={item.id}>
          <Card className="stack">
            <h2>
              بررسی درخواست <bdi>{item.applicationNumber}</bdi>
            </h2>
            <Facts
              values={{
                وضعیت: <State value={item.status} />,
                'نوع اعتبار': label(item.applicationType),
                مشتری: can('customers.read') ? (
                  <Link to={`/customers/${item.customerId}`}>{item.customerId}</Link>
                ) : (
                  item.customerId
                ),
                طرح: item.product?.displayName,
                'نسخه طرح': item.productVersionId,
                سازمان:
                  item.organizationId &&
                  (can('organizations.read') ? (
                    <Resource<{ displayName: string }>
                      path={`/api/v1/admin/organizations/${item.organizationId}`}
                    >
                      {(org) => (
                        <Link to={`/organizations/${item.organizationId}`}>{org.displayName}</Link>
                      )}
                    </Resource>
                  ) : (
                    item.organizationId
                  )),
                'عضویت سازمانی': item.membership && label(item.membership.linkingStatus),
                'تاریخ ثبت': date(item.submittedAtUtc),
                'مبلغ درخواستی': money(item.requestedAmountRial),
                'مبلغ پیشنهادی': money(item.recommendedAmountRial),
                'سقف واجد شرایط': money(item.maximumEligibleAmountRial),
                'مبلغ تأییدشده': money(item.approvedAmountRial),
                کارشناس: item.assignedOfficerId,
                'کد دلیل': item.reasonCode,
                'پیام مشتری': item.customerVisibleMessage,
                'یادداشت داخلی': item.internalNotes,
              }}
            />
            {item.riskAssessmentId && (
              <div data-testid="credit-risk-assessment">
                ارزیابی ریسک:{' '}
                {can('risk.assessments.read') ? (
                  <Link to={`/risk/assessments/${item.riskAssessmentId}`}>
                    <bdi>{item.riskAssessmentId}</bdi>
                  </Link>
                ) : (
                  <bdi>{item.riskAssessmentId}</bdi>
                )}
              </div>
            )}
            {item.facilityId && can('credit.facilities.read') && (
              <Link to={`/credit/${item.facilityId}`}>جزئیات اعتبار فعال‌شده</Link>
            )}
            <ApplicationActions item={item} />
          </Card>
          <Card>
            <Results
              caption="تاریخچه بررسی"
              headers={['نسخه', 'وضعیت', 'زمان', 'پیام مشتری', 'دلیل', 'یادداشت داخلی']}
              rows={item.reviewHistory.map((event) => [
                event.version.toLocaleString('fa-IR'),
                <State value={event.status} />,
                date(event.atUtc),
                event.customerVisibleMessage,
                <bdi>{event.reasonCode}</bdi>,
                event.internalNotes,
              ])}
            />
          </Card>
        </div>
      )}
    </Resource>
  )
}
