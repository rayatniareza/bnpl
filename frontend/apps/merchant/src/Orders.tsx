import { useState } from 'react'
import { QRCodeSVG } from 'qrcode.react'
import { Link } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Button, Card, EmptyState, ErrorState, Input, Spinner } from '@ry/ui'
import { formatToman, latinDigits } from '@ry/localization'
import {
  api,
  merchantPath,
  message,
  useMerchant,
  useMerchantQuery,
  type Branch,
  type Terminal,
} from './api'

type Order = {
  id: string
  number: string
  reference: string
  description: string
  status: string
  grossRial: string
  commissionRial: string
  merchantNetRial: string
  expiresAtUtc: string
  checkoutToken: string | null
}
const amount = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
const gateway = new URL(import.meta.env.VITE_GATEWAY_URL || 'http://localhost:5175').origin
const states: Record<string, string> = {
  AwaitingCustomer: 'در انتظار مشتری',
  CheckoutStarted: 'آغاز خرید',
  CreditReserved: 'رزرو اعتبار',
  AwaitingInitialPayment: 'در انتظار پرداخت',
  ProcessingConfirmation: 'در حال ثبت',
  Confirmed: 'تأیید شده',
  PendingResolution: 'نیاز به بررسی',
  Cancelled: 'لغو شده',
  Failed: 'ناموفق',
  Expired: 'منقضی',
  Refunded: 'مرجوعی کامل',
  PartiallyRefunded: 'مرجوعی جزئی',
}

function Sale({ order, refresh }: { order: Order; refresh: () => void }) {
  const { merchantId } = useMerchant()
  const [copy, setCopy] = useState('')
  const url = order.checkoutToken ? `${gateway}/checkout/${order.checkoutToken}` : null
  const cancel = useMutation({
    mutationFn: () => api.post(merchantPath(merchantId, `orders/${order.id}/cancel`)),
    onSuccess: refresh,
    retry: false,
  })
  return (
    <Card className="stack">
      <div className="between">
        <bdi>{order.number}</bdi>
        <strong>{states[order.status]}</strong>
      </div>
      <h2>
        فاکتور <bdi>{order.reference}</bdi>
      </h2>
      <p>{order.description}</p>
      <div className="between">
        <span>خرید</span>
        <b>{amount(order.grossRial)}</b>
      </div>
      <div className="between">
        <span>کارمزد قرارداد</span>
        <span>{amount(order.commissionRial)}</span>
      </div>
      <div className="between">
        <span>خالص در صورت تأیید</span>
        <span>{amount(order.merchantNetRial)}</span>
      </div>
      {url && (
        <>
          <p>
            اعتبار لینک تا{' '}
            {new Date(order.expiresAtUtc).toLocaleString('fa-IR', { timeZone: 'Asia/Tehran' })}
          </p>
          <QRCodeSVG value={url} size={176} marginSize={4} title="رمزینه لینک پرداخت" />
          <a href={url} target="_blank" rel="noreferrer" dir="ltr" className="break-all">
            {url}
          </a>
          <div className="row">
            <Button
              onClick={async () => {
                try {
                  await navigator.clipboard.writeText(url)
                  setCopy('لینک کپی شد')
                } catch {
                  setCopy('لینک را به‌صورت دستی کپی کنید')
                }
              }}
            >
              کپی لینک پرداخت
            </Button>
            <Button
              variant="outline"
              disabled={cancel.isPending}
              onClick={() => {
                if (window.confirm('سفارش لغو شود؟')) cancel.mutate()
              }}
            >
              لغو سفارش
            </Button>
          </div>
          <small role="status">{copy}</small>
          {cancel.isError && <p role="alert">{message(cancel.error)}</p>}
        </>
      )}
    </Card>
  )
}

