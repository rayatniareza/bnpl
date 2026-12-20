import { useState } from 'react'
import { Alert, Button, Card, Dialog, Input, Tabs } from '@ry/ui'
import {
  admin,
  api,
  Confirm,
  date,
  errorText,
  Facts,
  FormValidation,
  Listing,
  Resource,
  useStaff,
} from './common'
import { Sessions } from './Customers'
import {
  Actions,
  ActivityLog,
  ChildListing,
  DetailLink,
  Editor,
  Fields,
  Filters,
  MetricsGrid,
  PrivateBlob,
  Status,
  WithOptions,
  choice,
  field as f,
  fieldValues,
  price,
  text,
  type Field,
  type RecordView,
  type Transition,
} from './Business'

const root = `${admin}/merchants`,
  categories = `${admin}/merchant-categories`
const permission = (action: string) => `merchants.${action}`
const lifecycle = ['Draft', 'PendingReview', 'Active', 'Suspended', 'Rejected', 'Closed']
const transition = (
  action: string,
  label: string,
  right: string,
  from?: string[],
  reason = false,
  prefix = 'merchant',
): Transition => ({
  action,
  label,
  from,
  reason,
  permission: permission(right),
  testId: `${prefix}-${action}`,
})
const merchantActions = [
  transition('submit', 'ارسال برای بررسی', 'update', ['Draft']),
  transition('verify', 'اعتبارسنجی پذیرنده', 'approve', ['PendingReview']),
  transition('activate', 'فعال‌سازی پذیرنده', 'approve', ['PendingReview']),
  transition('reject', 'رد پذیرنده', 'approve', ['PendingReview'], true),
  transition('suspend', 'تعلیق پذیرنده', 'suspend', ['Active'], true),
  transition('reactivate', 'فعال‌سازی مجدد پذیرنده', 'approve', ['Suspended'], true),
]
const profile = (options: [string, string][]): Field[] => [
  f('legalName', 'نام قانونی', true),
  f('displayName', 'نام نمایشی', true),
  choice('merchantType', 'نوع شخصیت', ['Individual', 'LegalEntity']),
  choice('businessChannel', 'کانال فروش', ['Online', 'Physical', 'Hybrid']),
  f('nationalIdentifier', 'شناسه ملی / کد ملی', true),
  f('registrationNumber', 'شماره ثبت'),
  f('economicCode', 'کد اقتصادی'),
  choice('businessCategoryId', 'دسته‌بندی', options),
  f('representativeName', 'نام نماینده', true),
  f('representativeMobile', 'موبایل نماینده', true),
  f('contactMobile', 'موبایل تماس'),
  f('contactPhone', 'تلفن تماس'),
  f('email', 'ایمیل', false, 'email'),
  f('website', 'وب‌سایت', false, 'url'),
  f('province', 'استان', true),
  f('city', 'شهر', true),
  f('postalCode', 'کد پستی'),
  f('address', 'نشانی', true, 'long'),
]
function MerchantEditor({ item }: { item?: RecordView }) {
  const { can } = useStaff()
  const [unmasked, setUnmasked] = useState(false)
  const privateFields = [
    'nationalIdentifier',
    'registrationNumber',
    'economicCode',
    'representativeMobile',
  ]
  return (
    <WithOptions path={categories} name="name">
      {(options) => (
        <>
          {!item || !unmasked ? (
            <Editor
              title={item ? 'ویرایش پذیرنده' : 'ایجاد پذیرنده'}
              testId={item ? 'merchant-edit' : 'merchant-create'}
              path={root}
              item={item}
              fields={profile(options).filter(({ name }) => !item || !privateFields.includes(name))}
              reason={!!item}
            />
          ) : (
            <Resource<RecordView> path={`${root}/${item.id}?sensitive=true`}>
              {(sensitive) => (
                <Editor
                  title="ویرایش اطلاعات حساس"
                  testId="merchant-edit-sensitive"
                  path={root}
                  item={sensitive}
                  fields={profile(options)}
                  reason
                />
              )}
            </Resource>
          )}
          {item && can(permission('read_sensitive')) && (
            <Button variant="ghost" onClick={() => setUnmasked(!unmasked)}>
              {unmasked ? 'بستن دسترسی به اطلاعات حساس' : 'دسترسی به ویرایش اطلاعات حساس'}
            </Button>
          )}
        </>
      )}
    </WithOptions>
  )
}
export function Merchants() {
  const { can } = useStaff()
  return (
    <Listing<RecordView>
      path={root}
      caption="فهرست پذیرندگان"
      filters={
        <Filters
          statuses={lifecycle}
          sorts={[
            ['createdAt', 'تاریخ ثبت'],
            ['displayName', 'نام'],
            ['merchantNumber', 'شماره'],
          ]}
        />
      }
      extra={can(permission('create')) && <MerchantEditor />}
      headers={['شماره پذیرنده', 'نام نمایشی', 'نوع', 'وضعیت', 'ثبت', 'عملیات']}
      row={(m) => [
        <bdi>{text(m.merchantNumber)}</bdi>,
        text(m.displayName),
        <Status value={text(m.merchantType)} />,
        <Status value={m.status} />,
        date(m.createdAt),
        <DetailLink id={m.id} path="merchants" />,
      ]}
    />
  )
}
export function MerchantMetrics() {
  return (
    <MetricsGrid
      path={`${root}/metrics`}
      metrics={[
        ['totalMerchants', 'تعداد پذیرندگان'],
        ['activeMerchants', 'پذیرندگان فعال'],
        ['totalBranches', 'تعداد شعب'],
        ['totalTerminals', 'تعداد ترمینال‌ها'],
      ]}
    />
  )
}
const categoryFields = [
  f('code', 'کد', true),
  f('name', 'نام', true),
  f('description', 'توضیحات'),
  f('sortOrder', 'ترتیب', true, 'integer'),
  f('active', 'فعال', false, 'check'),
]
export function MerchantCategories() {
  return (
    <WithOptions path={categories} name="name">
      {(options) => {
        const fields = [...categoryFields, choice('parentId', 'دسته والد', options, false)]
        return (
          <ChildListing<RecordView>
            path={categories}
            title="دسته‌بندی پذیرندگان"
            headers={['کد', 'نام', 'وضعیت', 'عملیات']}
            label={(i) => `${text(i.code)} ${text(i.name)}`}
            extra={
              <Editor
                title="ایجاد دسته‌بندی"
                testId="merchant-category-create"
                fields={fields}
                values={{ active: true, sortOrder: 0 }}
                path={categories}
              />
            }
            cells={(item) => [
              <bdi>{text(item.code)}</bdi>,
              text(item.name),
              <Status value={item.active ? 'Active' : 'Inactive'} />,
              <Editor
                key={`${item.id}-${item.version}`}
                title="ویرایش دسته‌بندی"
                fields={[
                  ...categoryFields,
                  choice(
                    'parentId',
                    'دسته والد',
                    options.filter(([id]) => id !== item.id),
                    false,
                  ),
                ]}
                path={categories}
                item={item}
              />,
            ]}
          />
        )
      }}
    </WithOptions>
  )
}

