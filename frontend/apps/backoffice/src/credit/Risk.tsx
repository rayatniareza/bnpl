import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { Alert, Button, Card, Input, Select } from '@ry/ui'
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

const risk = `${admin}/risk`
const policies = `${risk}/policies`
const assessments = `${risk}/assessments`
const missingOutcomes = {
  RequireInformation: 'درخواست اطلاعات بیشتر',
  RequireReview: 'بررسی کارشناس',
  Ineligible: 'فاقد شرایط',
}
const limitRules = ['ProductLimits', 'EmployeeCeiling', 'AggregateCreditLimit']
type Rule = {
  ruleCode: string
  evaluationOrder: number
  missingOutcome: keyof typeof missingOutcomes
  maximumAmountRial?: string | null
}
type PolicyVersion = Version & { rules: Rule[]; approvedBy?: string }
type Policy = CatalogItem & { versions: PolicyVersion[] }
type Assessment = {
  id: string | null
  creditApplicationId?: string
  productVersionId: string
  riskPolicyVersionId: string
  assessedAt: string
  recommendation: string
  recommendedLimitRial: string
  maximumEligibleLimitRial: string
  requestedAmountRial?: string
  reasonCodes: string[]
  assessmentEnvironment: string
  correlationId?: string
  nonBinding: boolean
  inputSnapshot?: Record<string, boolean | string | null>
  rules: {
    ruleCode: string
    ruleVersion: number
    applicableScope: string
    outcome: string
    evaluationOrder: number
    reasonCode: string
    evidenceReference?: string
  }[]
}

export function RiskPolicies() {
  const { can } = useStaff()
  const navigate = useNavigate()
  return (
    <div className="stack">
      <Alert>
        سیاست‌های این بخش برای ارزیابی آزمایشی‌اند و تصمیم نهایی اعتباری محسوب نمی‌شوند.
      </Alert>
      {import.meta.env.DEV && can('risk.policies.manage') && (
        <div>
          <Confirm
            title="ایجاد سیاست ریسک"
            run={async (form) => {
              const policy = await api.post<Policy>(policies, catalogFields(form))
              navigate(`/risk/policies/${policy.id}`)
            }}
          >
            <CatalogFields />
          </Confirm>
        </div>
      )}
      <Resource<CatalogItem[]> path={policies}>
        {(items) => (
          <Card>
            <Results
              caption="سیاست‌های ریسک"
              headers={['کد', 'نام', 'وضعیت', 'عملیات']}
              rows={items.map((item) => [
                <bdi>{item.code}</bdi>,
                item.displayName,
                <State value={item.status} />,
                <Open to={`/risk/policies/${item.id}`} />,
              ])}
            />
          </Card>
        )}
      </Resource>
    </div>
  )
}

function PolicyDraft({ path, version }: { path: string; version?: PolicyVersion }) {
  return (
    <Confirm
      title={version ? 'ویرایش پیش‌نویس سیاست' : 'ایجاد پیش‌نویس سیاست'}
      run={(form) => {
        const rules = version?.rules.map((rule) => ({
          ruleCode: rule.ruleCode,
          evaluationOrder: integer(form, `order-${rule.ruleCode}`, 0, 1000),
          missingOutcome: field(form, `missing-${rule.ruleCode}`),
          maximumAmountRial: rial(form, `max-${rule.ruleCode}`, true) ?? null,
        }))
        if (rules && new Set(rules.map((rule) => rule.evaluationOrder)).size !== rules.length)
          throw new FormValidation('ترتیب اجرای قواعد نباید تکراری باشد.')
        const body = { ...effectiveFields(form), rules }
        return version ? api.put(`${path}/${version.id}`, body) : api.post(path, body)
      }}
    >
      <EffectiveFields version={version} />
      {version ? (
        <details>
          <summary>تنظیم قواعد</summary>
          {version.rules.map((rule) => (
            <fieldset key={rule.ruleCode} className="bo-fields">
              <legend>
                <bdi>{rule.ruleCode}</bdi>
              </legend>
              <Input
                name={`order-${rule.ruleCode}`}
                label="ترتیب اجرا"
                type="number"
                dir="ltr"
                min={0}
                max={1000}
                defaultValue={rule.evaluationOrder}
                required
              />
              <Select
                name={`missing-${rule.ruleCode}`}
                label="رفتار در نبود داده"
                defaultValue={rule.missingOutcome}
              >
                {Object.entries(missingOutcomes).map(([value, name]) => (
                  <option key={value} value={value}>
                    {name}
                  </option>
                ))}
              </Select>
              {limitRules.includes(rule.ruleCode) && (
                <Input
                  name={`max-${rule.ruleCode}`}
                  label="سقف مبلغ (ریال، اختیاری)"
                  inputMode="numeric"
                  dir="ltr"
                  defaultValue={rule.maximumAmountRial ?? undefined}
                />
              )}
            </fieldset>
          ))}
        </details>
      ) : (
        <p>نسخه با قواعد پیش‌فرض ایجاد می‌شود. می‌توانید پیش از ارسال آن‌ها را تنظیم کنید.</p>
      )}
    </Confirm>
  )
}

