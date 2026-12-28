import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, Route, Routes, useNavigate, useParams } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Building2, ChevronLeft, Wallet } from 'lucide-react'
import { Alert, Badge, Button, Card, Checkbox, EmptyState, ErrorState, PageHeader, Select, Spinner } from '@ry/ui'
import { jalali } from '@ry/localization'
import { api, me, message, usePrivate, type Customer } from './api'
import { toman } from './creditMoney'
import { creditOffersPath, offerHref, offerKey, type Offer } from './CreditOffers'

const root = `${me}/credit`
type ApplicationType = Offer['applicationType']
export type Application = {
  id: string; applicationNumber: string; applicationType: ApplicationType; status: string;
  submittedAtUtc: string | null; requestedAmountRial: string; approvedAmountRial: string | null; facilityId?: string;
  requiresMaximumEligibleAmount?: boolean;
  customerVisibleMessage: string | null; version: number;
  productId: string; productVersionId: string; organizationId?: string; employeeMembershipId?: string; organizationProgramId?: string;
}
type Page<T> = { items: T[]; total: number; pageSize: number }
export const statuses: Record<string, string> = {
  Draft: 'پیش‌نویس', Submitted: 'ثبت شده', UnderReview: 'در انتظار بررسی',
  InformationRequested: 'نیازمند اصلاح', PendingReview: 'در انتظار بررسی', Assessing: 'در حال ارزیابی', Cancelled: 'انصراف داده شده',
  Approved: 'تأیید شده', Rejected: 'رد شده', Withdrawn: 'انصراف داده شده',
  Activated: 'فعال‌سازی شده', Active: 'فعال', Suspended: 'معلق', Frozen: 'مسدود',
  Expired: 'منقضی', Closed: 'بسته', Inactive: 'غیرفعال', PendingActivation: 'در انتظار فعال‌سازی',
}
const types: Record<string, string> = { Individual: 'اعتبار شخصی', Corporate: 'اعتبار سازمانی', Welfare: 'اعتبار رفاهی' }
const when = (value: string | null) => value ? jalali(new Date(value)) : '—'
const reasons: Record<string, string> = {
  VERIFIED_KYC_REQUIRED: 'احراز هویت باید تأیید شود.', ORGANIZATION_MEMBERSHIP_REQUIRED: 'عضویت سازمانی را تکمیل و تأیید کنید.',
  ORGANIZATION_PROGRAM_INELIGIBLE: 'این طرح برای برنامه سازمانی شما در دسترس نیست.',
  CUSTOMER_SEGMENT_INELIGIBLE: 'این طرح برای نوع اعتبار انتخاب‌شده در دسترس نیست.',
  DUPLICATE_APPLICATION: 'از قبل درخواست بازی برای این طرح دارید.',
  CREDIT_CAPACITY_UNAVAILABLE: 'ظرفیت اعتباری فعلی به حداقل مبلغ این طرح نمی‌رسد.',
}

