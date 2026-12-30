import { Link } from 'react-router'
import { useMutation } from '@tanstack/react-query'
import { Bell, Check, ChevronLeft, Headset, Info, LogOut, MonitorSmartphone, ShieldCheck, ShoppingBag } from 'lucide-react'
import { jalali, persianDigits } from '@ry/localization'
import { Alert, Badge, Button, Card, DateDisplay, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { api, auth, message, usePrivate, type Customer, type KycStatus, type NextAction, type Session } from './api'
import { maskedMobile } from './Login'

const states = {
  NotStarted: ['شروع نشده', 'neutral'],
  Draft: ['پیش‌نویس', 'neutral'],
  Submitted: ['ارسال شده', 'warning'],
  UnderReview: ['در حال بررسی', 'warning'],
  Approved: ['تأیید شده (آزمایشی)', 'success'],
  Rejected: ['رد شده', 'danger'],
  ChangesRequested: ['نیاز به اصلاح', 'warning'],
} as const
const steps = ['تأیید همراه', 'اطلاعات فردی', 'مدارک', 'ارسال', 'بررسی', 'نتیجه']
const actions: Record<NextAction, [number, string, string]> = {
  CompleteProfile: [2, 'تکمیل اطلاعات فردی', '/profile/edit'],
  StartKyc: [3, 'شروع احراز هویت', '/kyc'],
  UploadDocuments: [3, 'بارگذاری مدارک', '/documents'],
  Submit: [4, 'ارسال درخواست احراز هویت', '/documents'],
  WaitForReview: [5, 'پیگیری درخواست', '/kyc'],
  Revise: [6, 'مشاهده نتیجه و اصلاح درخواست', '/kyc'],
  Completed: [6, 'مشاهده نتیجه احراز هویت', '/kyc'],
}
const nextInstructions: Record<NextAction, string> = {
  CompleteProfile: 'ابتدا اطلاعات فردی را تکمیل کنید. سپس می‌توانید مدارک را بارگذاری کنید.',
  StartKyc: 'تصویر روی کارت ملی و پشت آن را آماده کنید تا درخواست بررسی را شروع کنید.',
  UploadDocuments: 'تصویر خوانای روی کارت ملی و پشت آن را بارگذاری کنید.',
  Submit: 'مدارک را مرور و درخواست بررسی را ارسال کنید.',
  WaitForReview: 'درخواست شما در صف بررسی یا در حال بررسی است. تا اعلام نتیجه نیازی به اقدام نیست.',
  Revise: 'نتیجه بررسی را بخوانید تا بدانید چه مواردی را باید اصلاح کنید.',
  Completed: 'نتیجه بررسی آزمایشی در حساب شما ثبت شده است.',
}

export function Status({ status, historical }: { status: KycStatus; historical?: boolean }) {
  const [label, tone] = states[status]
  return <Badge tone={tone}><span data-testid={historical ? undefined : 'kyc-status'} data-status={status}>{label}</span></Badge>
}

export function Progress({ customer }: { customer: Customer }) {
  const [current] = actions[customer.onboarding.nextAction]
  return <ol aria-label="مراحل احراز هویت" className="steps">
    {steps.map((label, index) => {
      const done = index < current - 1 || customer.kycStatus === 'Approved'
      return <li key={label} aria-current={index === current - 1 ? 'step' : undefined} className={done ? 'done' : ''}>
        <span>{done ? <Check size={16} aria-label="انجام شد" /> : persianDigits(String(index + 1))}</span>{label}
      </li>
    })}
  </ol>
}

function CustomerNumber({ customer }: { customer: Customer }) {
  return <span>شماره مشتری: <bdi dir="ltr" data-testid="customer-number">{customer.customerNumber}</bdi></span>
}

export function Dashboard({ customer }: { customer: Customer }) {
  const { percentage, nextAction } = customer.onboarding
  const [, label] = actions[nextAction]
  const verified = customer.kycStatus === 'Approved'
  return <>
    <section className="banner customer-greeting stack">
      <p className="access-eyebrow">حساب من</p>
      <h1>{customer.firstName ? `سلام ${customer.firstName} ${customer.lastName ?? ''}` : 'به خانه اعتبار خوش آمدید'}</h1>
      <div className="between"><CustomerNumber customer={customer} /><bdi dir="ltr">{maskedMobile(customer.mobile)}</bdi></div>
    </section>
    {!verified && <Link data-testid="home-kyc-banner" to="/profile" className="panel kyc-home stack">
      <div className="between"><h2>احراز هویت</h2><Status status={customer.kycStatus} /></div>
      <div className="stack">
        <div className="between"><span id="completion-label">تکمیل اطلاعات پروفایل</span>{persianDigits(String(percentage))}٪</div>
        <progress aria-labelledby="completion-label" value={percentage} max={100} />
      </div>
      <div className="between"><strong>{label}</strong><ChevronLeft size={18} aria-hidden="true" /></div>
    </Link>}
  </>
}

export function QuickServices() {
  return <section className="stack" aria-labelledby="quick-services-title">
    <h2 id="quick-services-title">خدمات سریع</h2>
    <div className="services">
      <Link to="/purchases" className="panel quick-service"><ShoppingBag size={20} aria-hidden="true" /><span>خریدهای من</span><ChevronLeft size={16} aria-hidden="true" /></Link>
      <Link to="/notifications" className="panel quick-service"><Bell size={20} aria-hidden="true" /><span>اعلان‌ها</span><ChevronLeft size={16} aria-hidden="true" /></Link>
    </div>
  </section>
}

type Logout = { onLogout: () => void }
function Exit({ onLogout }: Logout) {
  const exit = useMutation({ mutationFn: (all: boolean) => api.post<void>(`${auth}/${all ? 'logout-all' : 'logout'}`), onSuccess: onLogout })
  return <>
    {exit.error && <Alert tone="danger">{message(exit.error)}</Alert>}
    <div className="cards">
      <Button data-testid="logout" variant="outline" disabled={exit.isPending} onClick={() => exit.mutate(false)}><LogOut size={18} />خروج از حساب</Button>
      <Button data-testid="logout-all" variant="danger" disabled={exit.isPending} onClick={() => exit.mutate(true)}>خروج از همه دستگاه‌ها</Button>
    </div>
  </>
}

export function Profile({ customer, onLogout }: Logout & { customer: Customer }) {
  const { nextAction } = customer.onboarding
  const [, nextLabel, nextPath] = actions[nextAction]
  const fields = {
    'شماره همراه تأییدشده': persianDigits(customer.mobile),
    'نام و نام خانوادگی': [customer.firstName, customer.lastName].filter(Boolean).join(' '),
    'کد ملی': customer.nationalId && persianDigits(customer.nationalId),
    'تاریخ تولد': customer.birthDate && jalali(new Date(customer.birthDate)),
    'ایمیل': customer.email,
    'استان': customer.province,
    'شهر': customer.city,
    'کد پستی': customer.postalCode && persianDigits(customer.postalCode),
    'نشانی': customer.address,
  }
  return <>
    <PageHeader title="پروفایل"><Status status={customer.kycStatus} /></PageHeader>
    {customer.kycStatus !== 'Approved' && <Card className="stack">
      <h2>مراحل احراز هویت</h2>
      <Progress customer={customer} />
      <p>{nextInstructions[nextAction]}</p>
      <div><Button asChild><Link data-testid="next-action" to={nextPath}>{nextLabel}</Link></Button></div>
    </Card>}
    <Card className="stack">
      <div className="between"><CustomerNumber customer={customer} /><Button variant="outline" asChild><Link to="/profile/edit">ویرایش اطلاعات</Link></Button></div>
      <dl className="details">{Object.entries(fields).map(([field, value]) => <div key={field}>
        <dt>{field}</dt><dd><bdi dir={field === 'شماره همراه تأییدشده' || field === 'کد ملی' ? 'ltr' : 'auto'}>{value || 'ثبت نشده'}</bdi></dd>
      </div>)}</dl>
    </Card>
    <div className="cards">
      <Button asChild variant="outline"><Link to="/kyc"><ShieldCheck size={20} />وضعیت احراز هویت</Link></Button>
      <Button asChild variant="outline"><Link to="/documents">مدارک من</Link></Button>
      <Button asChild variant="outline"><Link to="/organizations" data-testid="customer-organizations">سازمان‌های من</Link></Button>
      <Button asChild variant="outline"><Link to="/sessions"><MonitorSmartphone size={20} />نشست‌های فعال</Link></Button>
      <Button asChild variant="outline"><Link to="/profile/support"><Headset size={20} aria-hidden="true" />پشتیبانی</Link></Button>
      <Button asChild variant="outline"><Link to="/info"><Info size={20} aria-hidden="true" />درباره برنامه</Link></Button>
    </div>
    <Exit onLogout={onLogout} />
  </>
}

export function Sessions({ onLogout }: Logout) {
  const sessions = usePrivate<Session[]>(`${auth}/sessions`)
  const revoke = useMutation({
    mutationFn: (id: string) => api.delete<void>(`${auth}/sessions/${id}`),
    onSuccess: () => sessions.refetch(),
  })
  if (sessions.isPending) return <Spinner />
  if (sessions.isError) return <ErrorState message={message(sessions.error)} retry={sessions.refetch} />
  return <>
    <PageHeader title="نشست‌های فعال" />
    <p>اگر دستگاهی را نمی‌شناسید، دسترسی آن را قطع کنید.</p>
    {revoke.error && <Alert tone="danger">{message(revoke.error)}</Alert>}
    {sessions.data.map(item => <Card key={item.id} className="stack">
      <div className="between"><h2>{item.device === 'Mobile' ? 'تلفن همراه' : 'مرورگر وب'}</h2>
        {item.current ? <Badge tone="success"><span data-testid="current-session">این دستگاه</span></Badge> :
          <Button variant="outline" disabled={revoke.isPending} onClick={() => revoke.mutate(item.id)}>قطع دسترسی</Button>}
      </div>
      <div className="between"><bdi dir="ltr">{item.ipAddress}</bdi><p>آخرین فعالیت: <DateDisplay value={new Date(item.lastSeenAt)} /></p></div>
    </Card>)}
    <Exit onLogout={onLogout} />
  </>
}
