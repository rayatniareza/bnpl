import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { Alert, Button, Card, Checkbox, Input, Select } from '@ry/ui'
import { useMutation } from '@tanstack/react-query'
import {
  admin,
  api,
  Confirm,
  date,
  errorText,
  Facts,
  FormValidation,
  Resource,
  useStaff,
} from '../common'
import {
  CatalogActions,
  CatalogFields,
  catalogFields,
  EffectiveFields,
  effectiveFields,
  field,
  identifier,
  integer,
  label,
  money,
  Open,
  Results,
  rial,
  State,
  uuid,
  type CatalogItem,
  type Version,
} from './Common'

const products = `${admin}/products`
const productTypes = ['PayInFour', 'PayInTwo', 'PayLater', 'CustomInstallment']
const segments = ['Individual', 'Corporate', 'Both']
const amounts = {
  minimumCreditLimitRial: 'حداقل سقف اعتبار',
  maximumCreditLimitRial: 'حداکثر سقف اعتبار',
  minimumPurchaseAmountRial: 'حداقل مبلغ خرید',
  maximumPurchaseAmountRial: 'حداکثر مبلغ خرید',
}
const flags = {
  isRevolving: 'اعتبار گردشی',
  allowsPartialCreditUsage: 'مصرف بخشی از اعتبار',
  allowsCombinedPayment: 'پرداخت ترکیبی',
  requiresVerifiedKyc: 'نیازمند احراز هویت',
  requiresOrganizationMembership: 'نیازمند عضویت سازمانی',
  requiresManualApproval: 'نیازمند تأیید کارشناس',
}
const restrictions = {
  allowedOrganizationProgramIds: 'برنامه‌های سازمانی مجاز',
  allowedMerchantIds: 'پذیرندگان مجاز',
  excludedMerchantIds: 'پذیرندگان مستثنا',
  allowedMerchantCategoryIds: 'دسته‌های پذیرنده مجاز',
  excludedMerchantCategoryIds: 'دسته‌های پذیرنده مستثنا',
}
type ProductVersion = Version &
  Record<keyof typeof amounts, string> &
  Record<keyof typeof flags, boolean> & {
    riskPolicyVersionId: string
    installmentCount: number
    initialPaymentBasisPoints: number
    repaymentFrequency: string
    firstPaymentTiming: string
    gracePeriodDays: number
    creditValidityDays: number
    restrictions: Record<keyof typeof restrictions, string[]>
  }
type Product = CatalogItem & {
  productType: string
  segment: string
  concurrencyVersion: number
  versions: ProductVersion[]
}
type Preview = {
  initialPaymentRial: string
  financedPrincipalRial: string
  futureInstallmentsRial: string[]
}

function Options({ values }: { values: string[] }) {
  return values.map((value) => (
    <option key={value} value={value}>
      {label(value)}
    </option>
  ))
}

export function Products() {
  const { can } = useStaff()
  const navigate = useNavigate()
  return (
    <div className="stack">
      <Alert>طرح‌های این بخش آزمایشی‌اند و قرارداد تأمین مالی ایجاد نمی‌کنند.</Alert>
      {can('products.manage') && (
        <div>
          <Confirm
            title="ایجاد محصول اعتباری"
            run={async (form) => {
              const item = await api.post<Product>(products, {
                ...catalogFields(form),
                productType: field(form, 'productType'),
                segment: field(form, 'segment'),
              })
              navigate(`/products/${item.id}`)
            }}
          >
            <CatalogFields />
            <Select name="productType" label="نوع محصول">
              <Options values={productTypes} />
            </Select>
            <Select name="segment" label="گروه مشتری">
              <Options values={segments} />
            </Select>
          </Confirm>
        </div>
      )}
      <Resource<Product[]> path={products}>
        {(items) => (
          <Card>
            <Results
              caption="محصولات اعتباری"
              headers={['کد', 'نام', 'نوع', 'گروه', 'وضعیت', 'عملیات']}
              rows={items.map((item) => [
                <bdi>{item.code}</bdi>,
                item.displayName,
                label(item.productType),
                label(item.segment),
                <State value={item.status} />,
                <Open to={`/products/${item.id}`} />,
              ])}
            />
          </Card>
        )}
      </Resource>
    </div>
  )
}