export function RiskPolicyDetail() {
  const { id } = useParams()
  const { can } = useStaff()
  if (!id || !uuid.test(id)) return <Alert>شناسه سیاست معتبر نیست.</Alert>
  const path = `${policies}/${id}`
  const versions = `${path}/versions`
  return (
    <Resource<Policy> path={path}>
      {(item) => {
        const editable =
          import.meta.env.DEV && can('risk.policies.manage') && item.status !== 'Retired'
        return (
          <div className="stack">
            <Link to="/risk">بازگشت به سیاست‌های ریسک</Link>
            <Card className="stack">
              <h2>{item.displayName}</h2>
              <p>{item.description}</p>
              <Facts values={{ کد: item.code, وضعیت: <State value={item.status} /> }} />
              <div className="row">
                {editable && <PolicyDraft path={versions} />}
                {import.meta.env.DEV && (
                  <CatalogActions path={path} prefix="risk-policy" item={item} />
                )}
              </div>
            </Card>
            <h2>نسخه‌های سیاست</h2>
            {!item.versions.length && <Alert>هنوز نسخه‌ای برای این سیاست ثبت نشده است.</Alert>}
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
                      آماده‌کننده: version.preparedBy,
                      تأییدکننده: version.approvedBy,
                    }}
                  />
                  <Results
                    caption="قواعد نسخه"
                    headers={['قاعده', 'ترتیب اجرا', 'رفتار در نبود داده', 'سقف مبلغ']}
                    rows={version.rules.map((rule) => [
                      <bdi>{rule.ruleCode}</bdi>,
                      rule.evaluationOrder.toLocaleString('fa-IR'),
                      missingOutcomes[rule.missingOutcome],
                      money(rule.maximumAmountRial),
                    ])}
                  />
                  <div className="row">
                    {editable && version.status === 'Draft' && (
                      <PolicyDraft path={versions} version={version} />
                    )}
                    {import.meta.env.DEV && (
                      <CatalogActions
                        path={`${versions}/${version.id}`}
                        prefix="risk-policy"
                        item={item}
                        version={version}
                      />
                    )}
                  </div>
                </Card>
              ))}
          </div>
        )
      }}
    </Resource>
  )
}

export function RiskAssessments() {
  const [page, setPage] = useState(1)
  const [applicationId, setApplicationId] = useState('')
  const [invalid, setInvalid] = useState(false)
  const size = 20
  const query = new URLSearchParams({
    page: String(page),
    pageSize: String(size),
    ...(applicationId && { applicationId }),
  })
  return (
    <div className="stack">
      <Card>
        <form
          className="bo-fields"
          onSubmit={(event) => {
            event.preventDefault()
            const id = field(new FormData(event.currentTarget), 'applicationId')
            if (id && !uuid.test(id)) {
              setInvalid(true)
              return
            }
            setInvalid(false)
            setApplicationId(id)
            setPage(1)
          }}
        >
          <Input
            name="applicationId"
            label="شناسه درخواست (اختیاری)"
            dir="ltr"
            error={invalid ? 'شناسه معتبر وارد کنید.' : undefined}
          />
          <Button type="submit">اعمال فیلتر</Button>
        </form>
      </Card>
      <Resource<Assessment[]> path={`${assessments}?${query}`}>
        {(items) => (
          <Card className="stack">
            <Results
              caption="ارزیابی‌های ریسک"
              headers={['درخواست', 'زمان', 'پیشنهاد', 'سقف پیشنهادی', 'شواهد']}
              rows={items.map((item) => [
                <bdi>{item.creditApplicationId}</bdi>,
                date(item.assessedAt),
                label(item.recommendation),
                money(item.recommendedLimitRial),
                <Open to={`/risk/assessments/${item.id}`} />,
              ])}
            />
            <div className="between">
              <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
                قبلی
              </Button>
              <span aria-live="polite">صفحه {page.toLocaleString('fa-IR')}</span>
              <Button
                variant="outline"
                disabled={items.length < size || page === 10000}
                onClick={() => setPage(page + 1)}
              >
                بعدی
              </Button>
            </div>
          </Card>
        )}
      </Resource>
    </div>
  )
}

