import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, Badge, Button, Card, DateDisplay, Dialog, EmptyState, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { api, me, message, usePrivate, type Customer } from './api'

const membershipsPath = `${me}/organizations`
const invitationsPath = `${me}/organization-invitations`

type Membership = {
  id: string
  organizationName: string
  organizationNumber: string
  employeeNumber: string
  membershipStatus: string
  linkingStatus: string
  programName: string | null
  employmentStartDate: string | null
  employmentEndDate: string | null
  version: number
}

const statusNames: Record<string, string> = {
  Active: 'فعال', Suspended: 'تعلیق‌شده', Terminated: 'پایان‌یافته', Pending: 'در انتظار بررسی',
  Draft: 'پیش‌نویس', Inactive: 'غیرفعال', Invited: 'دعوت‌شده', PendingVerification: 'در انتظار تأیید',
}

function MembershipFacts({ item }: { item: Membership }) {
  return <dl className="details">
    <div><dt>شماره سازمان</dt><dd><bdi dir="ltr">{item.organizationNumber}</bdi></dd></div>
    <div><dt>شماره کارمندی</dt><dd><bdi dir="ltr">{item.employeeNumber}</bdi></dd></div>
    <div><dt>وضعیت عضویت</dt><dd><Badge>{statusNames[item.membershipStatus] ?? 'نامشخص'}</Badge></dd></div>
    {item.programName && <div><dt>طرح سازمانی</dt><dd>{item.programName}</dd></div>}
    {item.employmentStartDate && <div><dt>آغاز همکاری</dt><dd><DateDisplay value={new Date(item.employmentStartDate)} /></dd></div>}
    {item.employmentEndDate && <div><dt>پایان همکاری</dt><dd><DateDisplay value={new Date(item.employmentEndDate)} /></dd></div>}
  </dl>
}

function InvitationAction({ item, action }: { item: Membership; action: 'confirm' | 'decline' | 'dispute' }) {
  const [open, setOpen] = useState(false)
  const cache = useQueryClient()
  const navigate = useNavigate()
  const confirm = action === 'confirm'
  const title = confirm ? 'تأیید عضویت' : action === 'decline' ? 'رد دعوت‌نامه' : 'گزارش مغایرت'
  const mutation = useMutation({
    mutationFn: () => api.post<Membership>(`${invitationsPath}/${encodeURIComponent(item.id)}/${action}`, { version: item.version }),
  })
  function submit() {
    mutation.mutate(undefined, {
      onSuccess: () => {
        setOpen(false)
        navigate('/organizations', { replace: true, state: { organizationResult: action } })
        void cache.invalidateQueries({ queryKey: ['customer', membershipsPath] })
        void cache.invalidateQueries({ queryKey: ['customer', invitationsPath] })
      },
    })
  }
  return <Dialog title={title} open={open} onOpenChange={next => { if (!mutation.isPending) { setOpen(next); mutation.reset() } }} trigger={<Button data-testid={`organization-${action}`} variant={confirm ? 'primary' : 'outline'}>{title}</Button>}>
    <div className="stack">
      <p>{confirm ? 'اگر شماره کارمندی و نام سازمان درست است، عضویت خود را تأیید کنید.' : action === 'decline' ? 'با رد دعوت‌نامه، این عضویت تأیید نمی‌شود و دعوت‌نامه از فهرست شما حذف خواهد شد.' : 'اگر این اطلاعات به شما تعلق ندارد، مغایرت را برای بررسی ثبت کنید.'}</p>
      {mutation.error && <Alert tone="danger">{message(mutation.error)}</Alert>}
      <Button data-testid="organization-submit" onClick={submit} disabled={mutation.isPending} variant={confirm ? 'primary' : 'danger'}>{title}</Button>
    </div>
  </Dialog>
}