function productTerms(form: FormData, product: Product) {
  const minimumCreditLimitRial = rial(form, 'minimumCreditLimitRial')!
  const maximumCreditLimitRial = rial(form, 'maximumCreditLimitRial')!
  const minimumPurchaseAmountRial = rial(form, 'minimumPurchaseAmountRial')!
  const maximumPurchaseAmountRial = rial(form, 'maximumPurchaseAmountRial')!
  if (
    BigInt(minimumCreditLimitRial) > BigInt(maximumCreditLimitRial) ||
    BigInt(minimumPurchaseAmountRial) > BigInt(maximumPurchaseAmountRial)
  ) {
    throw new FormValidation('حداکثر مبلغ نباید کمتر از حداقل باشد.')
  }
  const installmentCount = integer(form, 'installmentCount', 1, 36)
  const initialPaymentBasisPoints = integer(
    form,
    'initialPaymentBasisPoints',
    0,
    installmentCount === 1 ? 0 : 9999,
  )
  return {
    ...effectiveFields(form),
    minimumCreditLimitRial,
    maximumCreditLimitRial,
    minimumPurchaseAmountRial,
    maximumPurchaseAmountRial,
    installmentCount,
    initialPaymentBasisPoints,
    repaymentFrequency: field(form, 'repaymentFrequency'),
    firstPaymentTiming: initialPaymentBasisPoints ? 'AtPurchase' : 'NextBillingDate',
    gracePeriodDays: integer(form, 'gracePeriodDays', 0, 365),
    creditValidityDays: integer(form, 'creditValidityDays', 1, 3650),
    ...Object.fromEntries(Object.keys(flags).map((name) => [name, form.has(name)])),
    ...(product.segment === 'Corporate' ? { requiresOrganizationMembership: true } : {}),
    riskPolicyVersionId: identifier(form, 'riskPolicyVersionId'),
    restrictions: Object.fromEntries(
      Object.keys(restrictions).map((name) => {
        const ids = field(form, name)
          .toLowerCase()
          .split(/[\s,،]+/)
          .filter(Boolean)
        if (
          ids.length > 200 ||
          ids.some((id) => !uuid.test(id) || id === '00000000-0000-0000-0000-000000000000') ||
          new Set(ids).size !== ids.length
        ) {
          throw new FormValidation('در هر محدودیت حداکثر ۲۰۰ شناسه معتبر و بدون تکرار وارد کنید.')
        }
        return [name, ids]
      }),
    ),
  }
}

