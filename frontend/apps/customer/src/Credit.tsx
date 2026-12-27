import { useState, type FormEvent, type ReactNode } from 'react'
import { Link, Route, Routes, useNavigate, useParams } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Wallet } from 'lucide-react'
import { Alert, Badge, Button, Card, Checkbox, EmptyState, ErrorState, Input, PageHeader, Select, Spinner } from '@ry/ui'
import { jalali } from '@ry/localization'
import { api, me, message, usePrivate, type Customer } from './api'
import { requestedRial, toman } from './creditMoney'

const root = `${me}/credit`
type ApplicationType = 'Individual' | 'Corporate'
type Terms = {
  productId: string; productVersionId: string; displayName: string; description?: string;
  installmentCount: number; initialPaymentBasisPoints: number;
  minimumCreditLimitRial: string; maximumCreditLimitRial: string;
}
type Offer = Terms & {
  applicationType: ApplicationType; eligible: boolean; reasonCodes: string[];
  organizationId?: string; organizationName?: string; employeeMembershipId?: string; organizationProgramId?: string;
}
type Application = {
  id: string; applicationNumber: string; applicationType: ApplicationType; status: string;
  submittedAtUtc: string | null; requestedAmountRial: string; approvedAmountRial: string | null; facilityId?: string;
  customerVisibleMessage: string | null; version: number;
  productId: string; productVersionId: string; organizationId?: string; employeeMembershipId?: string; organizationProgramId?: string;
}
type Page<T> = { items: T[]; total: number; pageSize: number }
const statuses: Record<string, string> = {
  Draft: 'پیش‌نویس', Submitted: 'ثبت شده', UnderReview: 'در انتظار بررسی',
  InformationRequested: 'نیازمند اصلاح', PendingReview: 'در انتظار بررسی', Assessing: 'در حال ارزیابی', Cancelled: 'انصراف داده شده',
  Approved: 'تأیید شده', Rejected: 'رد شده', Withdrawn: 'انصراف داده شده',
  Activated: 'فعال‌سازی شده', Active: 'فعال', Suspended: 'معلق', Frozen: 'مسدود',
  Expired: 'منقضی', Closed: 'بسته', PendingActivation: 'در انتظار فعال‌سازی',
}
const types: Record<string, string> = { Individual: 'اعتبار شخصی', Corporate: 'اعتبار سازمانی', Welfare: 'اعتبار رفاهی' }
const when = (value: string | null) => value ? jalali(new Date(value)) : '—'
const reasons: Record<string, string> = {
  VERIFIED_KYC_REQUIRED: 'احراز هویت باید تأیید شود.', ORGANIZATION_MEMBERSHIP_REQUIRED: 'عضویت سازمانی را تکمیل و تأیید کنید.',
  ORGANIZATION_PROGRAM_INELIGIBLE: 'این طرح برای برنامه سازمانی شما در دسترس نیست.',
  CUSTOMER_SEGMENT_INELIGIBLE: 'این طرح برای نوع اعتبار انتخاب‌شده در دسترس نیست.',
}

function Resource<T>({ path, children }: { path: string; children: (data: T) => ReactNode }) {
  const query = usePrivate<T>(path)
  if (query.isPending) return <Spinner />
  if (query.isError) return <ErrorState message={message(query.error)} retry={query.refetch} />
  return children(query.data)
}

function Paged<T>({ path, children }: { path: string; children: (items: T[]) => ReactNode }) {
  const [page, setPage] = useState(1)
  return <Resource<Page<T>> path={`${path}${path.includes('?') ? '&' : '?'}page=${page}&pageSize=20`}>
    {data => <>{children(data.items)}{(page > 1 || data.total > data.pageSize) && <div className="between">
      <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
      <span>صفحه {page.toLocaleString('fa-IR')}</span>
      <Button variant="outline" disabled={page * data.pageSize >= data.total} onClick={() => setPage(page + 1)}>بعدی</Button>
    </div>}</>}
  </Resource>
}

function State({ value }: { value: string }) {
  return <span data-testid="credit-application-status" data-status={value}><Badge tone={value === 'Rejected' ? 'danger' : ['Approved', 'Activated'].includes(value) ? 'success' : 'neutral'}>{statuses[value] ?? 'وضعیت نامشخص'}</Badge></span>
}