function Resource<T>({ path, children }: { path: string; children: (data: T, isFetching: boolean) => ReactNode }) {
  const query = usePrivate<T>(path)
  if (query.isPending) return <Spinner />
  if (query.isError) return <ErrorState message={message(query.error)} retry={query.refetch} />
  return children(query.data, query.isFetching)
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

function maximumEligible(offer: Offer) {
  const amount = offer.maximumEligibleAmountRial
  return offer.eligible && amount && /^[1-9]\d{0,18}$/.test(amount) ? amount : null
}

function TermsFacts({ offer }: { offer: Offer }) {
  const amount = maximumEligible(offer)
  return <dl className="credit-facts">
    <div><dt>تعداد اقساط</dt><dd>{offer.installmentCount.toLocaleString('fa-IR')}</dd></div>
    <div><dt>پیش‌پرداخت</dt><dd>{(offer.initialPaymentBasisPoints / 10000).toLocaleString('fa-IR', { style: 'percent', maximumFractionDigits: 2 })}</dd></div>
    <div><dt>حداقل سقف طرح</dt><dd>{toman(offer.minimumCreditLimitRial)}</dd></div>
    {amount && <div><dt>حداکثر مبلغ قابل درخواست</dt><dd data-testid="credit-amount" data-rial={amount}>{toman(amount)}</dd></div>}
  </dl>
}

function OfferAvailability({ offer }: { offer: Offer }) {
  if (maximumEligible(offer)) return null
  return offer.reasonCodes.length
    ? <ul>{offer.reasonCodes.map(code => <li key={code}>{reasons[code] ?? 'شرایط این طرح در حال حاضر فراهم نیست.'}</li>)}</ul>
    : <Alert>در حال حاضر امکان درخواست اعتبار برای این طرح وجود ندارد.</Alert>
}

function OfferList({ offers }: { offers: Offer[] }) {
  const [type, setType] = useState<ApplicationType>('Individual')
  const [organization, setOrganization] = useState('')
  const organizations = new Map(offers.filter(offer => offer.applicationType === 'Corporate' && offer.organizationId).map(offer => [offer.organizationId!, offer.organizationName ?? offer.organizationId!]))
  const visible = offers.filter(offer => offer.applicationType === type && (!organization || offer.organizationId === organization))
  return <>
    <Card className="application-filter stack">
      <h2>نوع اعتبار و طرح را انتخاب کنید</h2>
      <div className="field-grid">
        <Select label="انتخاب نوع اعتبار" value={type} onChange={event => { setType(event.target.value as ApplicationType); setOrganization('') }}>
          <option value="Individual">اعتبار شخصی</option><option value="Corporate">اعتبار سازمانی</option>
        </Select>
        {type === 'Corporate' && organizations.size > 0 && <Select label="انتخاب سازمان" value={organization} onChange={event => setOrganization(event.target.value)}>
          <option value="">همه سازمان‌ها</option>{[...organizations].map(([id, name]) => <option key={id} value={id}>{name}</option>)}
        </Select>}
      </div>
    </Card>
    {!visible.length && <EmptyState title="طرحی برای این نوع اعتبار پیدا نشد">نوع اعتبار را تغییر دهید یا عضویت سازمانی خود را بررسی کنید.</EmptyState>}
    <div className="credit-grid" role="group" aria-label="انتخاب طرح">
      {visible.map(offer => <Card className="offer-card stack" key={offerKey(offer)}>
        <div className="between"><h2>{offer.displayName}</h2><Badge tone={maximumEligible(offer) ? 'success' : 'warning'}>{maximumEligible(offer) ? 'قابل درخواست' : 'در حال حاضر غیرقابل درخواست'}</Badge></div>
        {offer.description && <p>{offer.description}</p>}
        {offer.organizationName && <p>{offer.organizationName}</p>}
        <TermsFacts offer={offer} />
        <OfferAvailability offer={offer} />
        {maximumEligible(offer)
          ? <Button asChild variant="outline"><Link data-testid={`credit-product-${offer.productVersionId}`} to={offerHref(offer)}>انتخاب طرح</Link></Button>
          : <Button variant="outline" data-testid={`credit-product-${offer.productVersionId}`} disabled>انتخاب طرح</Button>}
      </Card>)}
    </div>
  </>
}

function draftInput({ productId, productVersionId, applicationType, organizationId, employeeMembershipId, organizationProgramId }: Offer | Application, requestedAmountRial: string) {
  return { productId, productVersionId, applicationType, organizationId, employeeMembershipId, organizationProgramId, requestedAmountRial, requireMaximumEligibleAmount: true }
}

function SelectedOffer({ offer, checking }: { offer: Offer; checking: boolean }) {
  const query = useQueryClient()
  const navigate = useNavigate()
  const heading = useRef<HTMLHeadingElement>(null)
  const amount = maximumEligible(offer)
  const create = useMutation({
    mutationFn: (requested: string) => api.post<Application>(`${root}/applications`, draftInput(offer, requested)),
    onSuccess: async result => { await query.invalidateQueries({ queryKey: ['customer'] }); navigate(`/credit/applications/${result.id}`) },
    onError: () => query.invalidateQueries({ queryKey: ['customer', creditOffersPath] }),
  })
  useEffect(() => { heading.current?.focus() }, [])
  return <Card className="stack application-amount">
    <h2 ref={heading} tabIndex={-1}>{offer.displayName}</h2>
    {offer.organizationName && <p>{offer.organizationName}</p>}
    {offer.description && <p>{offer.description}</p>}
    <TermsFacts offer={offer} />
    <OfferAvailability offer={offer} />
    {amount && <>
      <p>درخواست با حداکثر مبلغ قابل درخواست فعلی آغاز می‌شود. ذخیره پیش‌نویس به معنی ارسال درخواست یا تخصیص اعتبار نیست.</p>
      <Button data-testid="credit-save-draft" disabled={checking || create.isPending} onClick={() => create.mutate(amount)}>ذخیره پیش‌نویس</Button>
    </>}
    {create.isError && <Alert tone="danger">{message(create.error)}</Alert>}
  </Card>
}

function OfferDetail() {
  const { offerKey: selectedKey } = useParams()
  return <><PageHeader title="درخواست اعتبار" /><Link to="/credit/products">بازگشت به طرح‌های اعتبار</Link>
    <Resource<Offer[]> path={creditOffersPath}>{(offers, checking) => {
      const offer = offers.find(candidate => offerKey(candidate) === selectedKey)
      return offer ? <SelectedOffer key={offerKey(offer)} offer={offer} checking={checking} /> : <Alert>این طرح در فهرست فعلی در دسترس نیست.</Alert>
    }}</Resource>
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
  const [acceptedQuote, setAcceptedQuote] = useState<string | null>(null)
  const [saved, setSaved] = useState('')
  const path = `${root}/applications/${item.id}`
  const action = useMutation({
    mutationFn: ({ suffix, body }: { suffix?: string; body: object }) => suffix ? api.post<Application>(`${path}/${suffix}`, body) : api.put<Application>(path, body),
    onSuccess: async (_, variables) => {
      setSaved(variables.suffix === 'submit' ? 'درخواست اعتبار ثبت شد.' : variables.suffix === 'withdraw' ? 'انصراف ثبت شد.' : 'مبلغ جدید در پیش‌نویس ذخیره شد.')
      await query.invalidateQueries({ queryKey: ['customer'] })
    },
    onError: async () => {
      await query.invalidateQueries({ queryKey: ['customer', path] })
      await query.invalidateQueries({ queryKey: ['customer', `${path}/offer`] })
    },
  })
  const correct = item.status === 'InformationRequested'
  const draft = item.status === 'Draft'
  const canSubmit = draft || correct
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
      {correct && <p>پس از رفع موارد اعلام‌شده، می‌توانید درخواست را با همان مبلغ دوباره ارسال کنید.</p>}
      {item.facilityId && <Link to={`/credit/facilities/${item.facilityId}`}>مشاهده اعتبار فعال‌شده</Link>}
    </Card>
    {canSubmit && <Card className="stack">
      <h2>شرایط را بررسی و درخواست را ارسال کنید</h2>
      <Resource<Offer> path={`${path}/offer`}>{(offer, checking) => {
        const maximum = maximumEligible(offer)
        const needsUpdate = draft && item.requiresMaximumEligibleAmount && maximum !== null && maximum !== item.requestedAmountRial
        const allowed = maximum !== null && !needsUpdate && BigInt(item.requestedAmountRial) >= BigInt(offer.minimumCreditLimitRial) && BigInt(item.requestedAmountRial) <= BigInt(maximum)
        const quote = allowed ? `${item.version}:${item.requestedAmountRial}:${maximum}` : null
        const accept = quote !== null && acceptedQuote === quote
        return <>
          <h3>{offer.displayName}</h3><TermsFacts offer={offer} /><OfferAvailability offer={offer} />
          <p>ثبت درخواست به معنی تخصیص اعتبار یا ایجاد بدهی نیست.</p>
          {needsUpdate && <><Alert>مبلغ پیش‌نویس با حداکثر مبلغ فعلی متفاوت است. پیش از ارسال، مبلغ پیش‌نویس را به‌روز کنید.</Alert>
            <Button data-testid="credit-update-draft" variant="outline" disabled={checking || action.isPending} onClick={() => {
              setAcceptedQuote(null)
              action.mutate({ body: { ...draftInput(item, maximum), version: item.version } })
            }}>به‌روزرسانی مبلغ پیش‌نویس</Button></>}
          {maximum && !allowed && !needsUpdate && <Alert>مبلغ این درخواست دیگر در محدوده مجاز نیست. می‌توانید از این درخواست انصراف دهید.</Alert>}
          <Checkbox label="شرایط طرح و مبلغ درخواستی را تأیید می‌کنم." checked={accept} disabled={checking || !allowed || action.isPending} onChange={event => setAcceptedQuote(event.target.checked ? quote : null)} data-testid="credit-accept-terms" />
          <Button data-testid="credit-submit" disabled={checking || !accept || action.isPending} onClick={() => {
            if (!accept || action.isPending) return
            setAcceptedQuote(null)
            action.mutate({ suffix: 'submit', body: { version: item.version, acceptTerms: true, requireCurrentEligibility: true } })
          }}>تأیید درخواست</Button>
        </>
      }}</Resource>
    </Card>}
    {(canSubmit || item.status === 'Submitted') && <Button variant="outline" disabled={action.isPending} onClick={() => action.mutate({ suffix: 'withdraw', body: { version: item.version } })}>انصراف از درخواست</Button>}
    {saved && <p role="status">{saved}</p>}
    {action.isError && <Alert tone="danger">{message(action.error)}</Alert>}
  </>
}

function ApplicationDetail() {
  const { id } = useParams()
  if (!id || !/^[\da-f-]{36}$/i.test(id)) return <Alert>شناسه درخواست معتبر نیست.</Alert>
  return <Resource<Application> path={`${root}/applications/${id}`}>{item => <ApplicationRecord key={item.id} item={item} />}</Resource>
}

export type Facility = { id: string; facilityType: string; status: string; sourceApplicationId?: string; organizationId?: string | null; expiresAtUtc: string | null; creditLimitRial: string; spendableRial: string; utilizedAmountRial: string; reservedAmountRial: string; blockedAmountRial: string }
export function CreditOrganization({ id }: { id: string }) {
  const memberships = usePrivate<{ organizationId: string; organizationName: string }[]>(`${me}/organizations`)
  const name = memberships.data?.find(item => item.organizationId === id)?.organizationName
  return name ? <p>{name}</p> : null
}
type Movement = { id: string; movementType: string; amountRial: string; createdAtUtc: string }
const movementNames: Record<string, string> = {
  LimitIncreased: 'افزایش سقف اعتبار', LimitDecreased: 'کاهش سقف اعتبار', Reserved: 'رزرو اعتبار', Released: 'آزادسازی اعتبار',
  Captured: 'مصرف اعتبار', Restored: 'بازگشت اعتبار', Blocked: 'مسدودی اعتبار', Unblocked: 'رفع مسدودی اعتبار', Expired: 'انقضای رزرو',
}
export function FacilityCard({ item, linked, compact }: { item: Facility; linked?: boolean; compact?: boolean }) {
  const restricted = item.status !== 'Active'
  const Icon = item.facilityType === 'Corporate' ? Building2 : Wallet
  return <article className="credit-card stack" data-facility-type={item.facilityType} data-testid={`credit-facility-${item.id}`} data-status={item.status}>
    <div className="between"><span className="credit-mark"><Icon aria-hidden="true" /> خانه اعتبار</span><Badge tone={restricted ? 'warning' : 'success'}>{statuses[item.status] ?? 'وضعیت نامشخص'}</Badge></div>
    <h2>{types[item.facilityType] ?? 'خط اعتباری'}</h2>
    {item.organizationId && <CreditOrganization id={item.organizationId} />}
    <div className="facility-balance"><span>اعتبار قابل استفاده</span><strong className="credit-balance" data-testid="credit-available" data-rial={item.spendableRial}>{toman(item.spendableRial)}</strong></div>
    <dl className="credit-facts">
      <div><dt>سقف اعتبار</dt><dd data-testid="credit-limit" data-rial={item.creditLimitRial}>{toman(item.creditLimitRial)}</dd></div>
      <div><dt>اعتبار مصرف‌شده</dt><dd data-testid="credit-used" data-rial={item.utilizedAmountRial}>{toman(item.utilizedAmountRial)}</dd></div>
      {!compact && <div><dt>اعتبار رزروشده</dt><dd data-testid="credit-reserved" data-rial={item.reservedAmountRial}>{toman(item.reservedAmountRial)}</dd></div>}
      {!compact && <div><dt>اعتبار مسدودشده</dt><dd data-testid="credit-blocked" data-rial={item.blockedAmountRial}>{toman(item.blockedAmountRial)}</dd></div>}
      {item.expiresAtUtc && <div><dt>پایان اعتبار</dt><dd>{when(item.expiresAtUtc)}</dd></div>}
    </dl>
    {restricted && <p>با این خط اعتباری فعلاً نمی‌توانید خرید جدید انجام دهید.</p>}
    {linked && <Button asChild variant="outline"><Link to={`/credit/facilities/${item.id}`}>جزئیات اعتبار</Link></Button>}
    {compact && <Link className="credit-card-target" to={`/credit/facilities/${item.id}`} aria-label={`جزئیات ${types[item.facilityType] ?? 'خط اعتباری'}، ${statuses[item.status] ?? 'وضعیت نامشخص'}`}>جزئیات اعتبار <ChevronLeft size={16} aria-hidden="true" /></Link>}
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
    <div className="credit-grid" data-single={Boolean(focused) || items.length === 1}>
      {(focused ? [focused] : items).map(item => <FacilityCard key={item.id} item={item} linked />)}
    </div>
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
    <Paged<Facility> path={`${root}/facilities`}>{items => items.length ? <FacilityChoices items={items} /> : <Card className="stack"><EmptyState title="هنوز خط اعتباری ندارید">پس از فعال‌سازی، جزئیات اعتبار شما اینجا نمایش داده می‌شود.</EmptyState><NextAction customer={customer} /></Card>}</Paged>
    <div className="row"><Button asChild><Link to="/credit/products">درخواست اعتبار</Link></Button><Button asChild variant="outline"><Link to="/credit/applications">درخواست‌های اعتبار</Link></Button><Button asChild variant="outline"><Link to="/credit/history">گردش اعتبار</Link></Button></div>
    <Card className="stack">
      <h2>چطور از اعتبارم استفاده کنم؟</h2>
      <p>از پذیرنده طرف قرارداد بخواهید سفارش شما را ثبت کند. لینک پرداخت یا کد QR را از پذیرنده بگیرید، وارد درگاه خانه اعتبار شوید و خط اعتباری خود را انتخاب کنید. پس از تأیید خرید، جزئیات سفارش و اقساط در حساب شما نمایش داده می‌شود.</p>
      <Button asChild><Link to="/stores">مشاهده فروشگاه‌های فعال</Link></Button>
      <Button asChild variant="outline"><Link to="/purchases">مشاهده خریدهای من</Link></Button>
    </Card>
  </>
}

export function Credit({ customer }: { customer: Customer }) {
  return <section className="stack credit-area">
    <Link to="/credit">خانه اعتبار</Link>
    <Routes>
      <Route index element={<Home customer={customer} />} />
      <Route path="products" element={<><PageHeader title="درخواست اعتبار" /><NextAction customer={customer} /><Resource<Offer[]> path={creditOffersPath}>{offers => <OfferList offers={offers} />}</Resource></>} />
      <Route path="products/:offerKey" element={<OfferDetail />} />
      <Route path="applications" element={<Applications />} />
      <Route path="applications/:id" element={<ApplicationDetail />} />
      <Route path="facilities/:id" element={<FacilityDetail />} />
      <Route path="history" element={<History />} />
      <Route path="*" element={<Alert>صفحه اعتبار پیدا نشد.</Alert>} />
    </Routes>
  </section>
}
