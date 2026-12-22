import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, createSessionClient } from '@ry/api-client'
import { formatToman, jalali, latinDigits, normalizeMobile, persianDigits } from '@ry/localization'
import { Button, Checkbox, Input, Spinner } from '@ry/ui'

const client = createSessionClient('customer', import.meta.env.VITE_API_URL)
const auth = '/api/v1/auth/customer'
const path = '/api/v1/customers/me/checkout'
const money = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
type Option = {
  facilityId: string
  productVersionId: string
  productName: string
  availableRial: string
  initialRial: string
  principalRial: string
  futureRial: string[]
  dueDates: string[]
}
type View = {
  number: string
  merchantName: string
  grossRial: string
  status: string
  initialRial: string | null
  principalRial: string | null
  options: Option[]
}
const labels: Record<string, string> = {
  CheckoutStarted: 'در حال بررسی و رزرو اعتبار',
  CreditReserved: 'اعتبار رزرو شد',
  AwaitingInitialPayment: 'پرداخت قسط اول',
  ProcessingConfirmation: 'در حال ثبت نهایی خرید',
  PendingResolution: 'نتیجه پرداخت هنوز مشخص نیست. دوباره پرداخت نکنید.',
  Cancelled: 'خرید لغو شد',
  Failed: 'خرید انجام نشد',
  Expired: 'مهلت پرداخت به پایان رسیده است',
  Confirmed: 'خرید با موفقیت ثبت شد',
  Refunded: 'خرید مرجوع شده است',
  PartiallyRefunded: 'بخشی از خرید مرجوع شده است',
}

function Login({ done }: { done: () => void }) {
  const [mobile, setMobile] = useState('')
  const [challenge, setChallenge] = useState('')
  const [code, setCode] = useState('')
  const login = useMutation({
    mutationFn: async () => {
      if (!challenge) {
        const result = await client.post<{ challengeId: string }>(`${auth}/otp/request`, {
          mobile: normalizeMobile(mobile),
        })
        setChallenge(result.challengeId)
      } else {
        await client.post(`${auth}/otp/verify`, { challengeId: challenge, code: latinDigits(code) })
        setCode('')
        done()
      }
    },
    retry: false,
  })
  return (
    <form
      className="stack w-full"
      onSubmit={(e) => {
        e.preventDefault()
        if (!login.isPending) login.mutate()
      }}
    >
      <h1>ورود به حساب مشتری</h1>
      {challenge ? (
        <>
          <small>
            شناسه درخواست آزمایشی: <bdi>{challenge}</bdi>
          </small>
          <Input
            label="کد تأیید"
            autoFocus
            autoComplete="one-time-code"
            inputMode="numeric"
            dir="ltr"
            required
            value={code}
            onChange={(e) => setCode(e.target.value)}
          />
        </>
      ) : (
        <Input
          label="شماره موبایل"
          autoComplete="tel"
          inputMode="tel"
          dir="ltr"
          required
          value={mobile}
          onChange={(e) => setMobile(e.target.value)}
        />
      )}
      {login.isError && <p role="alert">ورود انجام نشد. اطلاعات و مهلت کد را بررسی کنید.</p>}
      <Button type="submit" disabled={login.isPending}>
        {challenge ? 'تأیید و ادامه' : 'دریافت کد تأیید'}
      </Button>
      {challenge && (
        <Button
          type="button"
          variant="outline"
          onClick={() => {
            setChallenge('')
            setCode('')
            login.reset()
          }}
        >
          ویرایش شماره یا دریافت کد جدید
        </Button>
      )}
    </form>
  )
}

