import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, appApiTarget, createSessionClient } from '@ry/api-client'
import { formatToman, jalali, latinDigits, normalizeMobile, persianDigits } from '@ry/localization'
import { Alert, Button, Checkbox, Input, Select, Spinner } from '@ry/ui'

const client = createSessionClient('customer', appApiTarget(import.meta.env))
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
  CancelRequested: 'در انتظار ثبت لغو خرید',
  LatePaymentRefundDue: 'پرداخت پس از پایان مهلت دریافت شد. خرید ثبت نشده و وجه در انتظار بازپرداخت است.',
  Failed: 'خرید انجام نشد',
  Expired: 'مهلت پرداخت به پایان رسیده است',
  Confirmed: 'خرید با موفقیت ثبت شد',
  Refunded: 'خرید مرجوع شده است',
  PartiallyRefunded: 'بخشی از خرید مرجوع شده است',
}

const processing = ['CheckoutStarted', 'CreditReserved', 'ProcessingConfirmation', 'PendingResolution', 'CancelRequested']
const guidance: Record<string, string> = {
  PendingResolution: 'ممکن است نتیجه بعداً مشخص شود. از دکمه بررسی وضعیت استفاده کنید.',
  CancelRequested: 'لغو هنوز قطعی نیست. تا مشخص شدن نتیجه خرید، پرداخت دیگری انجام ندهید.',
  Failed: 'این سفارش تکمیل نشد. برای پیگیری یا دریافت لینک جدید با فروشگاه تماس بگیرید.',
  Cancelled: 'برای خرید دوباره، از فروشگاه لینک جدید بخواهید.',
  Expired: 'این لینک دیگر قابل استفاده نیست. برای ادامه، لینک تازه‌ای از فروشگاه دریافت کنید.',
  Confirmed: 'برای دیدن رسید و اقساط، بخش «خریدهای من» را در برنامه مشتری باز کنید.',
}

function Breakdown({ initial, principal }: { initial: string; principal: string }) {
  return <dl className="checkout-facts">
    <div className="checkout-today"><dt>پرداخت امروز</dt><dd>{money(initial)}</dd></div>
    <div><dt>مبلغ تأمین مالی</dt><dd>{money(principal)}</dd></div>
  </dl>
}

function Preview({ option }: { option: Option }) {
  const projected = BigInt(option.availableRial) - BigInt(option.principalRial)
  return <section className="checkout-panel stack" aria-labelledby="checkout-preview-title">
    <h2 id="checkout-preview-title">برنامه پرداخت</h2>
    <Breakdown initial={option.initialRial} principal={option.principalRial} />
    {option.futureRial.length > 0 && <ol className="checkout-schedule" aria-label="اقساط بعدی">
      {option.futureRial.map((amount, index) => <li className="between" key={index}>
        <span>قسط {persianDigits(String(index + (option.initialRial === '0' ? 1 : 2)))} · {jalali(new Date(`${option.dueDates[index]}T00:00:00Z`))}</span>
        <strong>{money(amount)}</strong>
      </li>)}
    </ol>}
    <dl className="checkout-facts">
      <div><dt>اعتبار قابل استفاده پیش از خرید</dt><dd>{money(option.availableRial)}</dd></div>
      {projected >= 0n && <div><dt>اعتبار قابل استفاده برآوردی پس از رزرو</dt><dd>{money(projected.toString())}</dd></div>}
    </dl>
    <small>این مبلغ برآورد است. تا تأیید خرید، مصرف اعتبار قطعی نیست.</small>
  </section>
}

