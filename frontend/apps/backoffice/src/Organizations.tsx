import { Alert, Button, Card, Dialog, Tabs } from '@ry/ui'
import { admin, date, Facts, Listing, Resource, useStaff } from './common'
import {
  Actions,
  ActivityLog,
  ChildListing,
  DetailLink,
  Editor,
  Filters,
  MetricsGrid,
  Status,
  WithOptions,
  choice,
  field as f,
  price,
  text,
  type Field,
  type RecordView,
  type Transition,
} from './Business'
import { OrganizationImports } from './OrganizationImports'

const root = `${admin}/organizations`
const permission = (action: string) => `organizations.${action}`
const states = ['Draft', 'PendingReview', 'Active', 'Suspended', 'Rejected']
const profile = [
  f('legalName', 'نام قانونی', true),
  f('displayName', 'نام نمایشی', true),
  f('nationalIdentifier', 'شناسه ملی', true),
  f('registrationNumber', 'شماره ثبت'),
  f('economicCode', 'کد اقتصادی'),
  f('organizationType', 'نوع سازمان'),
  f('industry', 'صنعت'),
  f('representativeName', 'نام نماینده'),
  f('representativeMobile', 'موبایل نماینده'),
  f('contactPhone', 'تلفن تماس'),
  f('email', 'ایمیل', false, 'email'),
  f('province', 'استان'),
  f('city', 'شهر'),
  f('postalCode', 'کد پستی'),
  f('address', 'نشانی', false, 'long'),
  f('merchantId', 'شناسه پذیرنده مرتبط'),
]
export function Organizations() {
  const { can } = useStaff()
  return (
    <Listing<RecordView>
      path={root}
      caption="فهرست سازمان‌ها"
      filters={
        <Filters
          statuses={states}
          sorts={[
            ['createdAt', 'تاریخ ثبت'],
            ['displayName', 'نام'],
            ['organizationNumber', 'شماره'],
          ]}
        />
      }
      extra={
        can(permission('manage')) && (
          <Editor path={root} fields={profile} testId="organization-create" title="ایجاد سازمان" />
        )
      }
      headers={['شماره سازمان', 'نام سازمان', 'صنعت', 'وضعیت', 'تاریخ ثبت', 'عملیات']}
      row={(item) => [
        <bdi>{text(item.organizationNumber)}</bdi>,
        text(item.displayName),
        text(item.industry),
        <Status value={item.status} />,
        date(text(item.createdAtUtc)),
        <DetailLink id={item.id} path="organizations" />,
      ]}
    />
  )
}
export function OrganizationMetrics() {
  return (
    <MetricsGrid
      path={`${root}/metrics`}
      metrics={[
        ['totalOrganizations', 'تعداد سازمان‌ها'],
        ['activeOrganizations', 'سازمان‌های فعال'],
        ['totalEmployees', 'تعداد کارکنان'],
        ['pendingMembershipReviews', 'عضویت‌های در انتظار بررسی'],
      ]}
    />
  )
}
const dates = [
  f('effectiveFrom', 'تاریخ شروع', true, 'date'),
  f('effectiveTo', 'تاریخ پایان', false, 'date'),
]
const contractFields = [
  ...dates,
  f('maximumEmployees', 'حداکثر کارکنان', true, 'integer'),
  f('aggregateExposureCeilingRial', 'سقف کل تعهدات', true, 'rial'),
  f('defaultEmployeeCeilingRial', 'سقف پیش‌فرض کارمند', true, 'rial'),
  choice('guaranteeType', 'ضمانت', [
    ['None', 'بدون ضمانت'],
    ['OrganizationGuarantee', 'ضمانت سازمان'],
    ['PayrollDeductionAgreement', 'کسر از حقوق'],
    ['IndividualGuarantee', 'ضمانت فردی'],
    ['MixedGuarantee', 'ضمانت ترکیبی'],
  ]),
  choice('repaymentResponsibility', 'مسئول بازپرداخت', [
    ['Employee', 'کارمند'],
    ['Organization', 'سازمان'],
    ['Shared', 'مشترک'],
  ]),
  choice('fundingResponsibility', 'مسئول تأمین مالی', [
    ['Platform', 'سامانه'],
    ['Organization', 'سازمان'],
    ['Shared', 'مشترک'],
  ]),
  f('contractDocumentId', 'شناسه سند قرارداد'),
]
const planFields = [
  f('programCode', 'کد طرح', true),
  f('programName', 'نام طرح', true),
  f('description', 'توضیحات'),
  f('defaultEmployeeCeilingRial', 'سقف پیش‌فرض کارمند', true, 'rial'),
  f('maximumEmployeeCeilingRial', 'حداکثر سقف کارمند', true, 'rial'),
  f('aggregateProgramCeilingRial', 'سقف کل طرح', true, 'rial'),
  ...dates,
  f('eligibilityDescription', 'شرایط احراز', false, 'long'),
]
const employeeFields = [
  f('employeeNumber', 'شماره پرسنلی', true),
  f('firstName', 'نام', true),
  f('lastName', 'نام خانوادگی', true),
  f('mobile', 'موبایل', true),
  f('nationalId', 'کد ملی'),
  f('department', 'واحد'),
  f('position', 'سمت'),
  f('employmentStartDate', 'شروع همکاری', false, 'date'),
  f('employmentEndDate', 'پایان همکاری', false, 'date'),
  f('configuredCeilingRial', 'سقف تنظیم‌شده', false, 'rial'),
]
type Section = 'contracts' | 'programs' | 'employees' | 'membership-conflicts'
const sections: Record<
  Section,
  { title: string; singular: string; prefix: string; right: string; states: string[] }
