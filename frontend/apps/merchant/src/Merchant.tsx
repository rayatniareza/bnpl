import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router'
import {
  QueryClient,
  QueryClientProvider,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'
import {
  BarChart3,
  Bell,
  Building2,
  Cable,
  CreditCard,
  FileBadge,
  FileText,
  Info,
  LayoutDashboard,
  Link2,
  Receipt,
  ShoppingBag,
  Store,
  Undo2,
  Users,
  Wallet,
  type LucideIcon,
} from 'lucide-react'
import { Alert, Button, Card, DateDisplay, EmptyState, ErrorState, Spinner } from '@ry/ui'
import { AccessLayout, Connection, Information, Planned } from '@ry/shell'
import { Portal } from '@ry/shell/portal'
import { ApiError } from '@ry/api-client'
import {
  api,
  auth,
  can,
  hasMerchantWideOwnership,
  MerchantContext,
  MerchantIdentityContext,
  message,
  root,
  type Identity,
  type Membership,
  type Session,
} from './api'
import { CreateOrder, OrderDetail, Orders, Payables, RefundOrders, Transactions } from './Orders'
import { Login, Password } from './AuthForms'
import { Business, Dashboard } from './Business'
import { Branches, BranchDetails, Contracts, Terminals, TerminalDetails } from './Operations'
import { BankAccounts, UsersPage } from './Administration'
import { MerchantNotifications } from './Notifications'
import { ConnectionSettings } from './ConnectionSettings'
import { SalesOverview } from './SalesOverview'
import { SettlementStatement, SettlementStatements } from './SettlementStatements'

const title = 'پنل پذیرندگان'
const features = [
  { path: '/sales', title: 'فروش', icon: Store },
  { path: '/orders', title: 'سفارش‌ها', icon: ShoppingBag },
  { path: '/transactions', title: 'تراکنش‌ها', icon: Receipt },
  { path: '/links', title: 'ایجاد لینک پرداخت', icon: Link2 },
  { path: '/refunds', title: 'مرجوعی‌ها', icon: Undo2 },
  { path: '/settlement', title: 'تسویه‌حساب', icon: Wallet },
  { path: '/reports', title: 'گزارش‌ها', icon: BarChart3 },
  { path: '/connection', title: 'تنظیمات اتصال', icon: Cable },
]
const scopedPages: {
  path: string
  title: string
  icon: LucideIcon
  permission: string
  element: ReactNode
}[] = [
  {
    path: '/profile',
    title: 'اطلاعات کسب‌وکار',
    icon: Store,
    permission: 'profile.read',
    element: <Business />,
  },
  {
    path: '/branches',
    title: 'شعب',
    icon: Building2,
    permission: 'branches.read',
    element: <Branches />,
  },
  {
    path: '/branches/:id',
    title: 'جزئیات شعبه',
    icon: Building2,
    permission: 'branches.read',
    element: <BranchDetails />,
  },
  {
    path: '/terminals',
    title: 'ترمینال‌ها',
    icon: CreditCard,
    permission: 'terminals.read',
    element: <Terminals />,
  },
  {
    path: '/terminals/:id',
    title: 'مشخصات ترمینال',
    icon: CreditCard,
    permission: 'terminals.read',
    element: <TerminalDetails />,
  },
  {
    path: '/contracts',
    title: 'قراردادها',
    icon: FileText,
    permission: 'contracts.read',
    element: <Contracts />,
  },
  {
    path: '/bank-accounts',
    title: 'حساب‌های بانکی',
    icon: Wallet,
    permission: 'accounts.read',
    element: <BankAccounts />,
  },
  {
    path: '/users',
    title: 'کاربران و دسترسی‌ها',
    icon: Users,
    permission: 'users.read',
    element: <UsersPage />,
  },
]
const identityKey = ['merchant-session']

function PrivateCache({ children }: { children: ReactNode }) {
  const [cache] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: { retry: false, gcTime: 0, networkMode: 'always' },
          mutations: { retry: false, gcTime: 0, networkMode: 'always' },
        },
      }),
  )
  useEffect(() => () => cache.clear(), [cache])
  return <QueryClientProvider client={cache}>{children}</QueryClientProvider>
}