function Login({ done }: { done: () => void }) {
  const [mobile, setMobile] = useState('')
  const [challenge, setChallenge] = useState<{ challengeId: string; codeLength?: number; mockDelivery?: boolean }>()
  const [code, setCode] = useState('')
  const login = useMutation({
    mutationFn: async () => {
      if (!challenge) {
        const result = await client.post<NonNullable<typeof challenge>>(`${auth}/otp/request`, {
          mobile: normalizeMobile(mobile),
        })
        setChallenge(result)
      } else {
        await client.post(`${auth}/otp/verify`, { challengeId: challenge.challengeId, code: latinDigits(code) })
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
      <p>برای مشاهده اعتبار قابل استفاده برای این سفارش، با شماره موبایل خود وارد شوید.</p>
      {challenge ? (
        <>
          {challenge.mockDelivery && <small>
            شناسه درخواست آزمایشی: <bdi>{challenge.challengeId}</bdi>
          </small>}
          <Input
            label="کد تأیید"
            autoFocus
            autoComplete="one-time-code"
            inputMode="numeric"
            dir="ltr"
            required
            maxLength={challenge.codeLength ?? 6}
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
          disabled={login.isPending}
          onClick={() => {
            setChallenge(undefined)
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
  const [unacknowledged, setUnacknowledged] = useState(false)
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
      (processing.includes(q.state.data?.status ?? '') || (unacknowledged && q.state.data?.status === 'AwaitingInitialPayment'))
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
    onSuccess: (data) => { setUnacknowledged(false); cache.setQueryData(key, data) },
    onError: (error, command) => {
      if (command === 'pay' && (!(error instanceof ApiError) || error.kind !== 'http' || !error.status || error.status >= 500))
        setUnacknowledged(true)
      void order.refetch()
    },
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
    return <section className="stack"><h1>نشست پرداخت معتبر نیست</h1><p>لینک پرداخت را با فروشگاه بررسی کنید.</p></section>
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
      <header className="checkout-panel checkout-order stack">
        <h1>{view.merchantName}</h1>
        <small>شماره سفارش <bdi>{view.number}</bdi></small>
        <p>مبلغ کل خرید: <strong>{money(view.grossRial)}</strong></p>
      </header>
      {view.status === 'AwaitingCustomer' ? (
        <>
          <fieldset className="stack">
            <legend>اعتبار قابل استفاده برای این خرید</legend>
            {view.options.map((o) => (
              <label key={o.facilityId} className="checkout-option">
                <input
                  type="radio"
                  name="facility"
                  checked={selected === o.facilityId}
                  onChange={() => {
                    select(o.facilityId)
                    setAccept(false)
                  }}
                />
                <span>{o.productName} · قابل استفاده: {money(o.availableRial)}</span>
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
              <Preview option={option} />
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
          {view.initialRial !== null && view.principalRial !== null && <Breakdown initial={view.initialRial} principal={view.principalRial} />}
          {guidance[view.status] && <p>{guidance[view.status]}</p>}
          {view.status === 'AwaitingInitialPayment' && (
            <>
                <Select label="سناریوی شبیه‌ساز" value={scenario} disabled={action.isPending || unacknowledged} onChange={(e) => setScenario(e.target.value)}>
                  <option value="success">پرداخت موفق</option>
                  <option value="failure">پرداخت ناموفق</option>
                  <option value="delayed">تأیید با تأخیر</option>
                  <option value="unknown">نتیجه نامشخص</option>
                  <option value="timeout">پایان مهلت پاسخ</option>
                </Select>
              <Button disabled={action.isPending || unacknowledged} onClick={() => action.mutate('pay')}>
                پرداخت آزمایشی
              </Button>
              <Button
                variant="outline"
                disabled={action.isPending || unacknowledged}
                onClick={() => action.mutate('cancel')}
              >
                لغو خرید
              </Button>
            </>
          )}
          {(processing.includes(view.status) || (unacknowledged && view.status === 'AwaitingInitialPayment')) && (
            <Button variant="outline" onClick={() => void order.refetch()}>
              بررسی وضعیت پرداخت
            </Button>
          )}
        </>
      )}
      {unacknowledged && view.status === 'AwaitingInitialPayment' && <Alert tone="warning">پاسخ پرداخت دریافت نشد. وضعیت را بررسی کنید و پرداخت را تکرار نکنید.</Alert>}
      {action.isError && !unacknowledged && <p role="alert">درخواست تکمیل نشد. وضعیت سفارش را بررسی کنید.</p>}
    </section>
  )
}