const commercial = [
  f('percentageBasisPoints', 'نرخ کارمزد (واحد پایه)', true, 'integer'),
  f('fixedAmountRial', 'کارمزد ثابت', true, 'rial'),
  f('minimumCommissionRial', 'حداقل کارمزد', false, 'rial'),
  f('maximumCommissionRial', 'حداکثر کارمزد', false, 'rial'),
]
const settlement = [
  choice('settlementFrequency', 'تناوب تسویه', [
    'Daily',
    'Weekly',
    'Monthly',
    ['CustomDelay', 'با تأخیر سفارشی'],
  ]),
  f('settlementDelayDays', 'تأخیر تسویه (روز)', false, 'integer'),
  choice(
    'settlementDayOfWeek',
    'روز تسویه',
    [
      ['Saturday', 'شنبه'],
      ['Sunday', 'یکشنبه'],
      ['Monday', 'دوشنبه'],
      ['Tuesday', 'سه‌شنبه'],
      ['Wednesday', 'چهارشنبه'],
      ['Thursday', 'پنجشنبه'],
      ['Friday', 'جمعه'],
    ],
    false,
  ),
  f('settlementDayOfMonth', 'روز ماه', false, 'integer'),
  f('minimumSettlementAmountRial', 'حداقل مبلغ تسویه', true, 'rial'),
  choice(
    'settlementCalendarPolicy',
    'مبنای روز',
    [
      ['CalendarDays', 'تقویمی'],
      ['BusinessDays', 'کاری'],
    ],
    false,
  ),
]
const moneyDefaults = {
  percentageBasisPoints: 0,
  fixedAmountRial: '0',
  minimumSettlementAmountRial: '0',
}
function pick(value: Record<string, unknown>, fields: Field[]) {
  return Object.fromEntries(fields.map(({ name }) => [name, value[name]]))
}
export function CommissionPreview() {
  const [result, setResult] = useState<{
    commissionRial: string
    merchantNetRial: string
    amountRial: string
  }>()
  const [problem, setProblem] = useState('')
  const [busy, setBusy] = useState(false)
  const amount = f('amountRial', 'مبلغ خرید', true, 'rial')
  return (
    <Dialog
      title="پیش‌نمایش کارمزد"
      trigger={
        <Button data-testid="merchant-fee-preview" variant="outline">
          پیش‌نمایش کارمزد
        </Button>
      }
      onOpenChange={() => {
        setResult(undefined)
        setProblem('')
      }}
    >
      <form
        className="stack"
        onChange={() => setResult(undefined)}
        onSubmit={async (event) => {
          event.preventDefault()
          if (busy) return
          setBusy(true)
          setResult(undefined)
          setProblem('')
          try {
            const { amountRial, ...commissionPolicy } = fieldValues(
              [amount, ...commercial],
              new FormData(event.currentTarget),
            )
            setResult(
              await api.post(`${root}/commission-preview`, { amountRial, commissionPolicy }),
            )
          } catch (error) {
            setProblem(errorText(error))
          } finally {
            setBusy(false)
          }
        }}
      >
        <p>این برآورد فقط برای محاسبه است و تراکنش یا تسویه ایجاد نمی‌کند.</p>
        <Fields fields={[amount, ...commercial]} values={moneyDefaults} />
        <Button type="submit" disabled={busy}>
          محاسبه
        </Button>
        {problem && <Alert tone="danger">{problem}</Alert>}
        {result && (
          <div role="status" data-testid="merchant-fee-result">
            <Facts
              values={{
                'مبلغ خرید': price(result.amountRial),
                کارمزد: price(result.commissionRial),
                'خالص پذیرنده': price(result.merchantNetRial),
              }}
            />
          </div>
        )}
      </form>
    </Dialog>
  )
}

