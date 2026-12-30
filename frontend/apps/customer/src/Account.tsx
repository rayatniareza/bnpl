import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router'
import { QueryClient, QueryClientProvider, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, Button, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { ApiError } from '@ry/api-client'
import { api, auth, me, message, usePrivate, type Identity, type Customer } from './api'
import { Login } from './Login'
import { Dashboard, Profile, QuickServices, Sessions } from './Profile'
import { EditProfile } from './EditProfile'
import { Kyc } from './Kyc'
import { Documents } from './Documents'
import { Organizations } from './Organizations'
import { Credit } from './Credit'
import { InitialPaymentReceipt, PurchaseDetail, Purchases } from './Purchases'
import { Stores } from './Stores'
import { Notifications } from './Notifications'
import { HomeFinances } from './HomeFinances'
import { SupportCenter } from './Support'

const identityKey = ['customer-session']
const channel = 'ry-customer-session'

function Welcome() {
  return (
    <section className="customer-welcome">
      <div className="stack">
        <p className="access-eyebrow">خرید اعتباری</p>
        <h1>امروز انتخاب کن،<br />به‌مرور پرداخت کن</h1>
        <p>برای دیدن اعتبار و اقساط یا پیگیری احراز هویت، با شماره همراه وارد شوید.</p>
        <div><Button asChild><Link to="/login">ورود یا ثبت‌نام</Link></Button></div>
      </div>
      <aside className="customer-guide stack" aria-label="راهنمای خرید اعتباری">
        <h2>خرید با خانه اعتبار چگونه است؟</h2>
        <ol>
          <li>لینک پرداخت را از فروشگاه بگیرید.</li>
          <li>اعتبار و برنامه اقساط را در درگاه بررسی کنید.</li>
          <li>خرید ثبت‌شده و سررسیدها را در حساب خود ببینید.</li>
        </ol>
      </aside>
    </section>
  )
}

function PrivateRoutes({ onLogout }: { onLogout: () => void }) {
  const profile = usePrivate<Customer>(me)
  if (profile.isPending) return <Spinner />
  if (profile.isError) return <ErrorState message={message(profile.error)} retry={profile.refetch} />
  const customer = profile.data
  return <Routes>
    <Route path="/" element={<><Dashboard customer={customer} />{customer.kycStatus === 'Approved' && <HomeFinances />}<QuickServices /></>} />
    <Route path="/profile" element={<Profile customer={customer} onLogout={onLogout} />} />
    <Route path="/profile/edit" element={<EditProfile customer={customer} />} />
    <Route path="/profile/support" element={<SupportCenter />} />
    <Route path="/profile/support/new" element={<SupportCenter />} />
    <Route path="/profile/support/:id" element={<SupportCenter />} />
    <Route path="/sessions" element={<Sessions onLogout={onLogout} />} />
    <Route path="/kyc" element={<Kyc customer={customer} />} />
    <Route path="/documents" element={<Documents customer={customer} />} />
    <Route path="/organizations" element={<Organizations customer={customer} />} />
    <Route path="/organizations/:id" element={<Organizations customer={customer} />} />
    <Route path="/credit/*" element={<Credit customer={customer} />} />
    <Route path="/purchases" element={<Purchases />} />
    <Route path="/purchases/:id" element={<PurchaseDetail />} />
    <Route path="/purchases/:id/receipt" element={<InitialPaymentReceipt />} />
    <Route path="/stores" element={<Stores />} />
    <Route path="/notifications" element={<Notifications />} />
    <Route path="*" element={<Navigate to="/" replace />} />
  </Routes>
}

// Every authenticated session owns a separate cache, including in-flight mutations.
function PrivateScope({ children }: { children: ReactNode }) {
  const [cache] = useState(() => new QueryClient({ defaultOptions: {
    queries: { retry: false, gcTime: 0 },
    mutations: { retry: false, gcTime: 0, networkMode: 'always' },
  } }))
  useEffect(() => () => cache.clear(), [cache])
  return <QueryClientProvider client={cache}>{children}</QueryClientProvider>
}

export function Account() {
  const outer = useQueryClient()
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const [expired, setExpired] = useState(false)
  const broadcast = useRef<BroadcastChannel | null>(null)
  const identity = useQuery({
    queryKey: identityKey,
    queryFn: async ({ signal }) => {
      const { authenticated } = await api.get<{ authenticated: boolean }>(`${auth}/status`, signal)
      if (!authenticated) return null
      try {
        return await api.get<Identity>(`${auth}/me`, signal)
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) return null
        throw error
      }
    },
    gcTime: 0,
    staleTime: 0,
    networkMode: 'always',
  })
  useEffect(() => {
    const expire = () => {
      void outer.cancelQueries({ queryKey: identityKey })
      outer.setQueryData(identityKey, null)
      setExpired(true)
      navigate('/login', { replace: true })
    }
    window.addEventListener('ry:expired', expire)
    const sync = typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel(channel) : null
    broadcast.current = sync
    if (sync) sync.onmessage = () => void outer.resetQueries({ queryKey: identityKey })
    return () => {
      window.removeEventListener('ry:expired', expire)
      sync?.close()
      broadcast.current = null
    }
  }, [outer, navigate])
  const expiresAt = identity.data?.expiresAt
  useEffect(() => {
    if (!expiresAt) return
    const remaining = Date.parse(expiresAt) - Date.now()
    if (remaining > 2147483647) return
    const timer = window.setTimeout(() => window.dispatchEvent(new Event('ry:expired')), Math.max(remaining, 0))
    return () => window.clearTimeout(timer)
  }, [expiresAt])
  useEffect(() => {
    window.scrollTo(0, 0)
  }, [pathname])

  async function changeSession(next: Identity | null) {
    await outer.cancelQueries({ queryKey: identityKey })
    outer.setQueryData(identityKey, next)
    broadcast.current?.postMessage('changed')
    setExpired(false)
    navigate(next ? '/' : '/login', { replace: true })
  }
  if (identity.isPending) return <Spinner label="در حال بررسی ورود" />
  if (identity.isError) return <ErrorState message={message(identity.error)} retry={identity.refetch} />
  if (!identity.data) {
    if (pathname === '/') return <Welcome />
    if (pathname === '/credit') return <><PageHeader title="اعتبار" /><p>برای مشاهده اعتبار و درخواست طرح خرید اعتباری وارد شوید.</p><Button asChild><Link to="/login">ورود یا ثبت‌نام</Link></Button></>
    if (pathname !== '/login') return <Navigate to="/login" replace />
    return <>{expired && <Alert>نشست شما پایان یافته است. دوباره وارد شوید.</Alert>}<Login onLogin={changeSession} /></>
  }
  return <PrivateScope key={identity.data.sessionId}>
    <PrivateRoutes onLogout={() => changeSession(null)} />
  </PrivateScope>
}