function ProductDraft({
  product,
  path,
  version,
}: {
  product: Product
  path: string
  version?: ProductVersion
}) {
  const fixedCount = ({ PayInFour: 4, PayInTwo: 2, PayLater: 1 } as Record<string, number>)[
    product.productType
  ]
  return (
    <Confirm
      title={version ? 'ویرایش پیش‌نویس' : 'ایجاد پیش‌نویس نسخه'}
      run={(form) => {
        const body = productTerms(form, product)
        return version ? api.put(`${path}/${version.id}`, body) : api.post(path, body)
      }}
    >
      <EffectiveFields version={version} />
      {Object.entries(amounts).map(([name, title]) => (
        <Input
          key={name}
          name={name}
          label={`${title} (ریال)`}
          defaultValue={version?.[name as keyof typeof amounts]}
          inputMode="numeric"
          dir="ltr"
          required
        />
      ))}
      <Input
        name="installmentCount"
        label="تعداد اقساط"
        type="number"
        dir="ltr"
        min={1}
        max={36}
        readOnly={fixedCount !== undefined}
        defaultValue={fixedCount ?? version?.installmentCount ?? 4}
        required
      />
      <Input
        name="initialPaymentBasisPoints"
        label="پیش‌پرداخت هنگام خرید (واحد پایه؛ ۲۵۰۰ یعنی ۲۵٪)"
        type="number"
        dir="ltr"
        min={0}
        max={fixedCount === 1 ? 0 : 9999}
        defaultValue={version?.initialPaymentBasisPoints ?? 0}
        required
      />
      <Select
        name="repaymentFrequency"
        label="تناوب بازپرداخت"
        defaultValue={version?.repaymentFrequency}
      >
        <Options values={['Monthly', 'Weekly']} />
      </Select>
      <Input
        name="gracePeriodDays"
        label="مهلت تنفس (روز)"
        type="number"
        dir="ltr"
        min={0}
        max={365}
        defaultValue={version?.gracePeriodDays ?? 0}
        required
      />
      <Input
        name="creditValidityDays"
        label="مدت اعتبار (روز)"
        type="number"
        dir="ltr"
        min={1}
        max={3650}
        defaultValue={version?.creditValidityDays ?? 90}
        required
      />
      <Input
        name="riskPolicyVersionId"
        label="شناسه نسخه تأییدشده سیاست ریسک"
        defaultValue={version?.riskPolicyVersionId}
        dir="ltr"
        required
      />
      {Object.entries(flags).map(([name, title]) => {
        const required =
          name === 'requiresOrganizationMembership' && product.segment === 'Corporate'
        return (
          <Checkbox
            key={name}
            name={name}
            label={title}
            disabled={required}
            defaultChecked={
              required ||
              (version?.[name as keyof typeof flags] ??
                ['requiresVerifiedKyc', 'requiresManualApproval'].includes(name))
            }
          />
        )
      })}
      <details>
        <summary>محدودیت‌ها (شناسه‌ها با ویرگول جدا شوند)</summary>
        <div className="stack">
          {Object.entries(restrictions).map(([name, title]) => (
            <Input
              key={name}
              name={name}
              label={title}
              defaultValue={version?.restrictions?.[name as keyof typeof restrictions]?.join(', ')}
              dir="ltr"
            />
          ))}
        </div>
      </details>
    </Confirm>
  )
}

function SchedulePreview({ path, version }: { path: string; version: ProductVersion }) {
  const [shown, show] = useState(false)
  const preview = useMutation({
    mutationFn: (form: FormData) =>
      api.post<Preview>(`${path}/preview`, {
        versionId: version.id,
        purchaseAmountRial: rial(form, 'purchaseAmountRial'),
      }),
  })
  return (
    <div className="stack">
      <div>
        <Button variant="outline" aria-expanded={shown} onClick={() => show(!shown)}>
          پیش‌نمایش اقساط
        </Button>
      </div>
      {shown && (
        <>
          <p>این برآورد صرفاً نمونه است و برنامه بازپرداخت قراردادی نیست.</p>
          <form
            className="bo-fields"
            onSubmit={(event) => {
              event.preventDefault()
              preview.mutate(new FormData(event.currentTarget))
            }}
          >
            <Input
              name="purchaseAmountRial"
              label="مبلغ خرید (ریال)"
              dir="ltr"
              inputMode="numeric"
              required
              defaultValue={version.minimumPurchaseAmountRial}
            />
            <Button type="submit" disabled={preview.isPending}>
              {preview.isPending ? 'در حال محاسبه…' : 'محاسبه'}
            </Button>
          </form>
          {preview.isError && <Alert tone="danger">{errorText(preview.error)}</Alert>}
          {preview.data && (
            <Facts
              values={{
                پیش‌پرداخت: money(preview.data.initialPaymentRial),
                'اصل تأمین‌شده': money(preview.data.financedPrincipalRial),
                'اقساط بعدی': (
                  <ol>
                    {preview.data.futureInstallmentsRial.map((amount, index) => (
                      <li key={index}>
                        {(index + 1).toLocaleString('fa-IR')}. {money(amount)}
                      </li>
                    ))}
                  </ol>
                ),
              }}
            />
          )}
        </>
      )}
    </div>
  )
}