export function Organizations({ customer }: { customer: Customer }) {
  const { id } = useParams()
  const { state } = useLocation()
  const memberships = usePrivate<Membership[]>(membershipsPath)
  const invitations = usePrivate<Membership[]>(invitationsPath)
  const eligible = customer.kycStatus === 'Approved' && customer.status === 'Active'
  const title = id ? 'جزئیات عضویت سازمانی' : 'سازمان‌های من'
  return <>
    <PageHeader title={title}><Button asChild variant="outline"><Link to={id ? '/organizations' : '/profile'}>بازگشت</Link></Button></PageHeader>
    {!id && state?.organizationResult === 'dispute' && <Alert tone="neutral">گزارش مغایرت برای بررسی ثبت شد.</Alert>}
    {!id && state?.organizationResult === 'decline' && <Alert tone="neutral">دعوت‌نامه رد شد.</Alert>}
    {!eligible && <Alert>برای مشاهده و بررسی دعوت‌نامه‌ها، احراز هویت خود را تکمیل کنید. شماره همراه تأییدشده و کد ملی باید با اطلاعات ثبت‌شده در سازمان مطابقت داشته باشند. <Link className="underline" to="/kyc">پیگیری احراز هویت</Link></Alert>}
    {memberships.isPending || invitations.isPending ? <Spinner /> : memberships.isError || invitations.isError ? <ErrorState message={message(memberships.error ?? invitations.error)} retry={() => Promise.all([memberships.refetch(), invitations.refetch()])} /> : id ? (() => {
      const invite = invitations.data.find(item => item.id === id)
      const item = invite ?? memberships.data.find(item => item.id === id)
      if (!item) return <EmptyState title="عضویت یا دعوت‌نامه در دسترس نیست">ممکن است وضعیت این دعوت‌نامه تغییر کرده باشد.</EmptyState>
      return <Card className="stack">
        <h2>{item.organizationName}</h2>
        <MembershipFacts item={item} />
        {invite ? <>
          <Badge tone="warning">در انتظار تأیید شما</Badge>
          {eligible && invite.linkingStatus === 'PendingCustomerConfirmation' && <div className="cards"><InvitationAction action="confirm" item={item} /><InvitationAction action="decline" item={item} /><InvitationAction action="dispute" item={item} /></div>}
        </> : <p>عضویت سازمانی شما ثبت شده است. تخصیص اعتبار پس از بررسی شرایط انجام خواهد شد.</p>}
      </Card>
    })() : <>
      <section className="stack" aria-label="دعوت‌نامه‌ها">
        <h2>دعوت‌نامه‌های عضویت</h2>
        {invitations.data.length ? invitations.data.map(item => <Card className="stack" key={item.id}>
          <div className="between"><h3>{item.organizationName}</h3><Badge tone="warning">در انتظار تأیید شما</Badge></div>
          <Button asChild variant="outline"><Link data-testid={`organization-membership-${item.id}`} to={`/organizations/${item.id}`}>بررسی دعوت‌نامه</Link></Button>
        </Card>) : <EmptyState title="دعوت‌نامه‌ای در انتظار تأیید نیست">دعوت‌نامه‌های تازه در این بخش نمایش داده می‌شوند.</EmptyState>}
      </section>
      <section className="stack" aria-label="عضویت‌ها">
        <h2>عضویت‌های ثبت‌شده و سوابق</h2>
        {memberships.data.length ? memberships.data.map(item => <Card className="stack" key={item.id}>
          <h3>{item.organizationName}</h3><MembershipFacts item={item} />
          <Button asChild variant="outline"><Link data-testid={`organization-membership-${item.id}`} to={`/organizations/${item.id}`}>جزئیات عضویت</Link></Button>
        </Card>) : <EmptyState title="عضویت سازمانی ثبت نشده است">پس از تأیید دعوت‌نامه، اطلاعات عضویت در این بخش نمایش داده می‌شود.</EmptyState>}
        {!!memberships.data.length && <Alert tone="neutral">عضویت سازمانی شما ثبت شده است. تخصیص اعتبار پس از بررسی شرایط انجام خواهد شد.</Alert>}
      </section>
    </>}
  </>
}