type Section = 'branches' | 'terminals' | 'contracts' | 'bank-accounts' | 'documents' | 'users'
const resourceStates = ['Draft', 'Active', 'Suspended']
const reviewStates = ['Pending', 'Approved', 'Rejected']
const documentTypes: [string, string][] = [
  ['BusinessLicense', 'پروانه کسب'],
  ['RegistrationDocument', 'مدرک ثبت'],
  ['RepresentativeIdentityDocument', 'مدرک هویتی نماینده'],
  ['MerchantAgreement', 'قرارداد امضا شده'],
  ['SettlementAccountEvidence', 'مدرک حساب تسویه'],
  ['Logo', 'نشان تجاری'],
]
const roles: [string, string][] = [
  ['MerchantOwner', 'مالک'],
  ['MerchantManager', 'مدیر پذیرنده'],
  ['BranchManager', 'مدیر شعبه'],
  ['Cashier', 'صندوقدار'],
  ['MerchantAccountant', 'حسابدار'],
  ['MerchantViewer', 'مشاهده‌گر'],
]
const sectionInfo: Record<
  Section,
  {
    title: string
    singular: string
    selection: string
    manage: string
    permission?: string
    states: string[]
  }
> = {
  branches: {
    title: 'شعب',
    singular: 'شعبه',
    selection: 'branch',
    manage: 'branches.manage',
    states: resourceStates,
  },
  terminals: {
    title: 'ترمینال‌ها',
    singular: 'ترمینال',
    selection: 'terminal',
    manage: 'terminals.manage',
    states: resourceStates,
  },
  contracts: {
    title: 'قراردادها',
    singular: 'قرارداد پذیرنده',
    selection: 'contract',
    manage: 'contracts.manage',
    states: [
      'Draft',
      'PendingApproval',
      'Approved',
      'Active',
      'Suspended',
      'Expired',
      'Terminated',
    ],
  },
  'bank-accounts': {
    title: 'حساب‌های بانکی',
    singular: 'حساب بانکی',
    selection: 'bank-account',
    manage: 'accounts.manage',
    states: reviewStates,
  },
  documents: {
    title: 'مدارک',
    singular: 'مدرک',
    selection: 'document',
    manage: 'documents.manage',
    permission: 'documents.read',
    states: reviewStates,
  },
  users: {
    title: 'کاربران',
    singular: 'کاربر پذیرنده',
    selection: 'user',
    manage: 'users.manage',
    permission: 'users.manage',
    states: ['Active', 'Suspended'],
  },
}
function documentUpload(path: string) {
  return (
    <Confirm
      title="بارگذاری مدرک"
      testId="merchant-document-create"
      run={(form) => {
        const file = form.get('file')
        if (!(file instanceof File) || !file.size || !/\.(png|jpe?g)$/i.test(file.name))
          throw new FormValidation('یک تصویر PNG یا JPEG معتبر انتخاب کنید.')
        return api.upload(path, form)
      }}
    >
      <Fields fields={[choice('documentType', 'نوع مدرک', documentTypes)]} />
      <Input label="فایل مدرک" type="file" name="file" required accept="image/png,image/jpeg" />
    </Confirm>
  )
}