function NextAction({ customer }: { customer: Customer }) {
  if (customer.kycStatus !== 'Approved') return <Alert>برای درخواست اعتبار، احراز هویت باید تأیید شود. <Link to="/kyc">پیگیری احراز هویت</Link></Alert>
  return <p>طرح‌های اعتبار را بررسی کنید یا وضعیت درخواست ثبت‌شده خود را ببینید.</p>
}

function TermsFacts({ offer }: { offer: Offer }) {
  return <dl className="credit-facts">
    <div><dt>تعداد اقساط</dt><dd>{offer.installmentCount.toLocaleString('fa-IR')}</dd></div>
    <div><dt>پیش‌پرداخت</dt><dd>{(offer.initialPaymentBasisPoints / 10000).toLocaleString('fa-IR', { style: 'percent', maximumFractionDigits: 2 })}</dd></div>
    <div><dt>حداقل سقف طرح</dt><dd>{toman(offer.minimumCreditLimitRial)}</dd></div>
    <div><dt>حداکثر سقف طرح</dt><dd>{toman(offer.maximumCreditLimitRial)}</dd></div>
  </dl>
}

function OfferForm({ offers }: { offers: Offer[] }) {
  const [type, setType] = useState<ApplicationType>('Individual')
  const [organization, setOrganization] = useState('')
  const [selection, select] = useState<Offer | null>(null)
  const [error, setError] = useState('')
  const query = useQueryClient()
  const navigate = useNavigate()
  const create = useMutation({
    mutationFn: (body: object) => api.post<Application>(`${root}/applications`, body),
    onSuccess: async result => { await query.invalidateQueries({ queryKey: ['customer'] }); navigate(`/credit/applications/${result.id}`) },
  })
  const organizations = new Map(offers.filter(offer => offer.applicationType === 'Corporate' && offer.organizationId).map(offer => [offer.organizationId!, offer.organizationName ?? offer.organizationId!]))
  const visible = offers.filter(offer => offer.applicationType === type && (!organization || offer.organizationId === organization))
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selection || !selection.eligible || create.isPending) return
    const amount = requestedRial(String(new FormData(event.currentTarget).get('requestedAmountRial')))
    if (!amount || BigInt(amount) < BigInt(selection.minimumCreditLimitRial) || BigInt(amount) > BigInt(selection.maximumCreditLimitRial)) {
      setError('مبلغ درخواستی باید به ریال و در محدوده مجاز طرح باشد.'); return
    }
    setError('')
    const { productId, productVersionId, applicationType, organizationId, employeeMembershipId, organizationProgramId } = selection
    create.mutate({ productId, productVersionId, applicationType, organizationId, employeeMembershipId, organizationProgramId, requestedAmountRial: amount })
  }
  return <>
    <Select label="انتخاب نوع اعتبار" value={type} onChange={event => { setType(event.target.value as ApplicationType); setOrganization(''); select(null) }}>
      <option value="Individual">اعتبار شخصی</option><option value="Corporate">اعتبار سازمانی</option>
    </Select>
    {type === 'Corporate' && organizations.size > 0 && <Select label="انتخاب سازمان" value={organization} onChange={event => { setOrganization(event.target.value); select(null) }}>
      <option value="">همه سازمان‌ها</option>{[...organizations].map(([id, name]) => <option key={id} value={id}>{name}</option>)}
    </Select>}
    {!visible.length && <EmptyState title="طرحی برای این نوع اعتبار پیدا نشد">نوع اعتبار را تغییر دهید یا عضویت سازمانی خود را بررسی کنید.</EmptyState>}
    <div className="stack" aria-label="انتخاب طرح">
      {visible.map(offer => <Card className="stack" key={[offer.productVersionId, offer.organizationId, offer.employeeMembershipId, offer.organizationProgramId].join(':')}>
        <div className="between"><h2>{offer.displayName}</h2><Badge tone={offer.eligible ? 'success' : 'warning'}>{offer.eligible ? 'واجد شرایط' : 'در حال حاضر غیرقابل درخواست'}</Badge></div>
        {offer.description && <p>{offer.description}</p>}
        {offer.organizationName && <p>{offer.organizationName}</p>}
        <TermsFacts offer={offer} />
        {!offer.eligible && !!offer.reasonCodes.length && <ul>{offer.reasonCodes.map(code => <li key={code}>{reasons[code] ?? 'شرایط این طرح در حال حاضر فراهم نیست.'}</li>)}</ul>}
        <Button data-testid={`credit-product-${offer.productVersionId}`} aria-pressed={selection === offer} disabled={!offer.eligible || create.isPending} onClick={() => { select(offer); setError(''); create.reset() }}>انتخاب طرح</Button>
      </Card>)}
    </div>
    {selection && <Card className="stack"><h2>درخواست اعتبار: {selection.displayName}</h2><form className="stack" onSubmit={submit}>
      <Input label="مبلغ درخواستی (ریال)" name="requestedAmountRial" data-testid="credit-amount" inputMode="numeric" dir="ltr" maxLength={25} required error={error} />
      {create.isError && <Alert tone="danger">{message(create.error)}</Alert>}
      <Button type="submit" data-testid="credit-save-draft" disabled={create.isPending}>ذخیره پیش‌نویس</Button>
    </form></Card>}
  </>
}

