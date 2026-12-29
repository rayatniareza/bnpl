import { useEffect, useRef, useState } from 'react'
import { useForm } from 'react-hook-form'
import { MessageSquareText, Smartphone } from 'lucide-react'
import { ApiError } from '@ry/api-client'
import { latinDigits, normalizeMobile, persianDigits } from '@ry/localization'
import { Alert, Button, Card, Input, Spinner } from '@ry/ui'
import { api, auth, message, type Challenge, type Identity } from './api'

export function maskedMobile(value: string) {
  return persianDigits(value.replace(/^\+98/, '0').replace(/^(\d{4})\d+(\d{3})$/, '$1••••$2'))
}

function validMobile(value: string) {
  try {
    normalizeMobile(value)
    return true
  } catch {
    return 'شماره همراه معتبر وارد کنید.'
  }
}

export function Login({ onLogin }: { onLogin: (identity: Identity) => void }) {
  const [challenge, setChallenge] = useState<Challenge>()
  const [retryAt, setRetryAt] = useState(0)
  const [now, setNow] = useState(Date.now)
  const [pending, setPending] = useState(false)
  const submitting = useRef(false)
  const [failure, setFailure] = useState('')
  const { register, handleSubmit, resetField, getValues, setFocus, formState: { errors } } = useForm<{ mobile: string; code: string }>()
  const remaining = Math.max(0, Math.ceil((retryAt - now) / 1000))
  const expires = challenge ? Math.max(0, Math.ceil((Date.parse(challenge.expiresAt) - now) / 1000)) : 0
  const codeLength = challenge?.codeLength ?? 6
  const ticking = remaining > 0 || expires > 0
  useEffect(() => {
    if (!ticking) return
    const timer = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(timer)
  }, [ticking])
  useEffect(() => {
    if (!pending) setFocus(challenge ? 'code' : 'mobile', { shouldSelect: true })
  }, [challenge, pending, setFocus])

  async function send(action: 'request' | 'verify' | 'resend') {
    if (submitting.current || (action === 'verify' ? !expires : remaining)) return
    submitting.current = true
    setPending(true)
    setFailure('')
    const path = `${auth}/otp/${action}`
    try {
      if (action === 'verify') {
        onLogin(await api.post<Identity>(path, { challengeId: challenge?.challengeId, code: latinDigits(getValues('code')) }))
      } else {
        const next = await api.post<Challenge>(path, action === 'request'
          ? { mobile: normalizeMobile(getValues('mobile')) }
          : { challengeId: challenge?.challengeId })
        resetField('code')
        setChallenge(next)
        setNow(Date.now())
        setRetryAt(Date.now() + next.resendAfterSeconds * 1000)
      }
    } catch (error) {
      if (error instanceof ApiError && (error.status === 429 || (action !== 'verify' && error.retryAfter))) {
        setNow(Date.now())
        setRetryAt(Date.now() + (error.retryAfter ?? 60) * 1000)
      }
      if (action === 'resend' && error instanceof ApiError && error.status !== 429) {
        resetField('code')
        setChallenge(undefined)
      }
      setFailure(message(error))
    } finally {
      submitting.current = false
      setPending(false)
    }
  }

  return (
    <Card className="login stack">
      {challenge ? <MessageSquareText className="tile" /> : <Smartphone className="tile" />}
      <h1>{challenge ? 'تأیید شماره همراه' : 'ورود یا ثبت‌نام در رای'}</h1>
      <form className="stack" noValidate onSubmit={handleSubmit(() => send(challenge ? 'verify' : 'request'))}>
        {challenge ? (
          <>
            <p>کد {persianDigits(String(codeLength))} رقمی ارسال‌شده به <bdi dir="ltr">{maskedMobile(normalizeMobile(getValues('mobile')))}</bdi> را وارد کنید.</p>
            {challenge.mockDelivery && <small>شناسه درخواست آزمایشی: <bdi dir="ltr">{challenge.challengeId}</bdi></small>}
            <Input key="code" autoFocus label="کد تأیید" data-testid="otp" autoComplete="one-time-code" inputMode="numeric" dir="ltr" className="otp" readOnly={pending}
              {...register('code', {
                validate: value => (/^\d+$/.test(latinDigits(value)) && value.length === codeLength) ||
                  `کد تأیید باید ${persianDigits(String(codeLength))} رقم باشد.`,
                onChange: () => setFailure(''),
              })}
              onInput={e => { e.currentTarget.value = persianDigits(e.currentTarget.value).replace(/[\s-]/g, '') }}
              error={errors.code?.message} />
            {expires ? <small role="timer">اعتبار کد: {persianDigits(String(expires))} ثانیه</small> : <Alert>زمان اعتبار کد تمام شده است. کد تازه بگیرید.</Alert>}
          </>
        ) : (
          <>
            <p>شماره همراه به نام خودتان را وارد کنید تا کد ورود را برایتان بفرستیم.</p>
            <Input key="mobile" autoFocus label="شماره همراه" data-testid="mobile" autoComplete="tel" type="tel" dir="ltr" placeholder="۰۹۱۲ ۱۲۳ ۴۵۶۷" readOnly={pending}
              {...register('mobile', { validate: validMobile, onChange: () => setFailure('') })}
              error={errors.mobile?.message} />
          </>
        )}
        {failure && <Alert tone="danger">{failure}</Alert>}
        <Button type="submit" data-testid={challenge ? 'verify-otp' : 'request-otp'} disabled={pending || (challenge ? !expires : !!remaining)}>
          {pending ? <Spinner label="در حال بررسی" /> : challenge ? 'تأیید و ورود' : 'دریافت کد تأیید'}
        </Button>
        {remaining > 0 && <small role="timer">ارسال دوباره تا {persianDigits(String(remaining))} ثانیه دیگر</small>}
        {challenge && <div className="between">
          <Button variant="outline" data-testid="resend-otp" disabled={pending || !!remaining} onClick={() => send('resend')}>ارسال دوباره کد</Button>
          <Button variant="ghost" data-testid="change-mobile" disabled={pending} onClick={() => {
            resetField('code')
            setChallenge(undefined)
            setRetryAt(0)
            setFailure('')
          }}>ویرایش شماره</Button>
        </div>}
      </form>
    </Card>
  )
}
