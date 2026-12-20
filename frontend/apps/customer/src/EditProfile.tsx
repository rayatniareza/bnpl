import { useState } from 'react'
import { useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { ApiError } from '@ry/api-client'
import { latinDigits, normalizePersian, persianDigits } from '@ry/localization'
import { Alert, Button, Card, Input, PageHeader, Spinner, Textarea } from '@ry/ui'
import { api, me, message, type Customer } from './api'
import { Progress } from './Profile'

const calendar = new Intl.DateTimeFormat('fa-IR-u-ca-persian-nu-latn', {
  year: 'numeric', month: '2-digit', day: '2-digit', timeZone: 'Asia/Tehran',
})

export function validBirthDate(value: string) {
  if (!/^\d{4}\/\d{1,2}\/\d{1,2}$/.test(value)) return false
  const [year = 0, month = 0, day = 0] = value.split('/').map(Number)
  if (month < 1 || month > 12 || day < 1 || day > 31) return false
  const canonical = `${year}/${String(month).padStart(2, '0')}/${String(day).padStart(2, '0')}`
  if (canonical > calendar.format(new Date())) return false
  // Locate the Persian new year with Intl rather than duplicating leap-year rules.
  const offset = (month - 1) * 30 + Math.min(month - 1, 6) + day - 1
  return [19, 20, 21, 22].some(start =>
    calendar.format(new Date(Date.UTC(year + 621, 2, start + offset))) === canonical,
  )
}

export function validNationalId(value: string) {
  if (!/^\d{10}$/.test(value) || /^(\d)\1+$/.test(value) || value.slice(3, 9) === '000000') return false
  const remainder = [...value.slice(0, 9)].reduce((sum, digit, i) => sum + Number(digit) * (10 - i), 0) % 11
  return Number(value[9]) === (remainder < 2 ? remainder : 11 - remainder)
}

const name = z.string().trim().transform(normalizePersian).refine(value => !value ||
  (value.length <= 80 && /\p{L}/u.test(value) && /^[\p{L}\p{Mn} '\u200c’-]+$/u.test(value)), 'فقط حروف و فاصله وارد کنید (حداکثر ۸۰ نویسه).')
const digits = z.string().trim().transform(latinDigits)
const schema = z.object({
  firstName: name,
  lastName: name,
  nationalId: digits.refine(v => !v || validNationalId(v), 'کد ملی ۱۰ رقمی معتبر وارد کنید.'),
  birthDateJalali: digits.transform(v => v.replaceAll('-', '/')).refine(v => !v || validBirthDate(v), 'تاریخ شمسی معتبر مانند ۱۳۷۰/۰۱/۰۱ وارد کنید.'),
  email: z.string().trim().refine(v => !v || (v.length <= 254 && z.email().safeParse(v).success), 'ایمیل معتبر وارد کنید.'),
  province: name,
  city: name,
  postalCode: digits.refine(v => !v || (/^\d{10}$/.test(v) && !/^(\d)\1+$/.test(v)), 'کد پستی معتبر ۱۰ رقمی وارد کنید.'),
  address: z.string().trim().max(500, 'نشانی باید حداکثر ۵۰۰ نویسه باشد.'),
})
const required = ['firstName', 'lastName', 'nationalId', 'birthDateJalali'] as const

export function EditProfile({ customer }: { customer: Customer }) {
  const navigate = useNavigate()
  const cache = useQueryClient()
  const [initial] = useState(customer)
  const locked = ['Submitted', 'UnderReview'].includes(customer.kycStatus)
  const { register, handleSubmit, setError, formState: { errors, isSubmitting } } = useForm<z.input<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: {
      firstName: initial.firstName ?? '', lastName: initial.lastName ?? '', nationalId: '',
      birthDateJalali: initial.birthDate ? persianDigits(calendar.format(new Date(initial.birthDate))) : '',
      email: initial.email ?? '', province: initial.province ?? '', city: initial.city ?? '',
      postalCode: initial.postalCode ?? '', address: initial.address ?? '',
    },
  })
  const field = (key: keyof z.input<typeof schema>) => ({ ...register(key), 'data-testid': key, error: errors[key]?.message })
  const save = (draft: boolean) => handleSubmit(async values => {
    if (!draft) {
      const missing = required.filter(key => !values[key] && !(key === 'nationalId' && initial.nationalId))
      missing.forEach((key, index) => setError(key, { message: 'این بخش را تکمیل کنید.' }, { shouldFocus: index === 0 }))
      if (missing.length) return
    }
    try {
      const saved = await api.put<Customer>(`${me}/profile`, {
        ...values, version: initial.version,
        firstName: values.firstName || undefined, lastName: values.lastName || undefined,
        nationalId: values.nationalId || undefined, birthDateJalali: values.birthDateJalali || undefined,
      })
      await cache.cancelQueries({ queryKey: ['customer', me] })
      cache.setQueryData(['customer', me], saved)
      navigate(draft ? '/' : '/kyc')
    } catch (error) {
      if (error instanceof ApiError) {
        for (const field of Object.keys(error.problem?.errors ?? {})) {
          const key = schema.keyof().options.find(k => k.toLowerCase() === field.toLowerCase())
          if (key) setError(key, { message: 'مقدار این بخش معتبر نیست.' })
        }
      }
      setError('root', { message: message(error) })
    }
  })
  return <>
    <PageHeader title="اطلاعات فردی" />
    <Progress customer={customer} />
    {locked && <Alert>تا پایان بررسی فقط اطلاعات تماس و نشانی را می‌توانید تغییر دهید.</Alert>}
    {customer.kycStatus === 'Approved' && <Alert>با تغییر اطلاعات هویتی، درخواست شما دوباره بررسی می‌شود.</Alert>}
    <form className="stack" noValidate onSubmit={save(false)}>
      <Card className="stack">
        <Input label="شماره همراه تأییدشده" readOnly value={persianDigits(customer.mobile)} dir="ltr" />
        <div className="field-grid">
          <Input label="نام" {...field('firstName')} autoComplete="given-name" readOnly={locked} required />
          <Input label="نام خانوادگی" {...field('lastName')} autoComplete="family-name" readOnly={locked} required />
          <Input label="کد ملی" {...field('nationalId')} dir="ltr" autoComplete="off" inputMode="numeric" readOnly={locked} required={!initial.nationalId}
            placeholder={initial.nationalId ? persianDigits(initial.nationalId) : '۱۰ رقم'} />
          <Input label="تاریخ تولد شمسی (سال/ماه/روز)" {...field('birthDateJalali')} dir="ltr" placeholder="۱۳۷۰/۰۱/۰۱" readOnly={locked} required />
        </div>
        {initial.nationalId && !locked && <small>برای حفظ کد ملی ثبت‌شده، کادر آن را خالی بگذارید.</small>}
      </Card>
      <Card className="stack">
        <h2>اطلاعات تماس و نشانی (اختیاری)</h2>
        <div className="field-grid">
          <Input label="ایمیل" {...field('email')} type="email" autoComplete="email" dir="ltr" />
          <Input label="کد پستی" {...field('postalCode')} inputMode="numeric" autoComplete="postal-code" dir="ltr" />
          <Input label="استان" {...field('province')} autoComplete="address-level1" />
          <Input label="شهر" {...field('city')} autoComplete="address-level2" />
        </div>
        <Textarea label="نشانی" {...field('address')} autoComplete="street-address" />
      </Card>
      {errors.root && <Alert tone="danger">{errors.root.message}</Alert>}
      <Button data-testid="save-profile" type="submit" disabled={isSubmitting}>{isSubmitting ? <Spinner /> : 'ذخیره و ادامه'}</Button>
      {initial.onboarding.nextAction === 'CompleteProfile' && <Button variant="outline" disabled={isSubmitting} onClick={save(true)}>ذخیره و تکمیل در فرصتی دیگر</Button>}
    </form>
  </>
}