function AssessmentResult({ item }: { item: Assessment }) {
  const { can } = useStaff()
  const application = item.creditApplicationId
  return (
    <>
      <Card className="stack">
        <h2>{item.nonBinding ? 'نتیجه شبیه‌سازی غیرالزام‌آور' : 'نتیجه ارزیابی ریسک'}</h2>
        <Facts
          values={{
            درخواست:
              application &&
              (can('credit.applications.read') ? (
                <Link to={`/applications/${application}`}>{application}</Link>
              ) : (
                application
              )),
            'نسخه طرح': item.productVersionId,
            'نسخه سیاست': item.riskPolicyVersionId,
            زمان: date(item.assessedAt),
            پیشنهاد: label(item.recommendation),
            'مبلغ درخواست': money(item.requestedAmountRial),
            'سقف پیشنهادی': money(item.recommendedLimitRial),
            'حداکثر سقف واجد شرایط': money(item.maximumEligibleLimitRial),
            محیط: item.assessmentEnvironment,
            'شناسه پیگیری': item.correlationId,
            دلایل: item.reasonCodes.length ? (
              <ul>
                {item.reasonCodes.map((code, index) => (
                  <li key={index}>
                    <bdi>{code}</bdi>
                  </li>
                ))}
              </ul>
            ) : (
              '—'
            ),
          }}
        />
      </Card>
      <Card>
        <Results
          caption="خروجی قواعد"
          headers={['قاعده', 'نسخه', 'ترتیب', 'نتیجه', 'دلیل', 'مرجع شواهد']}
          rows={item.rules.map((rule) => [
            <bdi>{rule.ruleCode}</bdi>,
            rule.ruleVersion.toLocaleString('fa-IR'),
            rule.evaluationOrder.toLocaleString('fa-IR'),
            label(rule.outcome),
            <bdi>{rule.reasonCode}</bdi>,
            <bdi>{rule.evidenceReference}</bdi>,
          ])}
        />
      </Card>
      {item.inputSnapshot && (
        <Card className="stack">
          <h2>داده‌های ثبت‌شده هنگام ارزیابی</h2>
          <Facts
            values={Object.fromEntries(
              Object.entries(item.inputSnapshot).map(([name, value]) => [
                name,
                typeof value === 'boolean'
                  ? value
                    ? 'بله'
                    : 'خیر'
                  : typeof value === 'string'
                    ? money(value)
                    : 'نامشخص',
              ]),
            )}
          />
        </Card>
      )}
    </>
  )
}

export function RiskAssessmentDetail() {
  const { id } = useParams()
  if (!id || !uuid.test(id)) return <Alert>شناسه ارزیابی معتبر نیست.</Alert>
  return (
    <Resource<Assessment> path={`${assessments}/${id}`}>
      {(item) => (
        <div className="stack">
          <Link to="/risk/assessments">بازگشت به ارزیابی‌ها</Link>
          <AssessmentResult item={item} />
        </div>
      )}
    </Resource>
  )
}

export function RiskSimulation() {
  const [subject, setSubject] = useState('scenario')
  const simulation = useMutation({
    mutationFn: (form: FormData) =>
      api.post<Assessment>(`${risk}/simulate`, {
        riskPolicyVersionId: identifier(form, 'riskPolicyVersionId'),
        productVersionId: identifier(form, 'productVersionId'),
        requestedAmountRial: rial(form, 'requestedAmountRial'),
        ...(form.has('scenario')
          ? { scenario: field(form, 'scenario') }
          : { customerId: identifier(form, 'customerId') }),
      }),
  })
  return (
    <div className="stack">
      <Alert>این شبیه‌سازی آزمایشی است و نتیجه آن نه ثبت می‌شود و نه اعتبار ایجاد می‌کند.</Alert>
      <Card>
        <form
          className="bo-fields"
          onSubmit={(event) => {
            event.preventDefault()
            simulation.mutate(new FormData(event.currentTarget))
          }}
        >
          <Input label="شناسه نسخه سیاست ریسک" name="riskPolicyVersionId" dir="ltr" required />
          <Input label="شناسه نسخه محصول" name="productVersionId" dir="ltr" required />
          <Input
            label="مبلغ درخواست (ریال)"
            name="requestedAmountRial"
            inputMode="numeric"
            dir="ltr"
            required
          />
          <Select
            label="منبع داده"
            value={subject}
            onChange={(event) => setSubject(event.target.value)}
          >
            <option value="scenario">سناریوی ساختگی</option>
            <option value="customer">مشتری آزمایشی</option>
          </Select>
          {subject === 'scenario' ? (
            <Select label="سناریوی ساختگی" name="scenario">
              <option value="Eligible">واجد شرایط</option>
              <option value="MissingInformation">اطلاعات ناکافی</option>
              <option value="Ineligible">فاقد شرایط</option>
            </Select>
          ) : (
            <Input label="شناسه مشتری آزمایشی" name="customerId" dir="ltr" required />
          )}
          <Button type="submit" disabled={simulation.isPending}>
            {simulation.isPending ? 'در حال ارزیابی…' : 'اجرای شبیه‌سازی'}
          </Button>
        </form>
      </Card>
      {simulation.isError && <Alert tone="danger">{errorText(simulation.error)}</Alert>}
      {simulation.data && <AssessmentResult item={simulation.data} />}
    </div>
  )
}
