import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { latinDigits } from '@ry/localization'
import { Alert, Badge, Button, Card, EmptyState, Input, Select, Table } from '@ry/ui'
import { api, date, errorText, Facts, Resource, type Page, useStaff } from '../common'
import { Amount, Totals, Units, type Unit } from './amount'
import { DateField, finance, JournalLink, Picker, Status } from './shared'

type Sums = {
  debitRial: string
  creditRial: string
  openingDebitRial: string
  openingCreditRial: string
  closingDebitRial: string
  closingCreditRial: string
}
type Row = Sums & {
  journalId: string
  journalNumber: string
  accountingDate: string
  status: string
  description: string
  reversalOfId?: string
  reversalId?: string
  accountCode: string
  accountName: string
  partyId?: string
  runningRial: string
  externalReference?: string
  businessReferenceId?: string
  sourceReferenceId: string
}
type Result = Page<Row> & Sums & { openingRial: string; closingRial: string }
const titles = {
  'general-ledger': 'دفتر کل',
  'party-statement': 'گردش حساب تفصیلی',
  'trial-balance': 'تراز آزمایشی',
  'journal-report': 'فهرست اسناد قطعی',
  reversals: 'اسناد برگشتی',
  journals: 'اسناد حسابداری',
  queue: 'اسناد در انتظار تأیید',
}
export type ReportKind = keyof typeof titles

function Export({ path, kind }: { path: string; kind: ReportKind }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  return (
    <>
      <Button
        data-testid="report-export"
        variant="outline"
        disabled={busy}
        onClick={async () => {
          setBusy(true)
          setError('')
          try {
            const file = await api.blob(path)
            const link = document.createElement('a')
            link.href = URL.createObjectURL(file)
            link.download = `${kind}.xlsx`
            link.click()
            setTimeout(() => URL.revokeObjectURL(link.href), 1000)
          } catch (e) {
            setError(errorText(e))
          } finally {
            setBusy(false)
          }
        }}
      >
        {busy ? 'در حال دریافت…' : 'خروجی اکسل'}
      </Button>
      {error && <Alert tone="danger">{error}</Alert>}
    </>
  )
}

