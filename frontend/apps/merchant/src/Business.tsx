import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, Button, Card, DateDisplay, Dialog, EmptyState, Input, Select, Textarea } from '@ry/ui'
import { latinDigits, persianDigits } from '@ry/localization'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { api, can, merchantPath, message, useMerchant, useMerchantQuery, type Branch, type Contract, type MerchantDocument, type Profile, type Terminal } from './api'
import { Code, Facts, label, QueryView, Status } from './Details'
import { ContractTerms } from './Operations'
import { SalesOverview } from './SalesOverview'

export function Dashboard() {
  const membership = useMerchant()
  const profile = useMerchantQuery<Profile>('me', can(membership, 'profile.read'))
  const branches = useMerchantQuery<Branch[]>('branches', can(membership, 'branches.read'))
  const terminals = useMerchantQuery<Terminal[]>('terminals', can(membership, 'terminals.read'))
  const contracts = useMerchantQuery<Contract[]>('contracts', can(membership, 'contracts.read'))
  const active = contracts.data?.find(item => item.status === 'Active')
  return <>
    <section className="banner stack" data-testid="merchant-dashboard">
      <h2>{membership.displayName}</h2><p>شماره پذیرنده: <Code>{membership.merchantNumber}</Code></p>
      {membership.merchantStatus === 'Active' && ['MerchantOwner', 'MerchantManager', 'BranchManager', 'Cashier'].includes(membership.role) &&
        <div><Button asChild><Link to="/links">ایجاد سفارش جدید</Link></Button></div>}
      {can(membership, 'profile.read') && <QueryView query={profile}>{item => <div className="row"><span>وضعیت پذیرنده: <Status value={item.status} /></span><span>وضعیت احراز: <Status value={item.verificationStatus} /></span></div>}</QueryView>}
    </section>
    <SalesOverview />
    <div className="cards">
      {can(membership, 'branches.read') && <Card className="stack"><h2>شعب در دسترس</h2><QueryView query={branches}>{items => <strong data-testid="merchant-branch-count">{persianDigits(String(items.length))}</strong>}</QueryView><Link to="/branches" className="underline">مشاهده شعب</Link></Card>}
      {can(membership, 'terminals.read') && <Card className="stack"><h2>ترمینال‌های در دسترس</h2><QueryView query={terminals}>{items => <strong data-testid="merchant-terminal-count">{persianDigits(String(items.length))}</strong>}</QueryView><Link to="/terminals" className="underline">مشاهده ترمینال‌ها</Link></Card>}
    </div>
    {can(membership, 'contracts.read') && <Card className="stack"><h2>قرارداد فعال</h2><QueryView query={contracts}>{() => active ? <><p>شماره قرارداد: <Code>{active.contractNumber}</Code></p><ContractTerms item={active} /><Link to="/contracts" className="underline">سوابق قراردادها</Link></> : <EmptyState title="قرارداد فعالی ثبت نشده است">پس از فعال‌سازی، شرایط کارمزد و زمان‌بندی تسویه در این بخش نمایش داده می‌شود.</EmptyState>}</QueryView></Card>}
    {profile.data && profile.data.status !== 'Active' && <Alert>
      {profile.data.status === 'Suspended' ? 'فعالیت پذیرنده تعلیق شده است. برای پیگیری با پشتیبانی تماس بگیرید.' : profile.data.verificationStatus === 'Approved' ? 'مدارک تأیید شده‌اند. برای تکمیل فعال‌سازی با پشتیبانی تماس بگیرید.' : 'برای تکمیل پذیرندگی، اطلاعات کسب‌وکار و مدارک لازم را بررسی کنید.'}
      {' '}<Link to="/profile" className="underline">اطلاعات و مدارک</Link>
    </Alert>}
  </>
}

const profileSchema = z.object({
  displayName: z.string().trim().min(1, 'نام نمایشی الزامی است.').max(150),
  contactMobile: z.string().trim().max(30), contactPhone: z.string().trim().max(30),
  email: z.string().trim().max(150).refine(value => !value || z.email().safeParse(value).success, 'نشانی ایمیل معتبر نیست.'),
  website: z.string().trim().max(250), province: z.string().trim().min(1, 'استان الزامی است.').max(100),
  city: z.string().trim().min(1, 'شهر الزامی است.').max(100), postalCode: z.string().trim().max(10),
  address: z.string().trim().min(1, 'نشانی الزامی است.').max(300),
})

