import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, Button, Card, Checkbox, DateDisplay, Dialog, EmptyState, Input, Select, Textarea } from '@ry/ui'
import { latinDigits } from '@ry/localization'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { api, can, canWrite, merchantPath, message, useMerchant, useMerchantIdentity, useMerchantQuery, type BankAccount, type Branch, type User } from './api'
import { Code, Facts, QueryView, Status } from './Details'

const required = z.string().trim().min(1, 'این فیلد الزامی است.')
const bankInput = z.object({
  accountHolderName: required.max(150), bankName: required.max(100),
  iban: z.string().transform(value => latinDigits(value).replace(/\s/g, '').toUpperCase()).refine(value => /^IR\d{24}$/.test(value), 'شماره شبا را با IR و ۲۴ رقم وارد کنید.'),
  accountNumber: z.string().trim().max(40), reason: required.max(300), isPrimary: z.boolean(),
})

function RequestAccount() {
  const { merchantId } = useMerchant()
  const cache = useQueryClient()
  const [open, setOpen] = useState(false)
  const form = useForm({ resolver: zodResolver(bankInput), defaultValues: { accountHolderName: '', bankName: '', iban: '', accountNumber: '', reason: '', isPrimary: true } })
  const [error, setError] = useState('')
  const submit = useMutation({ mutationFn: (input: z.output<typeof bankInput>) => api.post(merchantPath(merchantId, 'bank-accounts'), { ...input, accountNumber: latinDigits(input.accountNumber) || null }),
    onSuccess: () => { form.reset(); setOpen(false); void cache.invalidateQueries() },
    onError: failure => setError(message(failure)), onSettled: (): void => { submit.reset() },
  })
  const { register, formState: { errors } } = form
  return <Dialog title="درخواست تغییر حساب بانکی" open={open} onOpenChange={next => { if (!submit.isPending) { setOpen(next); setError(''); form.reset() } }} trigger={<Button data-testid="merchant-bank-request">درخواست تغییر حساب بانکی</Button>}>
    <form className="stack" onSubmit={form.handleSubmit(values => { setError(''); submit.mutate(values) })}>
      <p>حساب تسویه تا بررسی و تأیید درخواست تغییر نمی‌کند.</p>
      <Input label="صاحب حساب" maxLength={150} error={errors.accountHolderName?.message} {...register('accountHolderName')} />
      <Input label="بانک" maxLength={100} error={errors.bankName?.message} {...register('bankName')} />
      <Input label="شماره شبا" dir="ltr" autoComplete="off" maxLength={40} error={errors.iban?.message} {...register('iban')} />
      <Input label="شماره حساب (اختیاری)" dir="ltr" autoComplete="off" inputMode="numeric" maxLength={40} {...register('accountNumber')} />
      <Checkbox label="درخواست حساب اصلی تسویه" {...register('isPrimary')} />
      <Textarea label="دلیل درخواست" maxLength={300} error={errors.reason?.message} {...register('reason')} />
      {error && <Alert tone="danger">{error}</Alert>}
      <Button type="submit" disabled={submit.isPending}>ثبت درخواست</Button>
    </form>
  </Dialog>
}

export function BankAccounts() {
  const scope = useMerchant()
  const accounts = useMerchantQuery<BankAccount[]>('bank-accounts')
  return <>
    {canWrite(scope, 'accounts.request_change') && <div><RequestAccount /></div>}
    <QueryView query={accounts}>{items => items.length ? items.map(item => <Card className="stack" key={item.id}>
      <div className="between"><h2>{item.bankName}</h2><Status value={item.verificationStatus} /></div>
      <Facts fields={[
        ['صاحب حساب', item.accountHolderName], ['شبا', <Code>{item.iban}</Code>], ['شماره حساب', item.accountNumber && <Code>{item.accountNumber}</Code>],
        ['حساب اصلی', item.isPrimary ? 'بله' : item.requestedPrimary ? 'درخواست شده' : 'خیر'], ['تاریخ بررسی', item.reviewedAt && <DateDisplay value={new Date(item.reviewedAt)} />],
      ]} />
    </Card>) : <EmptyState title="حساب بانکی ثبت نشده است">حساب‌های ثبت‌شده و وضعیت بررسی درخواست‌ها در این بخش نمایش داده می‌شوند.</EmptyState>}</QueryView>
  </>
}

const roles = {
  MerchantOwner: 'مالک پذیرنده', MerchantManager: 'مدیر پذیرنده', BranchManager: 'مدیر شعبه',
  Cashier: 'صندوق‌دار', MerchantAccountant: 'حسابدار پذیرنده', MerchantViewer: 'مشاهده‌گر',
}
const userInput = z.object({ username: z.string().trim().max(128), displayName: z.string().trim().max(120), password: z.string().max(128), role: z.enum(rolesKeys()), branchId: z.string(), reason: z.string().trim().max(300) }).refine(data => !['Cashier', 'BranchManager'].includes(data.role) || !!data.branchId, { path: ['branchId'], message: 'برای این نقش یک شعبه انتخاب کنید.' })
function rolesKeys() { return Object.keys(roles) as (keyof typeof roles)[] }

