import { Link, useNavigate } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { persianDigits } from '@ry/localization'
import { Alert, Button, Card, DateDisplay, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { api, me, message, usePrivate, type Application, type Customer } from './api'
import { KycFollowUps } from './KycFollowUps'
import { Progress, Status } from './Profile'

const explanations = {
  NotStarted: 'برای شروع، تصویر روی کارت ملی و پشت آن را آماده کنید.',
  Draft: 'پیش‌نویس شما ذخیره شده است. مدارک را بررسی و درخواست خود را ارسال کنید.',
  Submitted: 'درخواست شما ثبت شد و در صف بررسی است. نتیجه را از همین صفحه پیگیری کنید.',
  UnderReview: 'کارشناس در حال بررسی اطلاعات شماست. تا اعلام نتیجه نیازی به اقدام نیست.',
  ChangesRequested: 'پس از اصلاح موارد زیر، درخواست را دوباره ارسال کنید.',
  Rejected: 'درخواست شما تأیید نشد. پس از رفع موارد اعلام‌شده می‌توانید دوباره اقدام کنید.',
  Approved: 'بررسی دستی آزمایشی تکمیل شد. این نتیجه به معنای تأیید رسمی هویت یا دریافت اعتبار نیست.',
}

export function useApplicationAction(action: 'start' | 'submit') {
  const cache = useQueryClient()
  const navigate = useNavigate()
  return useMutation({
    mutationFn: () => api.post<Application>(`${me}/kyc${action === 'submit' ? '/submit' : ''}`),
    onSuccess: async () => {
      await cache.invalidateQueries({ queryKey: ['customer'] })
      navigate(action === 'start' ? '/documents' : '/kyc')
    },
  })
}

function History() {
  const history = usePrivate<Application[]>(`${me}/kyc/history`)
  if (history.isPending) return <Spinner />
  if (history.isError) return <ErrorState message={message(history.error)} retry={history.refetch} />
  return <section className="stack" data-testid="kyc-history">
    <h2>سوابق درخواست‌ها</h2>
    {history.data.filter(item => item.submittedAt).map(item => <Card className="stack" key={item.id}>
      <div className="between">
        <h3>درخواست شماره {persianDigits(String(item.applicationVersion))}</h3>
        <Status status={item.status} historical />
      </div>
      <div className="between">
        {item.submittedAt && <small>ارسال: <DateDisplay value={new Date(item.submittedAt)} /></small>}
        {item.decidedAt && <small>نتیجه: <DateDisplay value={new Date(item.decidedAt)} /></small>}
      </div>
      {item.customerVisibleMessage && <p>{item.customerVisibleMessage}</p>}
    </Card>)}
  </section>
}

export function Kyc({ customer }: { customer: Customer }) {
  const current = usePrivate<Application & { version: number }>(`${me}/kyc`)
  const start = useApplicationAction('start')
  if (current.isPending) return <Spinner />
  if (current.isError) return <ErrorState message={message(current.error)} retry={current.refetch} />
  const { id, status, version, customerVisibleMessage, applicationVersion, submittedAt } = current.data
  const incomplete = customer.onboarding.nextAction === 'CompleteProfile'
  const canStart = ['NotStarted', 'Rejected', 'ChangesRequested'].includes(status)
  return <>
    <PageHeader title="احراز هویت آزمایشی"><Status status={status} /></PageHeader>
    <Progress customer={{ ...customer, kycStatus: status }} />
    <Card className="stack">
      <h2>بررسی دستی اطلاعات</h2>
      <p>{incomplete ? 'ابتدا اطلاعات فردی خود را تکمیل کنید.' : explanations[status]}</p>
      {customerVisibleMessage && <Alert><span data-testid="customer-message">{customerVisibleMessage}</span></Alert>}
      {start.error && <Alert tone="danger">{message(start.error)}</Alert>}
      {incomplete ? <Button asChild><Link to="/profile/edit">تکمیل اطلاعات فردی</Link></Button> : canStart &&
        <Button data-testid="start-kyc" disabled={start.isPending} onClick={() => start.mutate()}>
          {start.isPending ? <Spinner /> : status === 'NotStarted' ? 'شروع احراز هویت' : 'شروع اصلاح و ارسال دوباره'}
        </Button>}
      {status !== 'NotStarted' && <Button asChild variant={status === 'Draft' ? 'primary' : 'outline'}><Link to="/documents">مدارک من</Link></Button>}
      {!incomplete && <Button variant="ghost" asChild><Link to="/profile/edit">مشاهده و ویرایش اطلاعات فردی</Link></Button>}
    </Card>
    {id && status !== 'NotStarted' && <KycFollowUps
      key={id}
      applicationId={id}
      version={version}
      canRequest={status === 'Submitted' || status === 'UnderReview'}
    />}
    {(submittedAt || applicationVersion > 1) && <History />}
  </>
}