export function Report({ kind }: { kind: ReportKind }) {
  const { can } = useStaff()
  const [params] = useSearchParams()
  const initial = params.get('accountId') || params.get('partyId') || ''
  const trial = kind === 'trial-balance',
    gl = kind === 'general-ledger',
    party = kind === 'party-statement',
    list = kind === 'journals' || kind === 'queue'
  const [filters, setFilters] = useState(
    () =>
      new URLSearchParams(
        initial && (gl || party) ? { [gl ? 'accountId' : 'partyId']: initial } : {},
      ),
  )
  const [unit, setUnit] = useState<Unit>('Toman')
  const [page, setPage] = useState(1)
  const [revision, refresh] = useState(0)
  const [error, setError] = useState('')
  const query = new URLSearchParams(filters)
  if (kind === 'reversals') query.set('reversalsOnly', 'true')
  if (kind === 'queue') query.set('status', 'PendingApproval')
  const path = list
    ? `${finance}/journals`
    : `${finance}/reports/${trial || gl || party ? kind : 'journals'}`
  const money = (value: string) => <Amount value={value} unit={unit} />
  const headers = trial
    ? [
        'کد حساب',
        'نام حساب',
        'اول دوره بدهکار',
        'اول دوره بستانکار',
        'بدهکار',
        'بستانکار',
        'پایان دوره بدهکار',
        'پایان دوره بستانکار',
      ]
    : [
        'شماره سند',
        'تاریخ حسابداری',
        ...(gl || party ? ['حساب', 'تفصیلی'] : ['وضعیت']),
        'شرح',
        'مرجع',
        'بدهکار',
        'بستانکار',
        gl || party ? 'مانده جاری' : 'سند مرتبط',
      ]
  const row = (x: Row) =>
    trial
      ? [
          <bdi>{x.accountCode}</bdi>,
          x.accountName,
          money(x.openingDebitRial),
          money(x.openingCreditRial),
          money(x.debitRial),
          money(x.creditRial),
          money(x.closingDebitRial),
          money(x.closingCreditRial),
        ]
      : [
          <JournalLink id={x.journalId} text={x.journalNumber} />,
          date(x.accountingDate),
          ...(gl || party
            ? [
                <bdi>
                  {x.accountCode} · {x.accountName}
                </bdi>,
                <bdi>{x.partyId || '—'}</bdi>,
              ]
            : [<Status value={x.status} />]),
          x.description,
          <bdi>{x.businessReferenceId || x.externalReference || x.sourceReferenceId}</bdi>,
          money(x.debitRial),
          money(x.creditRial),
          gl || party ? (
            money(x.runningRial)
          ) : x.reversalOfId ? (
            <JournalLink id={x.reversalOfId} text="سند اصلی" />
          ) : x.reversalId ? (
            <JournalLink id={x.reversalId} text="سند برگشتی" />
          ) : (
            '—'
          ),
        ]
  return (
    <>
      <Card className="stack">
        <div className="between">
          <Units unit={unit} change={setUnit} />
          {list && can('finance.journals.create') && (
            <Button asChild>
              <Link data-testid="journal-new" to="/finance/journals/new">
                سند حسابداری جدید
              </Link>
            </Button>
          )}
        </div>
        <form
          className="bo-fields"
          onSubmit={(e) => {
            e.preventDefault()
            const next = new URLSearchParams()
            new FormData(e.currentTarget).forEach((value, key) => {
              if (String(value).trim() && !key.endsWith('Search'))
                next.set(key, latinDigits(String(value).trim()))
            })
            if (next.has('from') && next.has('to') && next.get('from')! > next.get('to')!) {
              setError('تاریخ پایان نباید پیش از شروع باشد.')
              return
            }
            setError('')
            setPage(1)
            setFilters(next)
            refresh((v) => v + 1)
          }}
        >
          <DateField name="from" label="از تاریخ" />
          <DateField name="to" label="تا تاریخ" />
          {can('finance.accounts.read') && <Picker required={gl} initial={gl ? initial : ''} />}
          {can('finance.parties.read') && (
            <Picker party required={party} initial={party ? initial : ''} />
          )}
          <Input label="جست‌وجو" name="search" maxLength={100} />
          {kind === 'journals' && (
            <Select label="وضعیت" name="status">
              <option value="">همه</option>
              <option value="Draft">پیش‌نویس</option>
              <option value="PendingApproval">در انتظار تأیید</option>
              <option value="Posted">ثبت قطعی</option>
              <option value="Rejected">رد شده</option>
              <option value="Cancelled">لغو شده</option>
            </Select>
          )}
          <Button type="submit" data-testid="report-filter">
            جست‌وجو
          </Button>
        </form>
        {error && <Alert tone="danger">{error}</Alert>}
      </Card>
      {(gl && !query.has('accountId')) || (party && !query.has('partyId')) ? (
        <EmptyState title="انتخاب حساب">
          برای نمایش گردش، {party ? 'حساب تفصیلی' : 'حساب دفتر کل'} را انتخاب کنید.
        </EmptyState>
      ) : (
        <Resource<Result> path={`${path}?page=${page}&pageSize=20&${query}`} revision={revision}>
          {(data) => (
            <Card className="stack">
              <div className="between">
                <h2>{titles[kind]}</h2>
                {!list && can('finance.reports.export') && (
                  <Export key={query.toString()} kind={kind} path={`${path}/export?${query}`} />
                )}
              </div>
              {(gl || party) && (
                <Facts
                  values={{
                    'مانده اول دوره': money(data.openingRial),
                    'مانده پایان دوره': money(data.closingRial),
                  }}
                />
              )}
              {data.items.length ? (
                <Table caption={titles[kind]} headers={headers} rows={data.items.map(row)} />
              ) : (
                <EmptyState title="موردی پیدا نشد">بازه زمانی یا فیلترها را تغییر دهید.</EmptyState>
              )}
              {trial && (
                <Facts
                  values={{
                    'اول دوره بدهکار': money(data.openingDebitRial),
                    'اول دوره بستانکار': money(data.openingCreditRial),
                    'پایان دوره بدهکار': money(data.closingDebitRial),
                    'پایان دوره بستانکار': money(data.closingCreditRial),
                  }}
                />
              )}
              {!list && <Totals debit={data.debitRial} credit={data.creditRial} unit={unit} />}
              <div className="between">
                <Button variant="outline" disabled={page <= 1} onClick={() => setPage(page - 1)}>
                  قبلی
                </Button>
                <span>
                  صفحه {page.toLocaleString('fa-IR')} · {data.total.toLocaleString('fa-IR')} مورد
                </span>
                <Button
                  variant="outline"
                  disabled={page * data.pageSize >= data.total}
                  onClick={() => setPage(page + 1)}
                >
                  بعدی
                </Button>
              </div>
            </Card>
          )}
        </Resource>
      )}
    </>
  )
}

