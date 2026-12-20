import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, Button, Card, Checkbox, DateDisplay, Dialog, EmptyState, Input, MoneyDisplay, Select, Table } from '@ry/ui'
import { latinDigits, persianDigits } from '@ry/localization'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { api, canWrite, merchantPath, message, useMerchant, useMerchantQuery, type Branch, type Contract, type Terminal } from './api'
import { Code, Facts, label, QueryView, Status } from './Details'

const branchInput = z.object({
  branchName: z.string().trim().min(1, 'نام شعبه را وارد کنید.').max(150),
  branchCode: z.string().trim().min(1, 'کد شعبه را وارد کنید.').max(40),
  branchType: z.enum(['Physical', 'Online']),
  managerName: z.string().trim().max(120), mobile: z.string().trim().max(30), phone: z.string().trim().max(30),
  province: z.string().trim().max(100), city: z.string().trim().max(100), address: z.string().trim().max(300),
  postalCode: z.string().trim().max(10), isMainBranch: z.boolean(),
})

function BranchEditor({ branch }: { branch?: Branch }) {
  const { merchantId } = useMerchant()
  const cache = useQueryClient()
  const [open, setOpen] = useState(false)
  const form = useForm<z.infer<typeof branchInput>>({ resolver: zodResolver(branchInput), defaultValues: {
    branchName: branch?.branchName ?? '', branchCode: branch?.branchCode ?? '', branchType: branch?.branchType === 'Online' ? 'Online' : 'Physical',
    managerName: branch?.managerName ?? '', mobile: branch?.mobile ?? '', phone: branch?.phone ?? '', province: branch?.province ?? '',
    city: branch?.city ?? '', address: branch?.address ?? '', postalCode: branch?.postalCode ?? '', isMainBranch: branch?.isMainBranch ?? false,
  } })
  const save = useMutation({ mutationFn: (input: z.infer<typeof branchInput>) => {
    const data = { ...input, branchCode: latinDigits(input.branchCode), mobile: latinDigits(input.mobile), phone: latinDigits(input.phone), postalCode: latinDigits(input.postalCode) }
    return branch ? api.put(merchantPath(merchantId, `branches/${branch.id}`), { ...data, version: branch.version }) : api.post(merchantPath(merchantId, 'branches'), data)
  }, onSuccess: () => { setOpen(false); form.reset(); void cache.invalidateQueries() } })
  const { register, formState: { errors } } = form
  const title = branch ? 'ویرایش شعبه' : 'ایجاد شعبه'
  return <Dialog title={title} open={open} onOpenChange={next => { if (!save.isPending) { setOpen(next); form.reset(); save.reset() } }} trigger={<Button data-testid={branch ? 'merchant-branch-edit' : 'merchant-branch-create'}>{title}</Button>}>
    <form className="stack" onSubmit={form.handleSubmit(input => save.mutate(input))}>
      <Input label="نام شعبه" error={errors.branchName?.message} maxLength={150} {...register('branchName')} />
      <Input label="کد شعبه" dir="ltr" error={errors.branchCode?.message} maxLength={40} {...register('branchCode')} />
      <Select label="نوع شعبه" {...register('branchType')}><option value="Physical">حضوری</option><option value="Online">آنلاین</option></Select>
      <Input label="نام مدیر" maxLength={120} {...register('managerName')} />
      <Input label="همراه" type="tel" dir="ltr" maxLength={30} {...register('mobile')} />
      <Input label="تلفن" type="tel" dir="ltr" maxLength={30} {...register('phone')} />
      <Input label="استان" maxLength={100} {...register('province')} />
      <Input label="شهر" maxLength={100} {...register('city')} />
      <Input label="نشانی" maxLength={300} {...register('address')} />
      <Input label="کد پستی" inputMode="numeric" dir="ltr" maxLength={10} {...register('postalCode')} />
      <Checkbox label="شعبه اصلی" {...register('isMainBranch')} />
      {save.error && <Alert tone="danger">{message(save.error)}</Alert>}
      <Button type="submit" disabled={save.isPending}>ذخیره</Button>
    </form>
  </Dialog>
}

export function Branches() {
  const scope = useMerchant()
  const branches = useMerchantQuery<Branch[]>('branches')
  return <>
    {canWrite(scope, 'branches.manage') && !scope.branchId && <div><BranchEditor /></div>}
    <QueryView query={branches}>{items => items.length ? <Table caption="شعب در دسترس" headers={['نام شعبه', 'کد', 'نوع', 'وضعیت', 'جزئیات']} rows={items.map(item => [item.branchName, <Code>{item.branchCode}</Code>, label(item.branchType), <Status value={item.status} />, <Link className="underline" data-testid={`merchant-branch-${item.id}`} to={`/branches/${item.id}`}>جزئیات</Link>])} /> : <EmptyState title="شعبه‌ای در دسترس نیست">شعب مجاز در این بخش نمایش داده می‌شوند.</EmptyState>}</QueryView>
  </>
}