function LoginShell({ children }: { children: ReactNode }) {
  return (
    <AccessLayout title={title} eyebrow="فضای کاری پذیرندگان" heading="فروش اعتباری با رای" description="سفارش ثبت کنید، لینک پرداخت بسازید و وضعیت مطالبات فروشگاه را پیگیری کنید.">
      <div className="row"><Connection /></div>
      {children}
    </AccessLayout>
  )
}

function Exit({ onLogout }: { onLogout: () => void }) {
  const exit = useMutation({
    mutationFn: () => api.post<void>(`${auth}/logout`),
    onSuccess: onLogout,
  })
  return (
    <>
      {exit.error && <Alert tone="danger">{message(exit.error)}</Alert>}
      <Button
        data-testid="merchant-logout"
        variant="outline"
        disabled={exit.isPending}
        onClick={() => exit.mutate()}
      >
        خروج
      </Button>
    </>
  )
}

function Account({ identity, onLogout }: { identity: Identity; onLogout: () => void }) {
  const sessions = useQuery({
    queryKey: ['sessions'],
    queryFn: ({ signal }) => api.get<Session[]>(`${auth}/sessions`, signal),
  })
  const revoke = useMutation({
    mutationFn: (id: string) => api.delete(`${auth}/sessions/${encodeURIComponent(id)}`),
    onSuccess: () => sessions.refetch(),
  })
  const exitAll = useMutation({
    mutationFn: () => api.post<void>(`${auth}/logout-all`),
    onSuccess: onLogout,
  })
  return (
    <>
      <Card className="stack">
        <h2>حساب کاربری</h2>
        <p>
          نام کاربری: <bdi dir="ltr">{identity.username}</bdi>
        </p>
        <Button asChild variant="outline">
          <Link to="/password">تغییر رمز عبور</Link>
        </Button>
      </Card>
      <h2>نشست‌های فعال</h2>
      {sessions.isPending ? (
        <Spinner />
      ) : sessions.isError ? (
        <ErrorState message={message(sessions.error)} retry={sessions.refetch} />
      ) : (
        <>
          {sessions.data.length === 0 && (
            <EmptyState title="نشستی برای نمایش نیست">
              نشست‌های فعال در این بخش نمایش داده می‌شوند.
            </EmptyState>
          )}
          {sessions.data.map((item) => (
            <Card className="stack" key={item.id}>
              <div className="between">
                <strong>{item.device === 'Mobile' ? 'تلفن همراه' : 'مرورگر وب'}</strong>
                {item.current ? (
                  <span>این دستگاه</span>
                ) : (
                  <Button
                    variant="outline"
                    disabled={revoke.isPending}
                    onClick={() => revoke.mutate(item.id)}
                  >
                    قطع دسترسی
                  </Button>
                )}
              </div>
              <div className="between">
                <span>
                  آخرین فعالیت: <DateDisplay value={new Date(item.lastSeenAt)} />
                </span>
                <bdi dir="ltr">{item.ipAddress}</bdi>
              </div>
            </Card>
          ))}
        </>
      )}
      {(revoke.error || exitAll.error) && (
        <Alert tone="danger">{message(revoke.error || exitAll.error)}</Alert>
      )}
      <Button variant="danger" disabled={exitAll.isPending} onClick={() => exitAll.mutate()}>
        خروج از همه دستگاه‌ها
      </Button>
    </>
  )
}