function Applications() {
  return <><PageHeader title="درخواست‌های اعتبار" /><Button asChild><Link to="/credit/products">درخواست اعتبار</Link></Button>
    <Paged<Application> path={`${root}/applications`}>{items => items.length ? items.map(item => <Card className="stack" key={item.id}>
      <div className="between"><Link to={`/credit/applications/${item.id}`}><bdi>{item.applicationNumber}</bdi></Link><State value={item.status} /></div>
      <p>{types[item.applicationType]} · {toman(item.requestedAmountRial)}</p>
    </Card>) : <EmptyState title="درخواستی ثبت نشده است">برای شروع، طرح‌های اعتبار را ببینید.</EmptyState>}</Paged>
  </>
}

function ApplicationRecord({ item }: { item: Application }) {
  const query = useQueryClient()
  const [accept, setAccept] = useState(false)
  const [saved, setSaved] = useState('')
  const path = `${root}/applications/${item.id}`
  const action = useMutation({
    mutationFn: ({ suffix, body }: { suffix?: string; body: object }) => suffix ? api.post<Application>(`${path}/${suffix}`, body) : api.put<Application>(path, body),
    onSuccess: async (_, variables) => {
      setSaved(variables.suffix === 'submit' ? 'درخواست اعتبار ثبت شد.' : variables.suffix === 'withdraw' ? 'انصراف ثبت شد.' : 'اصلاح درخواست ذخیره شد.')
      setAccept(false)
      await query.invalidateQueries({ queryKey: ['customer'] })
    },
  })
  const correct = item.status === 'InformationRequested'
  const editable = item.status === 'Draft' || correct
  const [editError, setEditError] = useState('')
  return <>
    <PageHeader title="پیگیری درخواست اعتبار" />
    <Card className="stack">
      <div className="between"><bdi>{item.applicationNumber}</bdi><State value={item.status} /></div>
      <dl className="credit-facts">
        <div><dt>نوع اعتبار</dt><dd>{types[item.applicationType]}</dd></div>
        <div><dt>تاریخ ثبت</dt><dd>{when(item.submittedAtUtc)}</dd></div>
        <div><dt>مبلغ درخواستی</dt><dd>{toman(item.requestedAmountRial)}</dd></div>
        <div><dt>مبلغ تأییدشده</dt><dd>{item.approvedAmountRial == null ? '—' : toman(item.approvedAmountRial)}</dd></div>
      </dl>
      {item.customerVisibleMessage && <Alert>{item.customerVisibleMessage}</Alert>}
      {correct && <p>بازخورد بررسی را بخوانید، اطلاعات را اصلاح و درخواست را دوباره ثبت کنید.</p>}
      {item.facilityId && <Link to={`/credit/facilities/${item.facilityId}`}>مشاهده اعتبار فعال‌شده</Link>}
    </Card>
    {editable && <Card className="stack">
      <h2>مشاهده شرایط و تأیید درخواست</h2>
      <Resource<Offer[]> path={`${root}/products`}>{offers => {
        const terms = offers.find(offer => offer.productVersionId === item.productVersionId && offer.organizationProgramId === item.organizationProgramId)
        return terms ? <><h3>{terms.displayName}</h3><TermsFacts offer={terms} /></> : <Alert>شرایط این نسخه در فهرست طرح‌های فعلی در دسترس نیست.</Alert>
      }}</Resource>
      <p>مبلغ درخواستی سقف پیشنهادی شماست و به معنی تخصیص اعتبار یا ایجاد بدهی نیست.</p>
      <form className="stack" onSubmit={event => {
        event.preventDefault()
        const amount = requestedRial(String(new FormData(event.currentTarget).get('amount')))
        if (!amount) { setEditError('مبلغ معتبر به ریال وارد کنید.'); return }
        const { productId, productVersionId, applicationType, organizationId, employeeMembershipId, organizationProgramId, version } = item
        setEditError(''); action.mutate({ body: { productId, productVersionId, applicationType, organizationId, employeeMembershipId, organizationProgramId, version, requestedAmountRial: amount } })
      }}>
        <Input label="اصلاح مبلغ درخواستی (ریال)" name="amount" defaultValue={item.requestedAmountRial} key={item.version} inputMode="numeric" dir="ltr" required error={editError} />
        <Button type="submit" variant="outline" disabled={action.isPending}>ذخیره تغییر مبلغ</Button>
      </form>
      <Checkbox label="شرایط طرح و مبلغ درخواستی را تأیید می‌کنم." checked={accept} onChange={event => setAccept(event.target.checked)} data-testid="credit-accept-terms" />
      <Button data-testid="credit-submit" disabled={!accept || action.isPending} onClick={() => action.mutate({ suffix: 'submit', body: { version: item.version, acceptTerms: true } })}>تأیید درخواست</Button>
    </Card>}
    {(editable || item.status === 'Submitted') && <Button variant="outline" disabled={action.isPending} onClick={() => action.mutate({ suffix: 'withdraw', body: { version: item.version } })}>انصراف از درخواست</Button>}
    {saved && <p role="status">{saved}</p>}
    {action.isError && <Alert tone="danger">{message(action.error)}</Alert>}
  </>
}