export function MerchantSection({ id, section }: { id: string; section: Section }) {
  const { can } = useStaff()
  const { title, singular, selection, manage, permission: read, states } = sectionInfo[section]
  const path = `${root}/${id}/${section}`,
    base = `${root}/${id}`,
    prefix = `merchant-${selection}`
  const primary = {
    branches: 'branchName',
    terminals: 'terminalName',
    contracts: 'contractNumber',
    'bank-accounts': 'bankName',
    documents: 'documentType',
    users: 'username',
  }[section]
  const secondary = {
    branches: 'branchCode',
    terminals: 'terminalNumber',
    contracts: 'effectiveFrom',
    'bank-accounts': 'iban',
    documents: 'uploadedAt',
    users: 'role',
  }[section]
  const statusKey =
    section === 'bank-accounts'
      ? 'verificationStatus'
      : section === 'documents'
        ? 'reviewStatus'
        : 'status'
  const display = (item: RecordView) =>
    section === 'documents'
      ? (documentTypes.find(([value]) => value === item.documentType)?.[1] ??
        text(item.documentType))
      : text(item[primary])
  const t = (action: string, label: string, right = manage, from?: string[], reason = false) =>
    transition(action, label, right, from, reason, prefix)
  const transitions =
    section === 'branches' || section === 'terminals'
      ? [
          t('activate', 'فعال‌سازی', manage, ['Draft', 'Suspended']),
          t('suspend', 'تعلیق', manage, ['Active'], true),
        ]
      : section === 'contracts'
        ? [
            t('submit', 'ارسال قرارداد', manage, ['Draft']),
            t('approve', 'تأیید قرارداد', manage, ['PendingApproval']),
            t('activate', 'فعال‌سازی قرارداد', manage, ['Approved', 'Suspended']),
            t('suspend', 'تعلیق قرارداد', manage, ['Active'], true),
            t('expire', 'انقضای قرارداد', manage, ['Active']),
            t('terminate', 'خاتمه قرارداد', manage, ['Approved', 'Active', 'Suspended'], true),
          ]
        : section === 'bank-accounts'
          ? [
              t('approve', 'تأیید حساب', 'accounts.approve', ['Pending']),
              t('reject', 'رد حساب', 'accounts.approve', ['Pending'], true),
              t('make-primary', 'انتخاب حساب اصلی', 'accounts.approve', ['Approved']),
            ]
          : section === 'documents'
            ? [
                t('approve', 'تأیید مدرک', 'documents.review', ['Pending']),
                t('reject', 'رد مدرک', 'documents.review', ['Pending'], true),
              ]
            : [
                t('suspend', 'تعلیق کاربر', manage, ['Active'], true),
                t('activate', 'فعال‌سازی کاربر', manage, ['Suspended']),
                t('revoke-sessions', 'قطع نشست‌ها'),
              ]
  if (read && !can(permission(read))) return <Alert>اجازه مشاهده این بخش را ندارید.</Alert>
  const editor = (item?: RecordView, replace = false) => {
    const edit = Boolean(item) && !replace
    const title = `${replace ? 'جایگزینی' : edit ? 'ویرایش' : 'ایجاد'} ${singular}`
    const form = (
      fields: Field[],
      encode?: (values: Record<string, unknown>) => Record<string, unknown>,
      values?: Record<string, unknown>,
    ) => (
      <Editor
        title={title}
        testId={`${prefix}-${replace ? 'replace' : edit ? 'edit' : 'create'}`}
        path={replace ? `${path}/${item?.id}/replace` : path}
        item={edit ? item : undefined}
        fields={fields}
        encode={replace ? (raw) => ({ ...encode?.(raw), version: item?.version }) : encode}
        values={values}
      />
    )
    if (section === 'documents') return documentUpload(path)
    if (section === 'branches')
      return form([
        f('branchCode', 'کد شعبه', true),
        f('branchName', 'نام شعبه', true),
        choice('branchType', 'نوع شعبه', ['Physical', 'Online']),
        f('managerName', 'مدیر شعبه'),
        f('mobile', 'موبایل'),
        f('phone', 'تلفن'),
        f('province', 'استان'),
        f('city', 'شهر'),
        f('address', 'نشانی', false, 'long'),
        f('postalCode', 'کد پستی'),
        f('isMainBranch', 'شعبه اصلی', false, 'check'),
      ])
    if (section === 'bank-accounts')
      return form([
        f('accountHolderName', 'دارنده حساب', true),
        f('bankName', 'نام بانک', true),
        f('iban', 'شماره شبا', true),
        f('accountNumber', 'شماره حساب'),
        f('isPrimary', 'درخواست حساب اصلی', false, 'check'),
      ])
    if (section === 'users')
      return (
        <WithOptions path={`${base}/branches`} name="branchName">
          {(options) =>
            form([
              ...(edit
                ? []
                : [
                    f('username', 'نام کاربری'),
                    f('displayName', 'نام نمایشی'),
                    f('password', 'رمز عبور موقت', false, 'password'),
                    f('identityId', 'شناسه کاربر موجود'),
                  ]),
              choice('role', 'نقش', roles),
              choice('branchId', 'شعبه', options, false),
            ])
          }
        </WithOptions>
      )
    if (section === 'terminals')
      return (
        <WithOptions path={`${base}/branches`} name="branchName">
          {(options) =>
            form(
              [
                choice('branchId', 'شعبه', options),
                f('terminalName', 'نام ترمینال', true),
                choice('terminalType', 'نوع ترمینال', [
                  ['OnlineGateway', 'درگاه آنلاین'],
                  ['PhysicalPOS', 'پایانه فروش'],
                  ['QR', 'کد QR'],
                  ['PaymentLink', 'پیوند پرداخت'],
                  ['API', 'رابط API'],
                ]),
                f('allowedOrigins', 'مبدأهای مجاز (هر خط یک نشانی)', false, 'long'),
              ],
              (raw) => ({
                ...raw,
                allowedOrigins: text(raw.allowedOrigins)
                  .split(/[\n,]+/)
                  .map((part) => part.trim())
                  .filter(Boolean),
              }),
              item && {
                ...item,
                allowedOrigins: Array.isArray(item.allowedOrigins)
                  ? item.allowedOrigins.join('\n')
                  : '',
              },
            )
          }
        </WithOptions>
      )
    return (
      <Resource<RecordView[]> path={`${base}/documents`}>
        {(docs) => (
          <Resource<RecordView[]> path={`${base}/bank-accounts`}>
            {(accounts) => {
              const contract = [
                f('effectiveFrom', 'تاریخ شروع', true, 'date'),
                f('effectiveTo', 'تاریخ پایان', false, 'date'),
                choice(
                  'signedDocumentId',
                  'مدرک قرارداد امضا شده',
                  docs
                    .filter(
                      (d) =>
                        d.documentType === 'MerchantAgreement' && d.reviewStatus === 'Approved',
                    )
                    .map((d) => [d.id, `قرارداد امضا شده · ${date(text(d.uploadedAt))}`]),
                ),
              ]
              const policies = [
                ...settlement,
                choice(
                  'settlementAccountId',
                  'حساب تسویه',
                  accounts
                    .filter((a) => a.verificationStatus === 'Approved')
                    .map((a) => [a.id, `${text(a.bankName)} · ${text(a.iban)}`]),
                  false,
                ),
              ]
              return form(
                [...contract, ...commercial, ...policies],
                (raw) => ({
                  ...pick(raw, contract),
                  commissionPolicy: pick(raw, commercial),
                  settlementPolicy: pick(raw, policies),
                }),
                {
                  ...moneyDefaults,
                  ...item,
                  ...(item?.commissionPolicy as object),
                  ...(item?.settlementPolicy as object),
                },
              )
            }}
          </Resource>
        )}
      </Resource>
    )
  }
  return (
    <ChildListing<RecordView>
      path={path}
      title={title}
      statuses={states}
      status={(item) => text(item[statusKey])}
      headers={[singular, 'شناسه / اطلاعات', 'وضعیت', 'عملیات']}
      label={(item) => `${display(item)} ${text(item[secondary])}`}
      extra={
        <div className="bo-actions">
          {can(permission(manage)) && editor()}
          {section === 'contracts' && can(permission(manage)) && <CommissionPreview />}
        </div>
      }
      cells={(item) => [
        <bdi>{display(item)}</bdi>,
        <bdi>
          {section === 'contracts' || section === 'documents'
            ? date(text(item[secondary]))
            : section === 'users'
              ? roles.find(([key]) => key === item.role)?.[1]
              : text(item[secondary])}
          {section === 'bank-accounts' && item.isPrimary ? ' · اصلی' : ''}
        </bdi>,
        <Status value={text(item[statusKey])} />,
        <div key={`${item.id}-${item.version}-${text(item[statusKey])}`} className="bo-actions">
          {section === 'documents' && (
            <PrivateBlob path={`${path}/${item.id}`} label="نمایش مدرک" />
          )}
          {section === 'contracts' && <ContractFacts item={item} />}{' '}
          {section === 'users' && (
            <>
              <Dialog
                title="نشست‌های فعال کاربر پذیرنده"
                trigger={<Button variant="outline">نشست‌ها</Button>}
              >
                <Sessions path={`${path}/${item.id}`} />
              </Dialog>
              <Confirm
                title="تنظیم رمز موقت جدید"
                reason
                run={(data) =>
                  api.post(`${path}/${item.id}/reset-password`, {
                    password: data.get('password'),
                    reason: data.get('reason'),
                    version: item.version,
                  })
                }
              >
                <Fields fields={[f('password', 'رمز عبور موقت', true, 'password')]} />
              </Confirm>
            </>
          )}
          {can(permission(manage)) &&
            ['branches', 'terminals', 'users'].includes(section) &&
            editor(item)}
          {section === 'contracts' &&
            can(permission(manage)) &&
            (item.status === 'Draft'
              ? editor(item)
              : ['Approved', 'Active', 'Suspended'].includes(item.status ?? '') &&
                editor(item, true))}
          <Actions
            item={{
              ...item,
              status: text(item[statusKey]),
              version: section === 'documents' ? Number(item.reviewVersion) : item.version,
            }}
            path={`${path}/${item.id}`}
            transitions={transitions}
          />
        </div>,
      ]}
    />
  )
}