function Workspace({
  identity,
  onSession,
  onLogout,
}: {
  identity: Identity
  onSession: (value: Identity) => void
  onLogout: () => void
}) {
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const memberships = useQuery({
    queryKey: ['merchant-memberships'],
    queryFn: ({ signal }) => api.get<Membership[]>(`${root}/memberships`, signal),
  })
  const [selected, setSelected] = useState<string>()
  const options = memberships.isError
    ? []
    : (memberships.data?.filter((item) => item.status === 'Active') ?? [])
  const membership =
    options.find((item) => item.merchantId === selected) ??
    (options.length === 1 ? options[0] : undefined)
  const choose = (item: Membership) => {
    setSelected(item.merchantId)
    navigate('/', { replace: true })
  }
  const items = [
    { path: '/', title: 'داشبورد', icon: LayoutDashboard },
    ...(membership
      ? scopedPages.filter((page) => !page.path.includes(':') && can(membership, page.permission))
      : []),
    ...(options.length > 1
      ? [{ path: '/merchant', title: 'انتخاب پذیرنده', icon: Building2 }]
      : []),
    { path: '/account', title: 'حساب و نشست‌ها', icon: FileBadge },
    ...features.filter(item => item.path !== '/connection' || (membership && hasMerchantWideOwnership(membership))),
    ...(membership && hasMerchantWideOwnership(membership) ? [{ path: '/notifications', title: 'اعلان‌های پذیرنده', icon: Bell }] : []),
    { path: '/info', title: 'درباره برنامه', icon: Info },
  ]
  const detailTitle = scopedPages.find(
    (page) => page.path.includes(':') && pathname.startsWith(page.path.split(':')[0]!),
  )?.title
  const select = memberships.isPending ? (
    <Spinner />
  ) : memberships.isError ? (
    <ErrorState message={message(memberships.error)} retry={memberships.refetch} />
  ) : options.length ? (
    <Card className="stack">
      <h2>پذیرنده موردنظر را انتخاب کنید</h2>
      <div className="cards" data-testid="merchant-select">
        {options.map((item) => (
          <Button
            variant="outline"
            key={item.merchantId}
            data-testid={`merchant-select-${item.merchantId}`}
            onClick={() => choose(item)}
          >
            {item.displayName} · <bdi dir="ltr">{item.merchantNumber}</bdi>
          </Button>
        ))}
      </div>
    </Card>
  ) : (
    <EmptyState title="پذیرنده‌ای در دسترس نیست">
      برای بررسی دسترسی خود با مدیر پذیرنده تماس بگیرید.
    </EmptyState>
  )
  const scoped = (child: ReactNode) =>
    membership ? (
      <MerchantContext.Provider value={membership}>{child}</MerchantContext.Provider>
    ) : (
      select
    )

  return (
    <Portal
      variant="merchant"
      title={title}
      items={items}
      pageTitle={
        pathname === '/password'
          ? 'تغییر رمز عبور'
          : pathname === '/merchant'
            ? 'انتخاب پذیرنده'
            : detailTitle
      }
      actions={<Exit onLogout={onLogout} />}
    >
      {membership && !['/merchant', '/password', '/account'].includes(pathname) && (
        <div className="between merchant-context">
          <strong>
            {membership.displayName} · <bdi dir="ltr">{membership.merchantNumber}</bdi>
          </strong>
          {options.length > 1 && (
            <Button asChild variant="ghost">
              <Link to="/merchant">تغییر پذیرنده</Link>
            </Button>
          )}
        </div>
      )}
      <PrivateCache key={membership?.merchantId ?? 'no-merchant'}>
        <MerchantIdentityContext.Provider value={identity}>
          <Routes>
            <Route path="/merchant" element={select} />
            <Route path="/" element={scoped(<Dashboard />)} />
            <Route path="/account" element={<Account identity={identity} onLogout={onLogout} />} />
            <Route path="/sessions" element={<Navigate to="/account" replace />} />
            <Route path="/password" element={<Password onSession={onSession} forced={false} />} />
            <Route path="/info" element={<Information />} />
            {scopedPages.map((page) => (
              <Route
                key={page.path}
                path={page.path}
                element={scoped(
                  membership && can(membership, page.permission) ? (
                    page.element
                  ) : (
                    <ErrorState message="اجازه دسترسی به این بخش را ندارید." />
                  ),
                )}
              />
            ))}
            <Route path="/orders" element={scoped(<Orders />)} />
            <Route path="/orders/:id" element={scoped(<OrderDetail />)} />
            <Route path="/transactions" element={scoped(<Transactions />)} />
            <Route path="/sales" element={scoped(<SalesOverview standalone />)} />
            <Route path="/reports" element={scoped(<SalesOverview standalone />)} />
            <Route path="/links" element={scoped(<CreateOrder />)} />
            <Route path="/settlement" element={scoped(<Payables />)} />
            <Route path="/settlement/statements" element={scoped(membership?.branchId === null
              ? <SettlementStatements /> : <ErrorState message="صورت‌حساب‌ها فقط با دسترسی کل پذیرنده قابل مشاهده‌اند." />)} />
            <Route path="/settlement/statements/:id" element={scoped(membership?.branchId === null
              ? <SettlementStatement /> : <ErrorState message="صورت‌حساب‌ها فقط با دسترسی کل پذیرنده قابل مشاهده‌اند." />)} />
            <Route path="/notifications" element={scoped(membership && hasMerchantWideOwnership(membership)
              ? <MerchantNotifications /> : <ErrorState message="اجازه دسترسی به این بخش را ندارید." />)} />
            <Route path="/connection" element={scoped(membership && hasMerchantWideOwnership(membership)
              ? <ConnectionSettings /> : <ErrorState message="اجازه دسترسی به این بخش را ندارید." />)} />
            <Route path="/refunds" element={scoped(<RefundOrders />)} />
            {features
              .filter(
                (item) => !['/orders', '/links', '/settlement', '/refunds', '/connection', '/transactions', '/sales', '/reports'].includes(item.path),
              )
              .map((item) => (
                <Route key={item.path} path={item.path} element={<Planned {...item} />} />
              ))}
            <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </MerchantIdentityContext.Provider>
      </PrivateCache>
    </Portal>
  )
}

