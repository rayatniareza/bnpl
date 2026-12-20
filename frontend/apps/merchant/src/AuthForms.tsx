import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { Alert, Button, Card, Input, PageHeader, Switch } from '@ry/ui'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { api, auth, message, type Identity } from './api'

const required = z.string().min(1, 'این فیلد الزامی است.')
const loginSchema = z.object({ username: required.trim().min(1, 'نام کاربری را وارد کنید.'), password: required })
const passwordSchema = z.object({
  currentPassword: required,
  newPassword: z.string().min(12, 'رمز تازه باید دست‌کم ۱۲ نویسه داشته باشد.'),
  confirmPassword: required,
}).refine(data => data.newPassword === data.confirmPassword, { path: ['confirmPassword'], message: 'تکرار رمز با رمز تازه یکسان نیست.' })

export function Login({ onSession }: { onSession: (session: Identity) => void }) {
  const [visible, setVisible] = useState(false)
  const [error, setError] = useState('')
  const { register, handleSubmit, resetField, formState: { errors } } = useForm({ resolver: zodResolver(loginSchema) })
  const login = useMutation({
    gcTime: 0,
    mutationFn: (input: z.infer<typeof loginSchema>) => api.post<Identity>(`${auth}/login`, input),
    onSuccess: onSession,
    onError: (failure) => { setError(message(failure)); resetField('password') },
    onSettled: (): void => { login.reset() },
  })
  return <Card className="stack">
    <PageHeader title="ورود پذیرنده" />
    <p>با حساب کاربری پذیرندگی خود وارد شوید.</p>
    <form className="stack" onSubmit={handleSubmit(input => {
      setError('')
      login.mutate(input)
    })}>
      <Input label="نام کاربری" data-testid="merchant-username" dir="ltr" autoComplete="username" maxLength={128} error={errors.username?.message} {...register('username')} />
      <Input label="رمز عبور" data-testid="merchant-password" type={visible ? 'text' : 'password'} dir="ltr" autoComplete="current-password" maxLength={128} error={errors.password?.message} {...register('password')} />
      <Switch label="نمایش رمز عبور" checked={visible} onChange={event => setVisible(event.target.checked)} />
      {error && <Alert tone="danger">{error}</Alert>}
      <Button data-testid="merchant-login" type="submit" disabled={login.isPending}>ورود</Button>
    </form>
  </Card>
}

export function Password({ onSession, forced }: { onSession: (session: Identity) => void; forced: boolean }) {
  const { register, handleSubmit, reset, formState: { errors } } = useForm({ resolver: zodResolver(passwordSchema) })
  const [error, setError] = useState('')
  const change = useMutation({
    gcTime: 0,
    mutationFn: ({ currentPassword, newPassword }: z.infer<typeof passwordSchema>) => api.post<Identity>(`${auth}/change-password`, { currentPassword, newPassword }),
    onSuccess: onSession,
    onError: (failure) => { setError(message(failure)); reset() },
    onSettled: (): void => { change.reset() },
  })
  return <Card className="stack">
    <h2>تغییر رمز عبور</h2>
    {forced && <Alert>پیش از استفاده از پنل، رمز موقت خود را تغییر دهید.</Alert>}
    <p>رمز تازه باید دست‌کم ۱۲ نویسه، شامل حروف بزرگ و کوچک، عدد و نشانه باشد.</p>
    <form className="stack" onSubmit={handleSubmit(input => { setError(''); change.mutate(input) })}>
      <Input label="رمز فعلی" data-testid="merchant-current-password" type="password" dir="ltr" autoComplete="current-password" maxLength={128} error={errors.currentPassword?.message} {...register('currentPassword')} />
      <Input label="رمز تازه" data-testid="merchant-new-password" type="password" dir="ltr" autoComplete="new-password" maxLength={128} error={errors.newPassword?.message} {...register('newPassword')} />
      <Input label="تکرار رمز تازه" data-testid="merchant-confirm-password" type="password" dir="ltr" autoComplete="new-password" maxLength={128} error={errors.confirmPassword?.message} {...register('confirmPassword')} />
      {error && <Alert tone="danger">{error}</Alert>}
      <Button data-testid="merchant-change-password" type="submit" disabled={change.isPending}>تغییر رمز عبور</Button>
    </form>
  </Card>
}