export function CreateOrder() {
  const merchant = useMerchant()
  const branches = useMerchantQuery<Branch[]>('branches')
  const terminals = useMerchantQuery<Terminal[]>('terminals')
  const [branch, setBranch] = useState(merchant.branchId ?? '')
  const [key, setKey] = useState(() => crypto.randomUUID())
  const cache = useQueryClient()
  const create = useMutation({
    mutationFn: (data: FormData) =>
      api.post<Order>(
        merchantPath(merchant.merchantId, 'orders'),
        {
          reference: data.get('reference'),
          description: data.get('description'),
          branchId: branch,
          terminalId: data.get('terminalId'),
          validMinutes: Number(data.get('minutes')),
          amountRial: latinDigits(String(data.get('amount'))).replace(/[٬, ]/g, ''),
        },
        key,
      ),
    retry: false,
    onSuccess: () =>
      cache.invalidateQueries({ queryKey: [merchantPath(merchant.merchantId, 'orders')] }),
  })
  const reset = () => {
    setKey(crypto.randomUUID())
    create.reset()
  }
  if (create.data)
    return (
      <div className="stack">
        <Sale order={create.data} refresh={reset} />
        <Button onClick={reset}>سفارش جدید</Button>
      </div>
    )
  if (
    !['MerchantOwner', 'MerchantManager', 'BranchManager', 'Cashier'].includes(merchant.role) ||
    merchant.merchantStatus !== 'Active'
  )
    return (
      <EmptyState title="امکان ایجاد سفارش ندارید">
        وضعیت پذیرنده و دسترسی فروش را بررسی کنید.
      </EmptyState>
    )
  if (branches.isError || terminals.isError)
    return (
      <ErrorState
        message="دریافت شعب و ترمینال‌ها ممکن نشد"
        retry={() => {
          void branches.refetch()
          void terminals.refetch()
        }}
      />
    )
  return (
    <Card>
      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault()
          if (!create.isPending) create.mutate(new FormData(e.currentTarget))
        }}
      >
        <h2>ایجاد سفارش آزمایشی</h2>
        <Input name="reference" label="شماره فاکتور پذیرنده" required maxLength={100} />
        <Input name="amount" label="مبلغ خرید (ریال)" inputMode="numeric" dir="ltr" required />
        <Input name="description" label="شرح سفارش" required maxLength={500} />
        <label>
          شعبه
          <select
            required
            className="w-full p-3"
            value={branch}
            onChange={(e) => setBranch(e.target.value)}
          >
            <option value="">انتخاب شعبه</option>
            {branches.data
              ?.filter((b) => b.status === 'Active')
              .map((b) => (
                <option key={b.id} value={b.id}>
                  {b.branchName}
                </option>
              ))}
          </select>
        </label>
        <label>
          ترمینال
          <select required name="terminalId" className="w-full p-3" key={branch}>
            <option value="">انتخاب ترمینال</option>
            {terminals.data
              ?.filter((t) => t.branchId === branch && t.status === 'Active')
              .map((t) => (
                <option key={t.id} value={t.id}>
                  {t.terminalName}
                </option>
              ))}
          </select>
        </label>
        <Input
          type="number"
          name="minutes"
          label="اعتبار لینک (دقیقه)"
          min={1}
          max={1440}
          defaultValue={60}
          required
        />
        {create.isError && <p role="alert">{message(create.error)}</p>}
        <Button type="submit" disabled={create.isPending}>
          ایجاد سفارش و لینک پرداخت
        </Button>
      </form>
    </Card>
  )
}

export function Orders() {
  const orders = useMerchantQuery<Order[]>('orders')
  if (orders.isPending) return <Spinner />
  if (orders.isError) return <ErrorState message={message(orders.error)} retry={orders.refetch} />
  return (
    <section className="stack">
      <div className="row">
        <Button asChild>
          <Link to="/links">ایجاد سفارش</Link>
        </Button>
        <Button variant="outline" onClick={() => void orders.refetch()}>
          تازه‌سازی
        </Button>
      </div>
      {orders.data.length === 0 ? (
        <EmptyState title="هنوز سفارشی ثبت نشده است">
          برای شروع فروش آزمایشی لینک پرداخت بسازید.
        </EmptyState>
      ) : (
        <div className="cards">
          {orders.data.map((x) => (
            <Sale key={x.id} order={x} refresh={() => void orders.refetch()} />
          ))}
        </div>
      )}
    </section>
  )
}