function EditBusiness({ profile }: { profile: Profile }) {
  const { merchantId } = useMerchant()
  const cache = useQueryClient()
  const [open, setOpen] = useState(false)
  const form = useForm({ resolver: zodResolver(profileSchema), defaultValues: {
    displayName: profile.displayName, contactMobile: profile.contactMobile ?? '', contactPhone: profile.contactPhone ?? '', email: profile.email ?? '', website: profile.website ?? '',
    province: profile.province, city: profile.city, postalCode: profile.postalCode ?? '', address: profile.address,
  } })
  const save = useMutation({ mutationFn: (data: z.infer<typeof profileSchema>) => api.put(merchantPath(merchantId, 'me'), { ...data, contactMobile: latinDigits(data.contactMobile), contactPhone: latinDigits(data.contactPhone), postalCode: latinDigits(data.postalCode), version: profile.version }), onSuccess: () => { setOpen(false); void cache.invalidateQueries() } })
  const { register, formState: { errors } } = form
  return <Dialog title="ویرایش اطلاعات کسب‌وکار" open={open} onOpenChange={next => { if (!save.isPending) { setOpen(next); form.reset(); save.reset() } }} trigger={<Button data-testid="merchant-profile-edit">ویرایش اطلاعات مجاز</Button>}>
    <form className="stack" onSubmit={form.handleSubmit(values => save.mutate(values))}>
      <Input label="نام نمایشی" maxLength={150} error={errors.displayName?.message} {...register('displayName')} />
      <Input label="همراه تماس" type="tel" dir="ltr" maxLength={30} {...register('contactMobile')} />
      <Input label="تلفن تماس" type="tel" dir="ltr" maxLength={30} {...register('contactPhone')} />
      <Input label="ایمیل" dir="ltr" type="email" maxLength={150} error={errors.email?.message} {...register('email')} />
      <Input label="وب‌سایت" dir="ltr" maxLength={250} {...register('website')} />
      <Input label="استان" maxLength={100} error={errors.province?.message} {...register('province')} />
      <Input label="شهر" maxLength={100} error={errors.city?.message} {...register('city')} />
      <Input label="کد پستی" dir="ltr" inputMode="numeric" maxLength={10} {...register('postalCode')} />
      <Textarea label="نشانی" maxLength={300} error={errors.address?.message} {...register('address')} />
      {save.error && <Alert tone="danger">{message(save.error)}</Alert>}
      <Button type="submit" disabled={save.isPending}>ذخیره</Button>
    </form>
  </Dialog>
}

const documentTypes = {
  BusinessLicense: 'مجوز کسب‌وکار', RegistrationDocument: 'مدرک ثبت شرکت', RepresentativeIdentityDocument: 'مدرک هویتی نماینده',
  MerchantAgreement: 'قرارداد پذیرندگی', SettlementAccountEvidence: 'مدرک حساب تسویه', Logo: 'نشان تجاری',
}

function Preview({ item }: { item: MerchantDocument }) {
  const { merchantId } = useMerchant()
  const [open, setOpen] = useState(false)
  return <Dialog title="نمایش مدرک" open={open} onOpenChange={setOpen} trigger={<Button variant="outline">نمایش مدرک</Button>}>
    {open && <PrivateImage path={merchantPath(merchantId, `documents/${item.id}`)} />}
  </Dialog>
}

function PrivateImage({ path }: { path: string }) {
  const [image, setImage] = useState('')
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    const abort = new AbortController()
    let url = ''
    void api.blob(path, abort.signal).then(blob => {
      if (abort.signal.aborted) return
      if (!['image/png', 'image/jpeg'].includes(blob.type)) { setFailed(true); return }
      url = URL.createObjectURL(blob)
      setImage(url)
    }).catch(() => { if (!abort.signal.aborted) setFailed(true) })
    return () => { abort.abort(); if (url) URL.revokeObjectURL(url) }
  }, [path])
  return failed ? <Alert tone="danger">نمایش تصویر ممکن نیست.</Alert> : image ? <img className="merchant-document" alt="تصویر مدرک ثبت‌شده" src={image} /> : <p role="status">در حال دریافت تصویر…</p>
}