function ApplicationDetail() {
  const { id } = useParams()
  if (!id || !/^[\da-f-]{36}$/i.test(id)) return <Alert>شناسه درخواست معتبر نیست.</Alert>
  return <Resource<Application> path={`${root}/applications/${id}`}>{item => <ApplicationRecord key={item.id} item={item} />}</Resource>
}

type Facility = { id: string; facilityType: string; status: string; expiresAtUtc: string | null; creditLimitRial: string; spendableRial: string; utilizedAmountRial: string; reservedAmountRial: string; blockedAmountRial: string }
type Movement = { id: string; movementType: string; amountRial: string; createdAtUtc: string }
const movementNames: Record<string, string> = {
  LimitIncreased: 'افزایش سقف اعتبار', LimitDecreased: 'کاهش سقف اعتبار', Reserved: 'رزرو اعتبار', Released: 'آزادسازی اعتبار',
  Captured: 'مصرف اعتبار', Restored: 'بازگشت اعتبار', Blocked: 'مسدودی اعتبار', Unblocked: 'رفع مسدودی اعتبار', Expired: 'انقضای رزرو',
}
function FacilityCard({ item, linked }: { item: Facility; linked?: boolean }) {
  const restricted = ['Frozen', 'Suspended', 'Expired', 'Closed'].includes(item.status)
  return <article className="credit-card stack" data-testid={`credit-facility-${item.id}`} data-status={item.status}>
    <div className="between"><span className="credit-mark"><Wallet aria-hidden /> رای</span><Badge tone={restricted ? 'warning' : item.status === 'Active' ? 'success' : 'neutral'}>{statuses[item.status] ?? 'وضعیت نامشخص'}</Badge></div>
    <h2>{types[item.facilityType] ?? 'خط اعتباری'}</h2>
    <div><span>اعتبار قابل استفاده</span><strong className="credit-balance" data-testid="credit-available" data-rial={item.spendableRial}>{toman(item.spendableRial)}</strong></div>
    <dl className="credit-facts">
      <div><dt>سقف اعتبار</dt><dd data-testid="credit-limit" data-rial={item.creditLimitRial}>{toman(item.creditLimitRial)}</dd></div>
      <div><dt>اعتبار مصرف‌شده</dt><dd data-testid="credit-used" data-rial={item.utilizedAmountRial}>{toman(item.utilizedAmountRial)}</dd></div>
      <div><dt>اعتبار رزروشده</dt><dd data-testid="credit-reserved" data-rial={item.reservedAmountRial}>{toman(item.reservedAmountRial)}</dd></div>
      <div><dt>اعتبار مسدودشده</dt><dd data-testid="credit-blocked" data-rial={item.blockedAmountRial}>{toman(item.blockedAmountRial)}</dd></div>
      {item.expiresAtUtc && <div><dt>پایان اعتبار</dt><dd>{when(item.expiresAtUtc)}</dd></div>}
    </dl>
    {restricted && <p>با این خط اعتباری فعلاً نمی‌توانید خرید جدید انجام دهید.</p>}
    {linked && <Button asChild variant="outline"><Link to={`/credit/facilities/${item.id}`}>جزئیات اعتبار</Link></Button>}
  </article>
}

