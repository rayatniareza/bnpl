import { useState } from 'react'
import { Link } from 'react-router'
import { latinDigits, normalizePersian } from '@ry/localization'
import { Button, Card, Checkbox, Drawer, EmptyState, Input, Select, Textarea } from '@ry/ui'
import {
  api,
  Confirm,
  date,
  Facts,
  FormValidation,
  Listing,
  Resource,
  useStaff,
  type Page,
} from '../common'
import { DateField, finance, Picker, Status, statuses, type Account, type Party } from './shared'

const types: Record<string, string> = {
  Asset: 'دارایی',
  Liability: 'بدهی',
  Equity: 'حقوق مالکانه',
  Revenue: 'درآمد',
  Expense: 'هزینه',
}
const policies: Record<string, string> = {
  Prohibited: 'غیرمجاز',
  Required: 'الزامی',
  Optional: 'اختیاری',
}
const parties: Record<string, string> = {
  Internal: 'داخلی',
  Platform: 'سامانه',
  Customer: 'مشتری',
  Merchant: 'پذیرنده',
  Organization: 'سازمان',
  FundingPartner: 'شریک مالی',
  Bank: 'بانک',
}
const options = (values: Record<string, string>) =>
  Object.entries(values).map(([v, t]) => (
    <option key={v} value={v}>
      {t}
    </option>
  ))
const value = (form: FormData, name: string) => String(form.get(name) ?? '').trim()
const accounts = `${finance}/accounts`

function AccountDetail({ item: x }: { item: Account }) {
  const { can } = useStaff()
  return (
    <Drawer title="جزئیات حساب" trigger={<Button variant="ghost">جزئیات</Button>}>
      <Facts
        values={{
          'کد حساب': x.code,
          'نام حساب': x.name,
          'نوع حساب': types[x.accountType],
          ماهیت: x.normalBalance === 'Debit' ? 'بدهکار' : 'بستانکار',
          سطح: x.level.toLocaleString('fa-IR'),
          'ثبت سند': x.isPosting ? 'مجاز' : 'غیرمجاز',
          تفصیلی: policies[x.partyPolicy],
          'نوع تفصیلی': x.partyType && parties[x.partyType],
          وضعیت: <Status value={x.status} />,
          شرح: x.description,
        }}
      />
      <div className="bo-actions">
        {can('finance.reports.read') && (
          <Button asChild>
            <Link to={`/finance/general-ledger?accountId=${x.id}`}>گردش حساب</Link>
          </Button>
        )}
        {can('finance.accounts.manage') && (
          <Confirm
            title="ویرایش حساب"
            reason
            run={(f) =>
              api.put(`${accounts}/${x.id}`, {
                name: value(f, 'name'),
                description: value(f, 'description') || null,
                status: f.get('status'),
                version: x.version,
                reason: value(f, 'reason'),
              })
            }
          >
            <Input label="نام حساب" name="name" defaultValue={x.name} required />
            <Textarea label="شرح" name="description" defaultValue={x.description ?? ''} />
            <Select label="وضعیت" name="status" defaultValue={x.status}>
              {['Active', 'Suspended', 'Inactive'].map((s) => (
                <option key={s} value={s}>
                  {statuses[s]}
                </option>
              ))}
            </Select>
          </Confirm>
        )}
      </div>
    </Drawer>
  )
}

async function loadTree() {
  const items: Account[] = []
  for (let page = 1; ; page++) {
    const data = await api.get<Page<Account>>(`${accounts}?page=${page}&pageSize=100`)
    items.push(...data.items)
    if (!data.items.length || items.length >= data.total) return items
  }
}