export function Payment({ token }: { token: string }) {
  const cache = useQueryClient()
  const [selected, select] = useState('')
  const [accept, setAccept] = useState(false)
  const [scenario, setScenario] = useState('success')
  const session = useQuery({
    queryKey: ['gateway-auth'],
    queryFn: () => client.get<{ authenticated: boolean }>(`${auth}/status`),
    retry: false,
    gcTime: 0,
  })
  const key = ['checkout', token]
  const order = useQuery({
    queryKey: key,
    enabled: session.data?.authenticated === true,
    queryFn: () => client.post<View>(path, { token }),
    retry: false,
    gcTime: 0,
    refetchInterval: (q) =>
      !q.state.error &&
      ['CheckoutStarted', 'CreditReserved', 'ProcessingConfirmation', 'PendingResolution'].includes(
        q.state.data?.status ?? '',
      )
        ? 3000
        : false,
  })
  const view = order.data
  const option = view?.options.find((o) => o.facilityId === selected)
  const action = useMutation({
    mutationFn: (command: string) =>
      client.post<View>(path, {
        token,
        action: command,
        facilityId: option?.facilityId,
        productVersionId: option?.productVersionId,
        acceptTerms: accept,
        simulation: scenario,
      }),
    retry: false,
    onSuccess: (data) => cache.setQueryData(key, data),
    onError: () => void order.refetch(),
  })
  useEffect(() => {
    const expire = () => {
      cache.removeQueries({ queryKey: ['checkout'] })
      cache.setQueryData(['gateway-auth'], { authenticated: false })
      select('')
      setAccept(false)
    }
    window.addEventListener('ry:expired', expire)
    return () => window.removeEventListener('ry:expired', expire)
  }, [cache])
  if (session.data?.authenticated === false) return <Login done={() => void session.refetch()} />
  if (order.error instanceof ApiError && order.error.status === 404)
    return <h1>نشست پرداخت معتبر نیست</h1>
  if (order.error || session.error)
    return (
      <>
        <p role="alert">بررسی وضعیت خرید ممکن نشد.</p>
        <Button onClick={() => void (session.error ? session.refetch() : order.refetch())}>
          بررسی دوباره
        </Button>
      </>
    )
  if (!view) return <Spinner label="در حال دریافت اطلاعات خرید" />
  return (
    <section className="stack w-full text-start">
      <strong className="text-warning">درگاه پرداخت آزمایشی</strong>
      <h1>{view.merchantName}</h1>
      <small>
        شماره سفارش <bdi>{view.number}</bdi>
      </small>
      <p>
        مبلغ کل خرید: <strong>{money(view.grossRial)}</strong>
      </p>
      {view.status === 'AwaitingCustomer' ? (
        <>
          <fieldset className="stack">
            <legend>انتخاب اعتبار</legend>
            {view.options.map((o) => (
              <label key={o.facilityId} className="row">
                <input
                  type="radio"
                  name="facility"
                  checked={selected === o.facilityId}
                  onChange={() => {
                    select(o.facilityId)
                    setAccept(false)
                  }}
                />
                {o.productName} · قابل استفاده: {money(o.availableRial)}
              </label>
            ))}
            {!view.options.length && (
              <p>
                اعتبار واجد شرایط برای این خرید پیدا نشد. وضعیت حساب و سقف اعتبار را در برنامه مشتری
                بررسی کنید.
              </p>
            )}
          </fieldset>
          {option && (
            <>
              <p>پرداخت امروز: {money(option.initialRial)}</p>
              <p>مبلغ تأمین مالی: {money(option.principalRial)}</p>
              <ol className="stack">
                {option.futureRial.map((amount, i) => (
                  <li className="row justify-between" key={i}>
                    <span>
                      قسط {persianDigits(String(i + (option.initialRial === '0' ? 1 : 2)))} ·{' '}
                      {jalali(new Date(option.dueDates[i] + 'T00:00:00Z'))}
                    </span>
                    <strong>{money(amount)}</strong>
                  </li>
                ))}
              </ol>
              <Checkbox
                label="شرایط خرید آزمایشی و برنامه اقساط را می‌پذیرم"
                checked={accept}
                onChange={(e) => setAccept(e.target.checked)}
              />
              <Button
                disabled={!accept || action.isPending}
                onClick={() => action.mutate('accept')}
              >
                تأیید و رزرو اعتبار
              </Button>
            </>
          )}
        </>
      ) : (
        <>
          <h2 role="status">{labels[view.status] ?? 'در حال بررسی سفارش'}</h2>
          {view.initialRial && <p>سهم پرداخت امروز: {money(view.initialRial)}</p>}
          {view.principalRial && <p>اصل اعتبار: {money(view.principalRial)}</p>}
          {view.status === 'AwaitingInitialPayment' && (
            <>
              <label>
                سناریوی شبیه‌ساز
                <select
                  className="w-full p-3"
                  value={scenario}
                  onChange={(e) => setScenario(e.target.value)}
                >
                  <option value="success">پرداخت موفق</option>
                  <option value="failure">پرداخت ناموفق</option>
                  <option value="delayed">تأیید با تأخیر</option>
                  <option value="unknown">نتیجه نامشخص</option>
                  <option value="timeout">پایان مهلت پاسخ</option>
                </select>
              </label>
              <Button disabled={action.isPending} onClick={() => action.mutate('pay')}>
                پرداخت آزمایشی
              </Button>
              <Button
                variant="outline"
                disabled={action.isPending}
                onClick={() => action.mutate('cancel')}
              >
                لغو خرید
              </Button>
            </>
          )}
          {view.status === 'PendingResolution' && (
            <Button variant="outline" onClick={() => void order.refetch()}>
              بررسی وضعیت پرداخت
            </Button>
          )}
        </>
      )}
      {action.isError && <p role="alert">درخواست تکمیل نشد. وضعیت سفارش را بررسی کنید.</p>}
    </section>
  )
}