function FacilityChoices({ items }: { items: Facility[] }) {
  const [selected, setSelected] = useState('')
  const focused = items.find(item => item.id === selected)
  return <section className="stack" aria-label="خطوط اعتباری شما">
    {items.length > 1 && <Select label="نمایش خط اعتباری" value={focused?.id ?? ''} onChange={event => setSelected(event.currentTarget.value)}>
      <option value="">همه خطوط این صفحه</option>
      {items.map((item, index) => <option key={item.id} value={item.id}>
        {types[item.facilityType] ?? 'خط اعتباری'} · {(index + 1).toLocaleString('fa-IR')} · {toman(item.creditLimitRial)}
      </option>)}
    </Select>}
    {(focused ? [focused] : items).map(item => <FacilityCard key={item.id} item={item} linked />)}
  </section>
}

function History({ facilityId }: { facilityId?: string }) {
  return <><PageHeader title="گردش اعتبار" />
    <Paged<Movement> path={`${root}/movements${facilityId ? `?facilityId=${facilityId}` : ''}`}>{items => items.length ? items.map(item => <Card key={item.id} className="between">
      <div><strong>{movementNames[item.movementType] ?? 'تغییر اعتبار'}</strong><p>{when(item.createdAtUtc)}</p></div><bdi>{toman(item.amountRial)}</bdi>
    </Card>) : <EmptyState title="گردش اعتباری ثبت نشده است">تغییرات اعتبار پس از ثبت در این بخش نمایش داده می‌شود.</EmptyState>}</Paged>
  </>
}

function FacilityDetail() {
  const { id } = useParams()
  if (!id || !/^[\da-f-]{36}$/i.test(id)) return <Alert>شناسه اعتبار معتبر نیست.</Alert>
  return <><PageHeader title="جزئیات اعتبار" /><Resource<Facility> path={`${root}/facilities/${id}`}>{item => <FacilityCard item={item} />}</Resource><History key={id} facilityId={id} /></>
}

function Home({ customer }: { customer: Customer }) {
  return <><PageHeader title="اعتبار" />
    <Card className="stack">
      <h2>چطور از اعتبارم استفاده کنم؟</h2>
      <p>از پذیرنده طرف قرارداد بخواهید سفارش شما را ثبت کند. لینک پرداخت یا کد QR را از پذیرنده بگیرید، وارد درگاه رای شوید و خط اعتباری خود را انتخاب کنید. پس از تأیید خرید، جزئیات سفارش و اقساط در حساب شما نمایش داده می‌شود.</p>
      <Button asChild><Link to="/stores">مشاهده فروشگاه‌های فعال</Link></Button>
      <Button asChild variant="outline"><Link to="/purchases">مشاهده خریدهای من</Link></Button>
    </Card>
    <Paged<Facility> path={`${root}/facilities`}>{items => items.length ? <FacilityChoices items={items} /> : <Card className="stack"><EmptyState title="هنوز خط اعتباری ندارید">پس از فعال‌سازی، جزئیات اعتبار شما اینجا نمایش داده می‌شود.</EmptyState><NextAction customer={customer} /></Card>}</Paged>
    <div className="row"><Button asChild><Link to="/credit/products">درخواست اعتبار</Link></Button><Button asChild variant="outline"><Link to="/credit/applications">درخواست‌های اعتبار</Link></Button><Button asChild variant="outline"><Link to="/credit/history">گردش اعتبار</Link></Button></div>
  </>
}

export function Credit({ customer }: { customer: Customer }) {
  return <section className="stack credit-area">
    <Link to="/credit">خانه اعتبار</Link>
    <Routes>
      <Route index element={<Home customer={customer} />} />
      <Route path="products" element={<><PageHeader title="طرح‌های اعتباری" /><NextAction customer={customer} /><Resource<Offer[]> path={`${root}/products`}>{offers => <OfferForm offers={offers} />}</Resource></>} />
      <Route path="applications" element={<Applications />} />
      <Route path="applications/:id" element={<ApplicationDetail />} />
      <Route path="facilities/:id" element={<FacilityDetail />} />
      <Route path="history" element={<History />} />
      <Route path="*" element={<Alert>صفحه اعتبار پیدا نشد.</Alert>} />
    </Routes>
  </section>
}