> = {
  contracts: {
    title: 'قراردادها',
    singular: 'قرارداد سازمانی',
    prefix: 'contract',
    right: 'contracts.manage',
    states: ['Draft', 'Approved', 'Active', 'Expired'],
  },
  programs: {
    title: 'طرح‌های اعتباری',
    singular: 'طرح اعتباری',
    prefix: 'plan',
    right: 'programs.manage',
    states: ['Draft', 'Active', 'Suspended', 'Expired'],
  },
  employees: {
    title: 'کارکنان',
    singular: 'کارمند',
    prefix: 'employee',
    right: 'employees.manage',
    states: ['Invited', 'PendingVerification', 'Active', 'Suspended', 'Terminated'],
  },
  'membership-conflicts': {
    title: 'مغایرت‌های عضویت',
    singular: 'عضویت',
    prefix: 'membership',
    right: 'memberships.review',
    states: ['Invited', 'PendingVerification', 'Active', 'Suspended', 'Terminated'],
  },
}
export function OrganizationSection({ id, section }: { id: string; section: Section }) {
  const { can } = useStaff()
  const { title, singular, prefix, right, states } = sections[section]
  const base = `${root}/${id}`,
    path = `${base}/${section}`
  const manage = can(permission(right))
  const t = (action: string, label: string, from?: string[], reason = false): Transition => ({
    action,
    label,
    from,
    reason,
    permission: permission(right),
    testId: `organization-${prefix}-${action}`,
  })
  const transitions =
    section === 'contracts'
      ? [
          t('approve', 'تأیید قرارداد', ['Draft']),
          t('activate', 'فعال‌سازی قرارداد', ['Approved']),
          t('expire', 'انقضای قرارداد', ['Active']),
        ]
      : section === 'programs'
        ? [
            t('activate', 'فعال‌سازی طرح', ['Draft', 'Suspended']),
            t('suspend', 'تعلیق طرح', ['Active'], true),
            t('expire', 'انقضای طرح', ['Active', 'Suspended']),
          ]
        : section === 'employees'
          ? [
              t('suspend', 'تعلیق عضویت', ['Active', 'Invited', 'PendingVerification'], true),
              t('reactivate', 'فعال‌سازی مجدد عضویت', ['Suspended'], true),
              t(
                'terminate',
                'خاتمه عضویت',
                ['Active', 'Invited', 'PendingVerification', 'Suspended'],
                true,
              ),
            ]
          : [
              t('recheck', 'بررسی دوباره'),
              t('reset', 'بازنشانی اتصال', undefined, true),
              t('dismiss', 'بستن مغایرت', undefined, true),
            ]
  const worker = section === 'employees' || section === 'membership-conflicts'
  if (section === 'membership-conflicts' && !manage)
    return <Alert>اجازه بررسی مغایرت را ندارید.</Alert>
  const editor = (item?: RecordView, revision = false) => {
    const form = (fields: Field[]) => (
      <Editor
        path={revision ? `${path}/${item?.id}/versions` : path}
        item={revision ? undefined : item}
        title={`${revision ? 'ایجاد نسخه جدید' : item ? 'ویرایش' : 'ایجاد'} ${singular}`}
        testId={`organization-${prefix}-${revision ? 'version' : item ? 'edit' : 'create'}`}
        fields={fields}
        values={item}
        encode={revision ? (body) => ({ ...body, version: item?.version }) : undefined}
      />
    )
    if (section === 'contracts') return form(contractFields)
    if (section === 'programs')
      return (
        <WithOptions path={`${base}/contracts?pageSize=100`} name="contractNumber">
          {(options) =>
            form([choice('organizationContractId', 'قرارداد سازمانی', options), ...planFields])
          }
        </WithOptions>
      )
    return (
      <WithOptions path={`${base}/programs?pageSize=100`} name="programName">
        {(options) =>
          form([
            ...employeeFields.map((field) =>
              field.name === 'nationalId' ? { ...field, required: !item } : field,
            ),
            choice('programId', 'طرح اعتباری', options, false),
          ])
        }
      </WithOptions>
    )
  }
  const sorts: [string, string][] = worker
    ? [
        ['createdAt', 'تاریخ ثبت'],
        ['employeeNumber', 'شماره پرسنلی'],
        ['lastName', 'نام خانوادگی'],
      ]
    : section === 'contracts'
      ? [
          ['createdAt', 'تاریخ ثبت'],
          ['contractNumber', 'شماره قرارداد'],
          ['effectiveFrom', 'تاریخ شروع'],
        ]
      : [
          ['createdAt', 'تاریخ ثبت'],
          ['programCode', 'کد طرح'],
          ['programName', 'نام طرح'],
        ]
  return (
    <ChildListing<RecordView>
      paged
      path={path}
      title={title}
      statuses={states}
      sorts={sorts}
      headers={[
        worker ? 'شماره پرسنلی' : section === 'contracts' ? 'شماره قرارداد' : 'کد طرح',
        worker ? 'نام کارمند' : section === 'contracts' ? 'شروع قرارداد' : 'نام طرح',
        'وضعیت',
        worker ? 'اتصال' : 'سقف پیکربندی‌شده',
        'عملیات',
      ]}
      label={(item) => text(item.employeeNumber ?? item.contractNumber ?? item.programName)}
      extra={manage && section !== 'membership-conflicts' && editor()}
      cells={(item) => {
        const entity = {
          ...item,
          status: worker ? text(item.membershipStatus) : item.status,
          version: section === 'contracts' ? Number(item.concurrencyVersion) : item.version,
        }
        return [
          <bdi>{text(item.employeeNumber ?? item.contractNumber ?? item.programCode)}</bdi>,
          worker
            ? `${text(item.firstName)} ${text(item.lastName)}`
            : section === 'contracts'
              ? date(text(item.effectiveFrom))
              : text(item.programName),
          <Status value={entity.status} />,
          worker ? (
            <Status value={text(item.linkingStatus)} />
          ) : (
            price(
              text(item.aggregateExposureCeilingRial ?? item.aggregateProgramCeilingRial) || null,
            )
          ),
          <div className="bo-actions" key={`${item.id}-${entity.version}`}>
            <Dialog
              title={`جزئیات ${singular}`}
              trigger={<Button variant="outline">جزئیات</Button>}
            >
              <Facts
                values={{
                  ...Object.fromEntries(
                    (worker
                      ? employeeFields
                      : section === 'contracts'
                        ? contractFields
                        : planFields
                    ).map(({ name, label, kind }) => [
                      label,
                      kind === 'rial'
                        ? price(text(item[name]) || null)
                        : kind === 'date'
                          ? date(text(item[name]))
                          : text(item[name]),
                    ]),
                  ),
                  ...(worker
                    ? {
                        'مرجع کد ملی': text(item.nationalIdReference),
                        'وضعیت اتصال': <Status value={text(item.linkingStatus)} />,
                      }
                    : {}),
                }}
              />
            </Dialog>
            {manage &&
              (section === 'employees' || item.status === 'Draft') &&
              section !== 'membership-conflicts' &&
              editor(entity)}
            {manage && section === 'contracts' && item.status !== 'Draft' && editor(entity, true)}
            {section === 'employees' && (
              <Dialog
                title="تاریخچه عضویت"
                trigger={<Button variant="outline">تاریخچه عضویت</Button>}
              >
                <ActivityLog
                  id={item.id}
                  module="Organizations"
                  path={`${path}/${item.id}/history`}
                />
              </Dialog>
            )}
            <Actions path={`${path}/${item.id}`} item={entity} transitions={transitions} />
          </div>,
        ]
      }}
    />
  )
}
const organizationActions: Transition[] = [
  { action: 'submit', label: 'ارسال سازمان برای بررسی', from: ['Draft'] },
  { action: 'activate', label: 'فعال‌سازی سازمان', from: ['PendingReview', 'Suspended'] },
  { action: 'suspend', label: 'تعلیق سازمان', from: ['Active'], reason: true },
  { action: 'reject', label: 'رد سازمان', from: ['PendingReview'], reason: true },
].map((action) => ({
  ...action,
  permission: permission('manage'),
  testId: `organization-${action.action}`,
}))
export function OrganizationDetail({ id }: { id: string }) {
  const { can } = useStaff()
  return (
    <Resource<RecordView> path={`${root}/${id}`}>
      {(item) => (
        <>
          <Card>
            <h2>{text(item.displayName)}</h2>
            <p>
              <bdi>{text(item.organizationNumber)}</bdi> · <Status value={item.status} />
            </p>
          </Card>
          <Tabs
            label="پرونده سازمان"
            items={{
              'نمای کلی': (
                <Card className="stack">
                  <Facts
                    values={{
                      'نام قانونی': text(item.legalName),
                      'وضعیت بررسی': <Status value={text(item.verificationStatus)} />,
                      'تاریخ ثبت': date(text(item.createdAtUtc)),
                    }}
                  />
                  <div className="bo-actions">
                    <Actions path={`${root}/${id}`} item={item} transitions={organizationActions} />
                  </div>
                </Card>
              ),
              'اطلاعات سازمان': (
                <Card className="stack">
                  <Facts
                    values={Object.fromEntries(
                      profile.map(({ name, label }) => [label, text(item[name])]),
                    )}
                  />
                  {can(permission('manage')) && (
                    <Editor
                      key={`${id}-${item.version}`}
                      path={root}
                      item={item}
                      fields={profile}
                      testId="organization-edit"
                      title="ویرایش سازمان"
                    />
                  )}
                </Card>
              ),
              قراردادها: <OrganizationSection id={id} section="contracts" />,
              'طرح‌های اعتباری': <OrganizationSection id={id} section="programs" />,
              کارکنان: (
                <>
                  <OrganizationSection id={id} section="employees" />
                  {can(permission('memberships.review')) && (
                    <Dialog
                      title="مغایرت‌های عضویت"
                      trigger={
                        <Button data-testid="organization-membership-review" variant="outline">
                          مغایرت‌های عضویت
                        </Button>
                      }
                    >
                      <OrganizationSection id={id} section="membership-conflicts" />
                    </Dialog>
                  )}
                </>
              ),
              ...(can(permission('employees.import'))
                ? { 'ورود گروهی': <OrganizationImports path={`${root}/${id}/imports`} /> }
                : {}),
              تاریخچه: (
                <ActivityLog id={id} module="Organizations" path={`${root}/${id}/history`} />
              ),
            }}
          />
        </>
      )}
    </Resource>
  )
}
