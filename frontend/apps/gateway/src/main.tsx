import { Link, Route, Routes, useParams } from 'react-router'
import { Headphones, ShieldCheck, TicketX } from 'lucide-react'
import { Button, Card, ErrorState, Spinner } from '@ry/ui'
import { Brand, mount, useApi, useOnline } from '@ry/shell'
import { ApiError } from '@ry/api-client'
import { useEffect, useState } from 'react'
import { Payment } from './Payment'
import './checkout.css'

const messages = {
  invalid: 'نشست پرداخت معتبر نیست',
  expired: 'مهلت پرداخت به پایان رسیده است',
  network: 'ارتباط با درگاه برقرار نشد',
  error: 'بررسی نشست ممکن نیست',
  unavailable: 'پرداخت هنوز فعال نیست',
}
type State = keyof typeof messages | 'loading'
function Checkout() {
  const { sessionId } = useParams(),
    online = useOnline(),
    api = useApi()
  const [attempt, setAttempt] = useState(0),
    [state, setState] = useState<State>('loading')
  useEffect(() => {
    if (sessionId && /^[A-F0-9]{64}$/.test(sessionId)) return
    if (import.meta.env.DEV && sessionId === 'expired') {
      setState('expired')
      return
    }
    if (!sessionId || !/^[a-zA-Z0-9_-]{16,128}$/.test(sessionId)) {
      setState('invalid')
      return
    }
    if (!online) {
      setState('network')
      return
    }
    const controller = new AbortController()
    setState('loading')
    // Legacy links probe service availability only. Never transmit a session ID to health.
    api
      .live(controller.signal)
      .then((result) => {
        if (!controller.signal.aborted)
          setState(result.status === 'Healthy' ? 'unavailable' : 'error')
      })
      .catch((error) => {
        if (controller.signal.aborted) return
        setState(
          error instanceof ApiError && ['network', 'timeout'].includes(error.kind)
            ? 'network'
            : 'error',
        )
      })
    return () => controller.abort()
  }, [sessionId, api, online, attempt])
  if (sessionId && /^[A-F0-9]{64}$/.test(sessionId))
    return <Payment key={sessionId} token={sessionId} />
  if (state === 'loading') return <Spinner label="در حال بررسی نشست پرداخت" />
  return (
    <>
      <TicketX size={64} className="text-warning bg-caution rounded-full p-4" />
      <h1>{messages[state]}</h1>
      {state === 'network' || state === 'error' ? (
        <ErrorState
          message="اتصال خود را بررسی و دوباره تلاش کنید."
          retry={() => setAttempt((a) => a + 1)}
        />
      ) : (
        <p>برای ادامه خرید، از طریق فروشگاه و با لینک پرداخت معتبر وارد شوید.</p>
      )}
      {sessionId && (
        <Button asChild variant="outline">
          <Link to="/">بازگشت به صفحه درگاه</Link>
        </Button>
      )}
    </>
  )
}
function Gateway() {
  return (
    <div className="checkout-shell min-h-dvh flex flex-col items-center gap-6 p-4">
      <header className="checkout-brand"><Brand title="درگاه پرداخت رای" /></header>
      <main className="checkout-frame stack">
        <p className="checkout-development">درگاه پرداخت آزمایشی · بدون جابه‌جایی وجه واقعی</p>
        <Card className="stack text-center justify-items-center">
          <Routes>
            <Route path="/checkout/:sessionId" element={<Checkout />} />
            <Route path="*" element={<Checkout />} />
          </Routes>
        </Card>
      </main>
      <footer className="stack text-center max-w-sm">
        <small className="row justify-center">
          <ShieldCheck size={18} />
          در این صفحه اطلاعات بانکی وارد نکنید.
        </small>
        <small className="row justify-center">
          <Headphones size={18} />
          برای پیگیری خرید با پشتیبانی فروشگاه تماس بگیرید.
        </small>
      </footer>
    </div>
  )
}
mount(<Gateway />, import.meta.env.VITE_API_URL)