function ContractFacts({ item }: { item: RecordView }) {
  const commission = (item.commissionPolicy ?? {}) as Record<string, unknown>,
    policy = (item.settlementPolicy ?? {}) as Record<string, unknown>
  return (
    <Dialog title="جزئیات قرارداد" trigger={<Button variant="outline">جزئیات قرارداد</Button>}>
      <Facts
        values={{
          'شماره قرارداد': text(item.contractNumber),
          نسخه: text(item.contractVersion),
          شروع: date(text(item.effectiveFrom)),
          پایان: date(text(item.effectiveTo)),
          ...Object.fromEntries(
            [...commercial, ...settlement].map(({ name, label, kind }) => [
              label,
              kind === 'rial' ? (
                price(text(commission[name] ?? policy[name]) || null)
              ) : kind === 'integer' ? (
                text(commission[name] ?? policy[name])
              ) : (
                <Status value={text(policy[name])} />
              ),
            ]),
          ),
        }}
      />
    </Dialog>
  )
}

export function MerchantDetail({ id }: { id: string }) {
  const { can } = useStaff()
  return (
    <Resource<RecordView> path={`${root}/${id}`}>
      {(merchant) => (
        <>
          <Card>
            <h2>{text(merchant.displayName)}</h2>
            <p>
              <bdi>{text(merchant.merchantNumber)}</bdi> · <Status value={merchant.status} />
            </p>
          </Card>
          <Tabs
            label="پرونده پذیرنده"
            items={{
              'نمای کلی': (
                <Card className="stack">
                  <Facts
                    values={{
                      'نام قانونی': text(merchant.legalName),
                      'وضعیت بررسی': <Status value={text(merchant.verificationStatus)} />,
                      'تاریخ ثبت': date(merchant.createdAt),
                    }}
                  />
                  <div className="bo-actions">
                    <Actions
                      item={merchant}
                      path={`${root}/${id}`}
                      transitions={merchantActions.filter(
                        (a) =>
                          a.action !== 'activate' || merchant.verificationStatus === 'Approved',
                      )}
                    />
                  </div>
                </Card>
              ),
              'اطلاعات کسب‌وکار': (
                <Card className="stack">
                  <Facts
                    values={Object.fromEntries(
                      profile([]).map(({ name, label }) => [
                        label,
                        name === 'merchantType' || name === 'businessChannel' ? (
                          <Status value={text(merchant[name])} />
                        ) : (
                          text(merchant[name])
                        ),
                      ]),
                    )}
                  />
                  {can(permission('update')) && (
                    <MerchantEditor key={`${id}-${merchant.version}`} item={merchant} />
                  )}
                </Card>
              ),
              ...Object.fromEntries(
                Object.entries(sectionInfo)
                  .filter(([, entry]) => !entry.permission || can(permission(entry.permission)))
                  .map(([key, { title }]) => [
                    title,
                    <MerchantSection id={id} section={key as Section} />,
                  ]),
              ),
              تاریخچه: <ActivityLog id={id} module="Merchants" />,
            }}
          />
        </>
      )}
    </Resource>
  )
}