export function Accounts() {
  const { can } = useStaff()
  const [term, setTerm] = useState('')
  const [expanded, setExpanded] = useState(true)
  return (
    <>
      <Card className="stack">
        <form
          className="bo-fields"
          onSubmit={(e) => {
            e.preventDefault()
            setTerm(normalizePersian(value(new FormData(e.currentTarget), 'search')))
          }}
        >
          <Input name="search" label="کد یا نام حساب" />
          <Button type="submit">جست‌وجو</Button>
          <Button variant="ghost" onClick={() => setExpanded(!expanded)}>
            {expanded ? 'بستن همه' : 'باز کردن همه'}
          </Button>
          {can('finance.accounts.manage') && (
            <Confirm
              title="ایجاد حساب"
              testId="account-create"
              run={(f) =>
                api.post(accounts, {
                  code: latinDigits(value(f, 'code')),
                  name: value(f, 'name'),
                  accountType: f.get('accountType'),
                  normalBalance: f.get('normalBalance'),
                  isPosting: f.has('isPosting'),
                  parentId: f.get('parentId') || null,
                  description: value(f, 'description') || null,
                  partyPolicy: f.get('partyPolicy'),
                  partyType: f.get('partyType') || null,
                  currency: 'IRR',
                })
              }
            >
              <Input name="code" label="کد حساب" dir="ltr" maxLength={32} required />
              <Input name="name" label="نام حساب" required />
              <Select name="accountType" label="نوع حساب">
                {options(types)}
              </Select>
              <Select name="normalBalance" label="ماهیت">
                <option value="Debit">بدهکار</option>
                <option value="Credit">بستانکار</option>
              </Select>
              <Picker parent />
              <Checkbox name="isPosting" label="امکان ثبت سند" />
              <Select name="partyPolicy" label="سیاست تفصیلی">
                {options(policies)}
              </Select>
              <Select name="partyType" label="نوع تفصیلی">
                <option value="">بدون محدودیت نوع</option>
                {options(parties)}
              </Select>
              <Textarea name="description" label="شرح" />
            </Confirm>
          )}
        </form>
      </Card>
      <Resource<Account[]> path={accounts} load={loadTree}>
        {(items) => {
          const byParent = new Map<string, Account[]>()
          const ids = new Map(items.map((a) => [a.id, a]))
          const visible = new Set<string>()
          for (const item of items) {
            const key = item.parentId ?? ''
            if (!byParent.has(key)) byParent.set(key, [])
            byParent.get(key)!.push(item)
            if (
              normalizePersian(`${item.code} ${item.name}`)
                .toLowerCase()
                .includes(term.toLowerCase())
            ) {
              let current: Account | undefined = item
              while (current && !visible.has(current.id)) {
                visible.add(current.id)
                current = ids.get(current.parentId ?? '')
              }
            }
          }
          function branch(parent: string): React.ReactNode {
            return byParent
              .get(parent)
              ?.filter((a) => visible.has(a.id))
              .map((a) => {
                const label = (
                  <>
                    <bdi>{a.code}</bdi> · {a.name}
                  </>
                )
                const detail = (
                  <div className="bo-actions">
                    <span>{types[a.accountType]}</span>
                    <span>{a.isPosting ? 'قابل ثبت' : 'گروه'}</span>
                    <Status value={a.status} />
                    <AccountDetail item={a} />
                  </div>
                )
                return byParent.has(a.id) ? (
                  <details key={a.id} open={expanded || !!term}>
                    <summary>{label}</summary>
                    {detail}
                    {branch(a.id)}
                  </details>
                ) : (
                  <div key={a.id} className="between">
                    <span>{label}</span>
                    {detail}
                  </div>
                )
              })
          }
          return (
            <Card>
              {visible.size ? (
                <div key={`${expanded}${term}`} className="fin-tree">
                  {branch('')}
                </div>
              ) : (
                <EmptyState title="حسابی پیدا نشد">جست‌وجو را تغییر دهید.</EmptyState>
              )}
            </Card>
          )
        }}
      </Resource>
    </>
  )
}

export function Parties() {
  const { can } = useStaff()
  return (
    <Listing<Party>
      path={`${finance}/parties`}
      caption="حساب‌های تفصیلی"
      headers={['عنوان', 'نوع', 'منبع', 'شناسه مرجع', 'وضعیت', 'گزارش']}
      filters={
        <Select name="partyType" label="نوع تفصیلی">
          <option value="">همه</option>
          {options(parties)}
        </Select>
      }
      extra={
        can('finance.parties.manage') && (
          <Confirm
            title="ایجاد حساب تفصیلی"
            testId="party-create"
            run={(f) =>
              api.post(`${finance}/parties`, {
                partyType: f.get('partyType'),
                externalReferenceId: value(f, 'externalReferenceId'),
                displayReference: value(f, 'displayReference'),
              })
            }
          >
            <Select name="partyType" label="نوع تفصیلی">
              {options(parties)}
            </Select>
            <Input name="externalReferenceId" label="شناسه مرجع" required />
            <Input name="displayReference" label="عنوان نمایشی" required />
          </Confirm>
        )
      }
      row={(p) => [
        p.displayReference,
        parties[p.partyType],
        <bdi>{p.sourceModule}</bdi>,
        <bdi>{p.externalReferenceId}</bdi>,
        <Status value={p.status} />,
        can('finance.reports.read') && (
          <Link className="fin-link" to={`/finance/party-statement?partyId=${p.id}`}>
            گردش حساب
          </Link>
        ),
      ]}
    />
  )
}

type Period = {
  id: string
  code: string
  displayName: string
  startDate: string
  endDateExclusive: string
  status: string
  version: number
}
export function Periods() {
  const { can } = useStaff()
  const path = `${finance}/periods`
  return (
    <Listing<Period>
      path={path}
      caption="دوره‌های مالی"
      headers={['کد', 'نام دوره', 'از تاریخ', 'تا پیش از', 'وضعیت', 'عملیات']}
      extra={
        can('finance.periods.manage') && (
          <Confirm
            title="ایجاد دوره مالی"
            testId="period-create"
            run={(f) => {
              const startDate = value(f, 'startDate'),
                endDateExclusive = value(f, 'endDateExclusive')
              if (startDate >= endDateExclusive)
                throw new FormValidation('پایان دوره باید بعد از شروع باشد.')
              return api.post(path, {
                code: latinDigits(value(f, 'code')),
                displayName: value(f, 'displayName'),
                startDate,
                endDateExclusive,
              })
            }}
          >
            <Input label="کد دوره" name="code" required />
            <Input label="نام دوره" name="displayName" required />
            <DateField name="startDate" label="روز آغاز" required />
            <DateField name="endDateExclusive" label="اولین روز خارج از دوره" required />
          </Confirm>
        )
      }
      row={(p) => [
        <bdi>{p.code}</bdi>,
        p.displayName,
        date(p.startDate),
        date(p.endDateExclusive),
        <Status value={p.status} />,
        p.status === 'Open' && can('finance.periods.close') && (
          <Confirm
            testId="period-close"
            title="بستن دوره مالی"
            danger
            reason
            run={(f) =>
              api.post(`${path}/${p.id}/close`, { reason: value(f, 'reason'), version: p.version })
            }
          >
            پس از بستن دوره «{p.displayName}» ثبت سند در آن ممکن نیست.
          </Confirm>
        ),
      ]}
    />
  )
}