function Documents({ writable }: { writable: boolean }) {
  const scope = useMerchant()
  const cache = useQueryClient()
  const canRead = can(scope, 'documents.read')
  const canUpload = writable && can(scope, 'documents.upload')
  const docs = useMerchantQuery<MerchantDocument[]>('documents', canRead)
  const [error, setError] = useState('')
  const [progress, setProgress] = useState<number>()
  const upload = useMutation({ mutationFn: (data: FormData) => api.upload(merchantPath(scope.merchantId, 'documents'), data, setProgress), onSuccess: () => { void cache.invalidateQueries() } })
  if (!canRead && !canUpload) return null
  return <Card className="stack">
    <h2>مدارک کسب‌وکار</h2>
    {canRead && <QueryView query={docs}>{items => items.length ? items.map(item => <article className="stack" key={item.id}>
      <div className="between"><h3>{documentTypes[item.documentType as keyof typeof documentTypes] ?? 'مدرک پذیرندگی'}</h3><Status value={item.reviewStatus} /></div>
      <p>نسخه {persianDigits(String(item.version))} · <DateDisplay value={new Date(item.uploadedAt)} /></p>
      <Preview item={item} />
    </article>) : <EmptyState title="مدرکی ثبت نشده است">مدارک بارگذاری‌شده در این بخش نمایش داده می‌شوند.</EmptyState>}</QueryView>}
    {canUpload && <form className="stack" onSubmit={event => {
      event.preventDefault()
      const form = event.currentTarget
      const data = new FormData(form)
      const file = data.get('file')
      setError(''); upload.reset(); setProgress(undefined)
      if (!(file instanceof File) || !file.size || !['image/png', 'image/jpeg'].includes(file.type)) { setError('یک تصویر JPEG یا PNG معتبر انتخاب کنید.'); return }
      upload.mutate(data, { onSuccess: () => form.reset() })
    }}>
      <Select label="نوع مدرک" name="documentType">{Object.entries(documentTypes).map(([id, name]) => <option key={id} value={id}>{name}</option>)}</Select>
      <Input label="فایل مدرک" type="file" name="file" data-testid="merchant-document-file" accept="image/png,image/jpeg" required />
      {upload.isPending && progress !== undefined && <progress aria-label="پیشرفت بارگذاری" value={progress} max={100} />}
      {(error || upload.error) && <Alert tone="danger">{error || message(upload.error)}</Alert>}
      {upload.isSuccess && <Alert tone="success">مدرک برای بررسی ثبت شد.</Alert>}
      <Button type="submit" disabled={upload.isPending} data-testid="merchant-document-upload">بارگذاری مدرک</Button>
    </form>}
  </Card>
}

export function Business() {
  const scope = useMerchant()
  const profile = useMerchantQuery<Profile>('me')
  return <QueryView query={profile}>{item => <>
    <Card className="stack">
      <div className="between"><h2>{item.displayName}</h2><Status value={item.status} /></div>
      <Facts fields={[
        ['نام قانونی', item.legalName], ['شماره پذیرنده', <Code>{item.merchantNumber}</Code>], ['نوع پذیرنده', label(item.merchantType)], ['شیوه فعالیت', label(item.businessChannel)], ['وضعیت احراز', <Status value={item.verificationStatus} />],
        ['نماینده', item.representativeName], ['همراه نماینده', item.representativeMobile && <Code>{item.representativeMobile}</Code>], ['همراه تماس', item.contactMobile && <Code>{item.contactMobile}</Code>], ['تلفن', item.contactPhone && <Code>{item.contactPhone}</Code>], ['ایمیل', item.email && <Code>{item.email}</Code>], ['وب‌سایت', item.website && <Code>{item.website}</Code>],
        ['استان', item.province], ['شهر', item.city], ['نشانی', item.address], ['کد پستی', item.postalCode && <Code>{item.postalCode}</Code>],
      ]} />
      {can(scope, 'profile.update') && !['Suspended', 'Closed'].includes(item.status) && <EditBusiness key={item.version} profile={item} />}
    </Card>
    <Documents writable={!['Suspended', 'Closed'].includes(item.status)} />
  </>}</QueryView>
}
