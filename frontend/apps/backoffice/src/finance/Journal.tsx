import { useRef, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { ApiError } from '@ry/api-client'
import { Alert, Button, Card, Input, Select, Table } from '@ry/ui'
import { api, Confirm, date, errorText, Facts, Resource, useStaff } from '../common'
import { Amount, amountText, labels, parseAmount, Totals, Units, type Unit } from './amount'
import { DateField, finance, JournalLink, Picker, Status } from './shared'

const path = `${finance}/journals`
const types: Record<string, string> = {
  Standard: 'عادی',
  OpeningBalance: 'افتتاحیه',
  Adjustment: 'اصلاحی',
  Reversal: 'برگشتی',
  SystemPosting: 'سیستمی',
}
type Line = {
  id: string
  accountId: string
  accountCode: string
  accountName: string
  partyId?: string
  direction: 'Debit' | 'Credit'
  amountRial: string
  description?: string
  businessReferenceId?: string
  businessReferenceType?: string
}
type Journal = {
  id: string
  journalNumber: string
  journalType: string
  status: string
  accountingDate: string
  description: string
  externalReference?: string
  sourceModule: string
  createdBy: string
  postedAt?: string
  reversalOfId?: string
  reversalId?: string
  correctsId?: string
  decisionReason?: string
  version: number
  lines: Line[]
  debitRial: string
  creditRial: string
}
type Change = { status: string; actorId: string; at: string; reason?: string }
type DraftLine = {
  key: string
  accountId: string
  partyId?: string
  description: string
  debit: string
  credit: string
  businessReferenceId?: string
  businessReferenceType?: string
}
function draftLine(line?: Line): DraftLine {
  return {
    key: line?.id ?? crypto.randomUUID(),
    accountId: line?.accountId ?? '',
    partyId: line?.partyId,
    description: line?.description ?? '',
    businessReferenceId: line?.businessReferenceId,
    businessReferenceType: line?.businessReferenceType,
    debit: line?.direction === 'Debit' ? amountText(line.amountRial, 'IRR') : '',
    credit: line?.direction === 'Credit' ? amountText(line.amountRial, 'IRR') : '',
  }
}
function useRequestKey() {
  const last = useRef<{ body: string; key: string } | null>(null)
  return (payload: unknown) => {
    const body = JSON.stringify(payload)
    if (last.current?.body !== body) last.current = { body, key: crypto.randomUUID() }
    return last.current.key
  }
}
const messages: Record<string, string> = {
  'ledger.period_closed': 'دوره مالی بسته است. تاریخ حسابداری دیگری انتخاب کنید.',
  'ledger.period_missing': 'برای این تاریخ، دوره مالی تعریف نشده است.',
  'ledger.party_required': 'حساب تفصیلی برای این حساب الزامی است.',
  'ledger.incompatible_party': 'حساب تفصیلی با حساب انتخابی سازگار نیست.',
  'ledger.account_disabled': 'حساب انتخابی فعال نیست.',
  'ledger.overflow': 'جمع مبالغ بیش از حد مجاز است.',
}
export function Editor({ journal, onClose }: { journal?: Journal; onClose?: () => void }) {
  const { can } = useStaff()
  const [query] = useSearchParams()
  const statement = query.get('statement') ?? ''
  const row = query.get('row') ?? ''
  const caseReference = !journal && /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(statement) &&
    /^[1-9]\d{0,3}$/.test(row) && Number(row) <= 2000 ? `reconciliation:${statement}:${row}` : null
  const navigate = useNavigate()
  const client = useQueryClient()
  const keyFor = useRequestKey()
  const [lines, setLines] = useState(
    () => journal?.lines.map(draftLine) ?? [draftLine(), draftLine()],
  )
  const [unit, setUnit] = useState<Unit>('IRR')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const amounts = lines.map((x) => ({
    debit: parseAmount(x.debit, unit),
    credit: parseAmount(x.credit, unit),
  }))
  const debit = amounts.reduce((sum, x) => sum + (x.debit ?? 0n), 0n)
  const credit = amounts.reduce((sum, x) => sum + (x.credit ?? 0n), 0n)
  const invalid = amounts.some((x) => x.debit === null || x.credit === null)
  const incomplete = lines.some(
    (line, i) => !line.accountId || (!amounts[i]!.credit && !amounts[i]!.debit),
  )
  const overflow = debit > 9223372036854775807n || credit > 9223372036854775807n
  const update = (index: number, patch: Partial<DraftLine>) =>
    setLines((current) => current.map((x, i) => (i === index ? { ...x, ...patch } : x)))
  function changeUnit(next: Unit) {
    if (invalid) return
    setLines(
      lines.map((x, i) => ({
        ...x,
        debit: x.debit ? amountText(amounts[i]!.debit!, next) : '',
        credit: x.credit ? amountText(amounts[i]!.credit!, next) : '',
      })),
    )
    setUnit(next)
  }
  return (
    <form
      className="stack"
      autoComplete="off"
      onSubmit={async (e) => {
        e.preventDefault()
        if (busy || invalid || overflow || incomplete) return
        const form = new FormData(e.currentTarget)
        const payload = {
          accountingDate: form.get('businessDate'),
          journalType: form.get('journalType'),
          description: String(form.get('description')).trim(),
          externalReference: form.get('externalReference') || null,
          correctsId: journal?.correctsId,
          version: journal?.version,
          currency: 'IRR',
          lines: lines.map(
            (
              { accountId, partyId, description, businessReferenceType, businessReferenceId },
              i,
            ) => {
              const { debit, credit } = amounts[i]!
              return {
                accountId,
                partyId: partyId || null,
                description: description.trim() || null,
                businessReferenceType,
                businessReferenceId,
                direction: debit ? 'Debit' : 'Credit',
                amountRial: String(debit || credit),
                currency: 'IRR',
              }
            },
          ),
        }
        setBusy(true)
        setError('')
        try {
          const draft = journal
            ? await api.put<Journal>(`${path}/${journal.id}`, payload)
            : await api.post<Journal>(path, payload, keyFor(payload))
          if (journal) {
            await client.invalidateQueries({ queryKey: ['private'] })
            onClose?.()
          } else navigate(`/finance/journals/${draft.id}`, { replace: true })
        } catch (err) {
          setError((err instanceof ApiError && messages[err.problem?.code ?? '']) || errorText(err))
        } finally {
          setBusy(false)
        }
      }}
    >
      <fieldset className="stack" disabled={busy}>
        {caseReference && <Card className="stack">
          <p>این پیش‌نویس برای بررسی یک مغایرت است. حساب‌ها و مبالغ را از روی مدارک معتبر وارد کنید؛ سند طبق روال عادی بررسی و تأیید می‌شود.</p>
          {can('reconciliation.review') && <Link to={`/reconciliation?${new URLSearchParams({ statement, row })}`}>بازگشت به ردیف مغایرت</Link>}
        </Card>}
        <Card className="stack">
          <div className="between">
            <strong>
              شماره سند: <bdi>{journal?.journalNumber ?? 'پس از ذخیره تعیین می‌شود'}</bdi>
            </strong>
            <Units unit={unit} change={changeUnit} disabled={invalid} />
          </div>
          <div className="bo-fields">
            <DateField
              name="businessDate"
              label="تاریخ حسابداری"
              required
              initial={journal?.accountingDate}
            />
            <Select name="journalType" label="نوع سند" defaultValue={journal?.journalType ?? (caseReference ? 'Adjustment' : undefined)}>
              {['Standard', 'OpeningBalance', 'Adjustment'].map((k) => (
                <option key={k} value={k}>
                  {types[k]}
                </option>
              ))}
            </Select>
            <Input
              name="description"
              label="شرح سند"
              required
              maxLength={500}
              defaultValue={journal?.description}
            />
            <Input
              name="externalReference"
              label="مرجع"
              defaultValue={journal?.externalReference ?? caseReference ?? ''}
            />
          </div>
        </Card>
        {lines.map((x, i) => (
          <Card key={x.key} className="stack">
            <div className="between">
              <strong>ردیف {(i + 1).toLocaleString('fa-IR')}</strong>
              <Button
                variant="ghost"
                disabled={lines.length === 1}
                onClick={() => setLines(lines.filter((l) => l.key !== x.key))}
              >
                حذف ردیف
              </Button>
            </div>
            <div className="fin-line">
              <Picker
                posting
                required
                initial={x.accountId}
                onSelect={(accountId) => update(i, { accountId })}
              />
              {can('finance.parties.read') && (
                <Picker
                  party
                  posting
                  initial={x.partyId ?? ''}
                  onSelect={(partyId) => update(i, { partyId })}
                />
              )}
              <Input
                name="lineDescription"
                label="شرح ردیف"
                value={x.description}
                onChange={(e) => update(i, { description: e.target.value })}
              />
              {(['debit', 'credit'] as const).map((side) => {
                const amount = amounts[i]![side]
                return (
                  <Input
                    key={side}
                    name={side}
                    dir="ltr"
                    inputMode="decimal"
                    label={`${side === 'debit' ? 'بدهکار' : 'بستانکار'} (${labels[unit]})`}
                    value={x[side]}
                    maxLength={32}
                    disabled={!!x[side === 'debit' ? 'credit' : 'debit'].trim()}
                    error={
                      amount === null
                        ? 'مبلغ معتبر و دقیق به ریال وارد کنید.'
                        : x[side] && amount === 0n
                          ? 'مبلغ باید مثبت باشد.'
                          : undefined
                    }
                    onChange={(e) => update(i, { [side]: e.target.value })}
                    onBlur={() => {
                      if (amount) update(i, { [side]: amountText(amount, unit) })
                    }}
                  />
                )
              })}
            </div>
          </Card>
        ))}
        <Button
          variant="outline"
          disabled={lines.length >= 500}
          onClick={() => setLines([...lines, draftLine()])}
        >
          افزودن ردیف
        </Button>
        {invalid ? (
          <Alert tone="danger">برای محاسبه جمع، مبلغ نامعتبر را اصلاح کنید.</Alert>
        ) : (
          <Totals editor debit={debit} credit={credit} unit={unit} />
        )}
        {overflow && <Alert tone="danger">جمع مبالغ بیش از حد مجاز است.</Alert>}
        {!invalid && debit !== credit && (
          <Alert>سند تراز نیست. فقط ذخیره پیش‌نویس امکان‌پذیر است.</Alert>
        )}
        {error && <Alert tone="danger">{error}</Alert>}
        <div className="bo-actions">
          <Button
            data-testid="journal-save"
            type="submit"
            disabled={busy || invalid || incomplete || overflow}
          >
            {busy ? 'در حال ذخیره…' : 'ذخیره پیش‌نویس'}
          </Button>
          {onClose && (
            <Button variant="outline" onClick={onClose}>
              انصراف
            </Button>
          )}
        </div>
      </fieldset>
    </form>
  )
}

export function Review({ journal: j }: { journal: Journal }) {
  const { can, id } = useStaff()
  const navigate = useNavigate()
  const keyFor = useRequestKey()
  const [editing, setEditing] = useState(false)
  const [unit, setUnit] = useState<Unit>('Toman')
  const draft = j.status === 'Draft' && j.createdBy === id
  const pending = j.status === 'PendingApproval'
  const balanced = BigInt(j.debitRial) === BigInt(j.creditRial) && BigInt(j.debitRial) > 0n
  const url = `${path}/${j.id}`
  const action = (operation: string, reason?: FormDataEntryValue | null) =>
    api.post(
      `${url}/${operation}`,
      { version: j.version, reason },
      operation === 'approve' ? keyFor([j.id, j.version]) : undefined,
    )
  if (editing && draft) return <Editor journal={j} onClose={() => setEditing(false)} />
  return (
    <>
      <Card className="stack">
        <div className="between">
          <h2>
            سند <bdi>{j.journalNumber}</bdi>
          </h2>
          <span data-testid="journal-status" data-status={j.status}>
            <Status value={j.status} />
          </span>
        </div>
        <Facts
          values={{
            'تاریخ حسابداری': date(j.accountingDate),
            'نوع سند': types[j.journalType],
            'شرح سند': j.description,
            مرجع: j.externalReference,
            تهیه‌کننده: j.createdBy,
            'زمان ثبت قطعی': date(j.postedAt),
            ...(j.decisionReason ? { دلیل: j.decisionReason } : {}),
          }}
        />
        <div className="bo-actions">
          {j.reversalOfId && <JournalLink id={j.reversalOfId} text="سند اصلی" />}
          {j.reversalId && <JournalLink id={j.reversalId} text="سند برگشتی" />}
          {j.correctsId && <JournalLink id={j.correctsId} text="سند اصلاح‌شده" />}
        </div>
        <Units unit={unit} change={setUnit} />
        <Table
          caption="ردیف‌های سند"
          headers={['ردیف', 'کد حساب', 'نام حساب', 'حساب تفصیلی', 'شرح', 'بدهکار', 'بستانکار']}
          rows={j.lines.map((l, i) => [
            (i + 1).toLocaleString('fa-IR'),
            <bdi>{l.accountCode}</bdi>,
            l.accountName,
            <bdi>{l.partyId || '—'}</bdi>,
            l.description,
            ...['Debit', 'Credit'].map((side) =>
              l.direction === side ? <Amount value={l.amountRial} unit={unit} /> : '—',
            ),
          ])}
        />
        <Totals editor debit={j.debitRial} credit={j.creditRial} unit={unit} />
        {!balanced && <Alert>سند تراز نیست. پیش از ارسال، اختلاف را رفع کنید.</Alert>}
        {pending && j.createdBy === id && (
          <Alert>تأیید یا رد سند باید توسط کاربر دیگری انجام شود.</Alert>
        )}
        <div className="bo-actions">
          {draft && can('finance.journals.create') && (
            <Button onClick={() => setEditing(true)}>ویرایش پیش‌نویس</Button>
          )}
          {draft && can('finance.journals.submit') && (
            <Confirm
              title="ارسال برای تأیید"
              testId="journal-submit"
              disabled={!balanced}
              run={() => action('submit')}
            />
          )}
          {draft && can('finance.journals.create') && (
            <Confirm
              title="لغو پیش‌نویس"
              danger
              reason
              run={(f) => action('cancel', f.get('reason'))}
            />
          )}
          {pending &&
            j.createdBy !== id &&
            can('finance.journals.approve') &&
            (!j.reversalOfId || can('finance.reversals.approve')) && (
              <Confirm
                title="تأیید و ثبت قطعی"
                testId="journal-approve"
                disabled={!balanced}
                run={() => action('approve')}
              >
                سند <bdi>{j.journalNumber}</bdi> به مبلغ <Amount value={j.debitRial} unit={unit} />{' '}
                پس از ثبت قابل ویرایش نیست.
              </Confirm>
            )}
          {pending && j.createdBy !== id && can('finance.journals.reject') && (
            <Confirm
              title="رد سند"
              testId="journal-reject"
              danger
              reason
              run={(f) => action('reject', f.get('reason'))}
            />
          )}
          {j.status === 'Posted' &&
            j.sourceModule === 'Backoffice' &&
            !j.reversalOfId &&
            !j.reversalId &&
            can('finance.reversals.request') && (
              <Confirm
                title="درخواست برگشت سند"
                testId="journal-reverse"
                reason
                run={async (f) => {
                  const body = { accountingDate: f.get('businessDate'), reason: f.get('reason') }
                  const reversal = await api.post<Journal>(
                    `${url}/request-reversal`,
                    body,
                    keyFor([j.id, body]),
                  )
                  navigate(`/finance/journals/${reversal.id}`)
                }}
              >
                <DateField name="businessDate" label="تاریخ برگشت" required />
              </Confirm>
            )}
        </div>
      </Card>
      <Resource<Change[]> path={`${url}/history`}>
        {(history) => (
          <Card>
            <Table
              caption="تاریخچه بررسی"
              headers={['وضعیت', 'کاربر', 'زمان', 'دلیل']}
              rows={history.map((h) => [
                <Status value={h.status} />,
                <bdi>{h.actorId}</bdi>,
                date(h.at),
                h.reason || '—',
              ])}
            />
          </Card>
        )}
      </Resource>
    </>
  )
}
export function JournalDetail() {
  const { id } = useParams()
  if (!id || !/^([\da-f]{8}-[\da-f]{4}-[\da-f]{4}-[\da-f]{4}-[\da-f]{12})$/i.test(id))
    return <Alert>شناسه معتبر نیست.</Alert>
  return (
    <Resource<Journal> path={`${path}/${id}`}>
      {(journal) => <Review key={journal.id} journal={journal} />}
    </Resource>
  )
}