export function ProductDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  if (!id || !uuid.test(id)) return <Alert>شناسه محصول معتبر نیست.</Alert>
  const path = `${products}/${id}`
  const versions = `${path}/versions`
  return (
    <Resource<Product> path={path}>
      {(item) => {
        const editable = can('products.manage') && !['Retired', 'Expired'].includes(item.status)
        return (
          <div className="stack">
            <Link to="/products">بازگشت به محصولات اعتباری</Link>
            <Card className="stack">
              <h2>{item.displayName}</h2>
              <p>{item.description}</p>
              <Facts
                values={{
                  کد: item.code,
                  'وضعیت محصول': <State value={item.status} />,
                  نوع: label(item.productType),
                  گروه: label(item.segment),
                }}
              />
              <div className="row">
                {editable && <ProductDraft product={item} path={versions} />}
                <CatalogActions
                  path={path}
                  prefix="product"
                  item={item}
                  allowExpiry={item.versions.every(
                    (version) =>
                      version.status !== 'Active' ||
                      (version.effectiveTo && Date.parse(version.effectiveTo) <= Date.now()),
                  )}
                />
              </div>
            </Card>
            <h2>نسخه‌های محصول</h2>
            {!item.versions.length && <Alert>هنوز نسخه‌ای برای این محصول ثبت نشده است.</Alert>}
            {item.versions
              .slice()
              .reverse()
              .map((version) => (
                <Card key={version.id} className="stack">
                  <h3>
                    نسخه {version.versionNumber.toLocaleString('fa-IR')}{' '}
                    <State value={version.status} />
                  </h3>
                  <Facts
                    values={{
                      'شناسه نسخه': version.id,
                      'آغاز اعتبار': date(version.effectiveFrom),
                      'پایان اعتبار': date(version.effectiveTo),
                      'زمان تأیید': date(version.approvedAt),
                      'نسخه سیاست ریسک': version.riskPolicyVersionId,
                      ...Object.fromEntries(
                        Object.entries(amounts).map(([name, title]) => [
                          title,
                          money(version[name as keyof typeof amounts]),
                        ]),
                      ),
                      'تعداد اقساط': version.installmentCount.toLocaleString('fa-IR'),
                      پیش‌پرداخت: (version.initialPaymentBasisPoints / 10000).toLocaleString(
                        'fa-IR',
                        { style: 'percent', maximumFractionDigits: 2 },
                      ),
                      'موعد اولین پرداخت': label(version.firstPaymentTiming),
                      'تناوب بازپرداخت': label(version.repaymentFrequency),
                      'مهلت تنفس (روز)': version.gracePeriodDays.toLocaleString('fa-IR'),
                      'مدت اعتبار (روز)': version.creditValidityDays.toLocaleString('fa-IR'),
                      ...Object.fromEntries(
                        Object.entries(flags).map(([name, title]) => [
                          title,
                          version[name as keyof typeof flags] ? 'بله' : 'خیر',
                        ]),
                      ),
                    }}
                  />
                  <details>
                    <summary>محدودیت‌ها</summary>
                    <Facts
                      values={Object.fromEntries(
                        Object.entries(restrictions).map(([name, title]) => [
                          title,
                          version.restrictions?.[name as keyof typeof restrictions]?.join('، '),
                        ]),
                      )}
                    />
                  </details>
                  <div className="row">
                    {editable && version.status === 'Draft' && (
                      <ProductDraft product={item} path={versions} version={version} />
                    )}
                    <CatalogActions
                      path={`${versions}/${version.id}`}
                      prefix="product"
                      item={item}
                      version={version}
                    />
                  </div>
                  <SchedulePreview key={item.concurrencyVersion} path={path} version={version} />
                </Card>
              ))}
          </div>
        )
      }}
    </Resource>
  )
}