export function BranchDetails() {
  const { id = '' } = useParams()
  const scope = useMerchant()
  const branch = useMerchantQuery<Branch>(`branches/${encodeURIComponent(id)}`)
  return <><Button asChild variant="outline"><Link to="/branches">بازگشت به شعب</Link></Button><QueryView query={branch}>{item => <Card className="stack">
    <div className="between"><h2>{item.branchName}</h2><Status value={item.status} /></div>
    <Facts fields={[
      ['کد شعبه', <Code>{item.branchCode}</Code>], ['نوع', label(item.branchType)], ['مدیر شعبه', item.managerName],
      ['همراه', item.mobile && <Code>{item.mobile}</Code>], ['تلفن', item.phone && <Code>{item.phone}</Code>], ['استان', item.province], ['شهر', item.city], ['نشانی', item.address], ['کد پستی', item.postalCode && <Code>{item.postalCode}</Code>], ['شعبه اصلی', item.isMainBranch ? 'بله' : 'خیر'],
    ]} />
    {canWrite(scope, 'branches.manage') && <BranchEditor key={item.version} branch={item} />}
  </Card>}</QueryView></>
}

export function Terminals() {
  const terminals = useMerchantQuery<Terminal[]>('terminals')
  return <QueryView query={terminals}>{items => items.length ? <Table caption="ترمینال‌های در دسترس" headers={['نام ترمینال', 'نوع', 'وضعیت', 'جزئیات']} rows={items.map(item => [item.terminalName, label(item.terminalType), <Status value={item.status} />, <Link className="underline" data-testid={`merchant-terminal-${item.id}`} to={`/terminals/${item.id}`}>جزئیات</Link>])} /> : <EmptyState title="ترمینالی در دسترس نیست">ترمینال‌های مجاز در این بخش نمایش داده می‌شوند.</EmptyState>}</QueryView>
}

export function TerminalDetails() {
  const { id = '' } = useParams()
  const terminal = useMerchantQuery<Terminal>(`terminals/${encodeURIComponent(id)}`)
  return <><Button asChild variant="outline"><Link to="/terminals">بازگشت به ترمینال‌ها</Link></Button><QueryView query={terminal}>{item => <Card className="stack">
    <div className="between"><h2>{item.terminalName}</h2><Status value={item.status} /></div>
    <Facts fields={[
      ['شماره ترمینال', <Code>{item.terminalCode ?? item.terminalNumber ?? '—'}</Code>], ['نوع', label(item.terminalType)],
      ['شعبه', item.branchName ?? <Link className="underline" to={`/branches/${item.branchId}`}>جزئیات شعبه</Link>],
      ['مبدأهای مجاز', item.allowedOrigins.length ? <ul>{item.allowedOrigins.map(origin => <li key={origin}><Code>{origin}</Code></li>)}</ul> : 'ثبت نشده'],
    ]} />
  </Card>}</QueryView></>
}

const money = (amount: string | null) => amount == null ? null : <MoneyDisplay value={{ currency: 'IRR', amountRial: amount }} />
const number = (value: number | null) => value == null ? null : persianDigits(String(value))

export function ContractTerms({ item }: { item: Contract }) {
  const { commissionPolicy: fee, settlementPolicy: schedule } = item
  const percentage = new Intl.NumberFormat('fa-IR', { maximumFractionDigits: 2 }).format(fee.percentageBasisPoints / 100)
  return <Facts fields={[
    ['درصد کارمزد', `${percentage}٪`], ['کارمزد ثابت', money(fee.fixedAmountRial)], ['حداقل کارمزد', money(fee.minimumCommissionRial)], ['حداکثر کارمزد', money(fee.maximumCommissionRial)],
    ['دوره تسویه', label(schedule.settlementFrequency)], ['تأخیر تسویه (روز)', number(schedule.settlementDelayDays)], ['روز هفته', typeof schedule.settlementDayOfWeek === 'string' ? label(schedule.settlementDayOfWeek) : number(schedule.settlementDayOfWeek)],
    ['روز ماه', number(schedule.settlementDayOfMonth)], ['تقویم تسویه', schedule.settlementCalendarPolicy ? label(schedule.settlementCalendarPolicy) : null], ['حداقل مبلغ تسویه', money(schedule.minimumSettlementAmountRial)],
  ]} />
}

export function Contracts() {
  const contracts = useMerchantQuery<Contract[]>('contracts')
  return <QueryView query={contracts}>{items => items.length ? <>
    <p>این صفحه فقط شرایط قراردادی را نشان می‌دهد. تسویه مالی هنوز فعال نیست.</p>
    {items.map(item => <Card key={item.id} className="stack">
      <div className="between"><h2>قرارداد <Code>{item.contractNumber}</Code></h2><Status value={item.status} /></div>
      <Facts fields={[
        ['شروع اعتبار', <DateDisplay value={new Date(item.effectiveFrom)} />], ['پایان اعتبار', item.effectiveTo ? <DateDisplay value={new Date(item.effectiveTo)} /> : 'بدون تاریخ پایان'],
      ]} />
      <ContractTerms item={item} />
    </Card>)}
  </> : <EmptyState title="قراردادی ثبت نشده است">قرارداد فعال و سوابق قراردادها پس از ثبت نمایش داده می‌شوند.</EmptyState>}</QueryView>
}