export function Merchant() {
  const outer = useQueryClient()
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const [expired, setExpired] = useState(false)
  const channel = useRef<BroadcastChannel | null>(null)
  const session = useQuery({
    queryKey: identityKey,
    queryFn: async ({ signal }) => {
      const status = await api.get<{ authenticated: boolean }>(`${auth}/status`, signal)
      if (!status.authenticated) return null
      try {
        return await api.get<Identity>(`${auth}/me`, signal)
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) return null
        throw error
      }
    },
    staleTime: 0,
    gcTime: 0,
    networkMode: 'always',
  })

  useEffect(() => {
    const expire = () => {
      void outer.cancelQueries({ queryKey: identityKey })
      outer.setQueryData(identityKey, null)
      setExpired(true)
      navigate('/login', { replace: true })
    }
    const sync =
      typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel('ry-merchant-session') : null
    channel.current = sync
    if (sync) sync.onmessage = () => void outer.resetQueries({ queryKey: identityKey })
    window.addEventListener('ry:expired', expire)
    return () => {
      window.removeEventListener('ry:expired', expire)
      sync?.close()
      channel.current = null
    }
  }, [outer, navigate])

  const expiresAt = session.data?.expiresAt
  useEffect(() => {
    if (!expiresAt) return
    const ms = Date.parse(expiresAt) - Date.now()
    if (!Number.isFinite(ms) || ms > 2147483647) return
    const timer = window.setTimeout(
      () => window.dispatchEvent(new Event('ry:expired')),
      Math.max(ms, 0),
    )
    return () => window.clearTimeout(timer)
  }, [expiresAt])

  function changeSession(value: Identity | null) {
    void outer.cancelQueries({ queryKey: identityKey })
    outer.setQueryData(identityKey, value)
    setExpired(false)
    channel.current?.postMessage('changed')
    navigate(!value ? '/login' : value.mustChangePassword ? '/password' : '/', { replace: true })
  }
  const logout = () => changeSession(null)

  if (session.isPending)
    return (
      <LoginShell>
        <Spinner label="در حال بررسی ورود" />
      </LoginShell>
    )
  if (session.isError)
    return (
      <LoginShell>
        <ErrorState message={message(session.error)} retry={session.refetch} />
      </LoginShell>
    )
  if (!session.data)
    return pathname === '/login' ? (
      <LoginShell>
        {expired && <Alert>نشست شما پایان یافته است. دوباره وارد شوید.</Alert>}
        <Login onSession={changeSession} />
      </LoginShell>
    ) : (
      <Navigate to="/login" replace />
    )
  if (session.data.mustChangePassword)
    return pathname === '/password' ? (
      <LoginShell>
        <Password forced onSession={changeSession} />
        <Exit onLogout={logout} />
      </LoginShell>
    ) : (
      <Navigate to="/password" replace />
    )
  return (
    <PrivateCache key={session.data.sessionId}>
      <Workspace identity={session.data} onSession={changeSession} onLogout={logout} />
    </PrivateCache>
  )
}