function UserEditor({ item, branches }: { item?: User; branches: Branch[] }) {
  const scope = useMerchant()
  const cache = useQueryClient()
  const [open, setOpen] = useState(false)
  const [error, setError] = useState('')
  const form = useForm({ resolver: zodResolver(userInput), defaultValues: {
    username: '', displayName: '', password: '', role: (item?.role as keyof typeof roles | undefined) ?? 'MerchantViewer', branchId: item?.branchId ?? '', reason: '',
  } })
  const mutation = useMutation({ mutationFn: (data: z.infer<typeof userInput>) => {
    const body = { role: data.role, branchId: data.branchId || null, reason: data.reason || null }
    return item ? api.put(merchantPath(scope.merchantId, `users/${item.id}`), { ...body, version: item.version }) : api.post(merchantPath(scope.merchantId, 'users'), { ...body, username: data.username, displayName: data.displayName, password: data.password })
  }, onSuccess: () => { form.reset(); setOpen(false); void cache.invalidateQueries() },
  onError: failure => { form.resetField('password'); setError(message(failure)) }, onSettled: (): void => { mutation.reset() } })
  const title = item ? 'ویرایش دسترسی' : 'افزودن کاربر'
  const allowedRoles = Object.entries(roles).filter(([role]) => role !== 'MerchantOwner')
  const { register, formState: { errors } } = form
  return <Dialog title={title} open={open} onOpenChange={next => { if (!mutation.isPending) { setOpen(next); setError(''); form.reset() } }} trigger={<Button data-testid={item ? 'merchant-user-edit' : 'merchant-user-create'} variant={item ? 'outline' : 'primary'}>{title}</Button>}>
    <form className="stack" onSubmit={form.handleSubmit(values => { setError(''); mutation.mutate(values) })}>
      {!item && <>
        <Input label="نام کاربری" dir="ltr" autoComplete="off" required maxLength={128} {...register('username')} />
        <Input label="نام نمایشی" maxLength={120} {...register('displayName')} />
        <Input label="رمز موقت" dir="ltr" type="password" autoComplete="new-password" required minLength={12} maxLength={128} {...register('password')} />
      </>}
      <Select label="نقش" {...register('role')}>{allowedRoles.map(([key, name]) => <option key={key} value={key}>{name}</option>)}</Select>
      <Select label="دامنه دسترسی" error={errors.branchId?.message} {...register('branchId')}><option value="">همه شعب مجاز</option>{branches.map(branch => <option key={branch.id} value={branch.id}>{branch.branchName}</option>)}</Select>
      {item && <Input label="دلیل تغییر" required maxLength={300} {...register('reason')} />}
      {error && <Alert tone="danger">{error}</Alert>}
      <Button type="submit" disabled={mutation.isPending}>ذخیره</Button>
    </form>
  </Dialog>
}

function UserStatusAction({ item }: { item: User }) {
  const { merchantId } = useMerchant()
  const cache = useQueryClient()
  const [open, setOpen] = useState(false)
  const action = item.status === 'Active' ? 'suspend' : 'activate'
  const title = action === 'suspend' ? 'تعلیق دسترسی' : 'فعال‌سازی دسترسی'
  const form = useForm({ resolver: zodResolver(z.object({ reason: required.max(300) })), defaultValues: { reason: '' } })
  const mutation = useMutation({ mutationFn: (body: { reason: string }) => api.post(merchantPath(merchantId, `users/${item.id}/${action}`), { ...body, version: item.version }), onSuccess: () => { setOpen(false); void cache.invalidateQueries() } })
  return <Dialog title={title} open={open} onOpenChange={next => { if (!mutation.isPending) { setOpen(next); mutation.reset(); form.reset() } }} trigger={<Button variant="outline">{title}</Button>}>
    <form className="stack" onSubmit={form.handleSubmit(values => mutation.mutate(values))}>
      <Input label="دلیل تغییر" maxLength={300} error={form.formState.errors.reason?.message} {...form.register('reason')} />
      {mutation.error && <Alert tone="danger">{message(mutation.error)}</Alert>}
      <Button type="submit" disabled={mutation.isPending}>{title}</Button>
    </form>
  </Dialog>
}

export function UsersPage() {
  const scope = useMerchant()
  const { id } = useMerchantIdentity()
  const users = useMerchantQuery<User[]>('users')
  const branches = useMerchantQuery<Branch[]>('branches', can(scope, 'branches.read'))
  const branchList = branches.data ?? []
  const manage = canWrite(scope, 'users.manage')
  return <>
    {manage && <div><UserEditor branches={branchList} /></div>}
    <QueryView query={users}>{items => items.length ? items.map(item => <Card className="stack" key={item.id}>
      <div className="between"><h2>{item.displayName || (item.username ? <Code>{item.username}</Code> : 'کاربر پذیرنده')}</h2><Status value={item.status} /></div>
      <Facts fields={[
        ['نام کاربری', item.username && <Code>{item.username}</Code>], ['نقش', roles[item.role as keyof typeof roles] ?? 'نامشخص'],
        ['دسترسی شعب', item.branchId ? branchList.find(branch => branch.id === item.branchId)?.branchName ?? 'شعبه مشخص' : 'همه شعب مجاز'],
      ]} />
      {manage && item.role !== 'MerchantOwner' && item.identityId !== id && <div className="cards" key={item.version}><UserEditor item={item} branches={branchList} /><UserStatusAction item={item} /></div>}
    </Card>) : <EmptyState title="کاربری در دسترس نیست">کاربران ثبت‌شده و سطح دسترسی آن‌ها در این بخش نمایش داده می‌شوند.</EmptyState>}</QueryView>
  </>
}