type DashboardData = {
  accounts: number
  journals: number
  pending: number
  periodStatus?: string
  lastVerifiedAt?: string
  lastValid?: boolean
  debitRial: string
  creditRial: string
  differenceRial: string
}
export function Dashboard() {
  const [unit, setUnit] = useState<Unit>('Toman')
  return (
    <Resource<DashboardData> path={`${finance}/dashboard`}>
      {(d) => (
        <>
          <div className="between">
            <Units unit={unit} change={setUnit} />
            <Badge tone={BigInt(d.differenceRial) === 0n ? 'success' : 'danger'}>
              {BigInt(d.differenceRial) === 0n ? 'تراز' : 'دارای اختلاف'}
            </Badge>
          </div>
          <div className="bo-metrics">
            {[
              ['تعداد حساب‌ها', d.accounts],
              ['تعداد اسناد ثبت‌شده', d.journals],
              ['اسناد در انتظار تأیید', d.pending],
            ].map(([label, count]) => (
              <Card key={label} className="stack">
                <span>{label}</span>
                <strong>{count?.toLocaleString('fa-IR')}</strong>
              </Card>
            ))}
          </div>
          <Card>
            <Facts
              values={{
                'جمع گردش بدهکار': <Amount value={d.debitRial} unit={unit} />,
                'جمع گردش بستانکار': <Amount value={d.creditRial} unit={unit} />,
                'اختلاف تراز': <Amount value={d.differenceRial} unit={unit} />,
                'وضعیت دوره مالی': d.periodStatus ? (
                  <Status value={d.periodStatus} />
                ) : (
                  'بدون دوره جاری'
                ),
                'آخرین کنترل یکپارچگی': d.lastVerifiedAt
                  ? `${date(d.lastVerifiedAt)} · ${d.lastValid ? 'سالم' : 'دارای مغایرت'}`
                  : 'انجام نشده',
              }}
            />
          </Card>
          {!d.journals && (
            <EmptyState title="هنوز سندی ثبت قطعی نشده است">
              پس از ثبت قطعی، گردش حساب‌ها در این بخش نمایش داده می‌شود.
            </EmptyState>
          )}
        </>
      )}
    </Resource>
  )
}

type Check = {
  valid: boolean
  verifiedAt: string
  accounts: number
  journals: number
  lines: number
  discrepancyCount: number
  discrepancies: {
    code: string
    entityId?: string
    partyId?: string
    expected?: string
    actual?: string
  }[]
}
export function Integrity() {
  const { can } = useStaff()
  const [result, setResult] = useState<Check>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  return (
    <>
      <Card className="stack">
        <p>این کنترل فقط مغایرت‌ها را گزارش می‌کند و تغییری در حساب‌ها نمی‌دهد.</p>
        {can('finance.integrity.execute') && (
          <Button
            disabled={busy}
            data-testid="integrity-run"
            onClick={async () => {
              setBusy(true)
              setError('')
              setResult(undefined)
              try {
                setResult(await api.post<Check>(`${finance}/integrity/verify`))
              } catch (e) {
                setError(errorText(e))
              } finally {
                setBusy(false)
              }
            }}
          >
            {busy ? 'در حال بررسی…' : 'اجرای کنترل یکپارچگی'}
          </Button>
        )}
        {error && <Alert tone="danger">{error}</Alert>}
      </Card>
      {!busy &&
        !error &&
        (result ? (
          <Verification data={result} />
        ) : (
          <Resource<Check | null> path={`${finance}/integrity`}>
            {(data) =>
              data ? (
                <Verification data={data} />
              ) : (
                <EmptyState title="کنترلی ثبت نشده است">
                  نتیجه پس از نخستین بررسی نمایش داده می‌شود.
                </EmptyState>
              )
            }
          </Resource>
        ))}
    </>
  )
}
function Verification({ data }: { data: Check }) {
  return (
    <section data-testid="integrity-result" data-valid={String(data.valid)}>
      <Card className="stack">
        <Alert tone={data.valid ? 'success' : 'danger'}>
          {data.valid ? 'یکپارچگی دفتر تأیید شد.' : 'مغایرت مالی شناسایی شد.'}
        </Alert>
        <Facts
          values={{
            'زمان کنترل': date(data.verifiedAt),
            'تعداد حساب‌ها': data.accounts.toLocaleString('fa-IR'),
            'تعداد اسناد': data.journals.toLocaleString('fa-IR'),
            'تعداد ردیف‌ها': data.lines.toLocaleString('fa-IR'),
            'تعداد مغایرت': data.discrepancyCount.toLocaleString('fa-IR'),
          }}
        />
        {!!data.discrepancies.length && (
          <Table
            caption="مغایرت‌ها"
            headers={['کد', 'شناسه', 'تفصیلی', 'مورد انتظار', 'واقعی']}
            rows={data.discrepancies.map((x) =>
              [x.code, x.entityId, x.partyId, x.expected, x.actual].map((v) => (
                <bdi>{v || '—'}</bdi>
              )),
            )}
          />
        )}
      </Card>
    </section>
  )
}
