import { createContext, useContext, useSyncExternalStore, type ReactNode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Link } from 'react-router'
import { QueryClient, QueryClientProvider, useQuery } from '@tanstack/react-query'
import { appApiTarget, createClient } from '@ry/api-client'
import { Button, Card, DateDisplay, EmptyState, ErrorState, Spinner, StatusIndicator } from '@ry/ui'
import type { LucideIcon } from 'lucide-react'
import wordmark from './wordmark-draft.svg?no-inline'
import reversedWordmark from './wordmark-draft-white.svg?no-inline'
import './style.css'

const Api = createContext<ReturnType<typeof createClient> | null>(null)
export const useApi = () => useContext(Api)!
export function mount(app: ReactNode) {
  const basename = import.meta.env.RY_HTTP_DEMO === '1' ? import.meta.env.BASE_URL : '/'
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false, staleTime: 15000 }, mutations: { retry: false } },
  })
  createRoot(document.getElementById('root')!).render(
    <Api.Provider value={createClient(appApiTarget(import.meta.env))}>
      <QueryClientProvider client={client}>
        <BrowserRouter basename={basename}>{app}</BrowserRouter>
      </QueryClientProvider>
    </Api.Provider>,
  )
}
export const brandName = 'خانه اعتبار'

export function BrandLogo({ reversed = false }: { reversed?: boolean }) {
  return <img className="brand-wordmark" src={reversed ? reversedWordmark : wordmark} alt={brandName} width="392" height="108" />
}

export function Brand({ title, reversed = false }: { title?: string; reversed?: boolean }) {
  return (
    <Link className="brand" to="/">
      <BrandLogo reversed={reversed} />
      {title}
    </Link>
  )
}

export function AccessLayout({ title, eyebrow, heading, description, children }: {
  title: string; eyebrow: string; heading: string; description: string; children: ReactNode
}) {
  return <main className="access-layout">
    <header className="access-intro stack">
      <Brand title={title} reversed />
      <div className="stack">
        <p className="access-eyebrow">{eyebrow}</p>
        <p className="access-heading">{heading}</p>
        <p className="access-description">{description}</p>
      </div>
    </header>
    <div className="access-content stack">{children}</div>
  </main>
}
function subscribe(callback: () => void) {
  window.addEventListener('offline', callback)
  window.addEventListener('online', callback)
  return () => {
    window.removeEventListener('offline', callback)
    window.removeEventListener('online', callback)
  }
}
export function useOnline() {
  return useSyncExternalStore(subscribe, () => navigator.onLine)
}
export function Connection() {
  const api = useApi(),
    online = useOnline()
  const live = useQuery({
    queryKey: ['live'],
    queryFn: ({ signal }) => api.live(signal),
    refetchInterval: 30000,
  })
  if (!online) return <StatusIndicator tone="warning">آفلاین</StatusIndicator>
  if (live.isPending) return <StatusIndicator>در حال بررسی</StatusIndicator>
  if (live.isError || live.data.status !== 'Healthy')
    return (
      <button className="min-h-11" title="تلاش دوباره" onClick={() => live.refetch()}>
        <StatusIndicator tone="danger">خطای اتصال · تلاش دوباره</StatusIndicator>
      </button>
    )
  return <StatusIndicator tone="success">متصل</StatusIndicator>
}
export function Information() {
  const api = useApi(),
    online = useOnline()
  const info = useQuery({ queryKey: ['info'], queryFn: ({ signal }) => api.info(signal) })
  if (!online) return <ErrorState message="به اینترنت متصل نیستید." />
  if (info.isPending) return <Spinner />
  if (info.isError)
    return <ErrorState message="دریافت اطلاعات سامانه ممکن نیست." retry={info.refetch} />
  const { product, environment, version, serverTimeUtc } = info.data
  return (
    <Card className="stack">
      <h2>اطلاعات سامانه</h2>
      <dl className="details">
        {Object.entries({ محصول: product, نسخه: version, محیط: environment }).map(
          ([label, value]) => (
            <div key={label}>
              <dt>{label}</dt>
              <dd>
                <bdi dir="ltr">{value}</bdi>
              </dd>
            </div>
          ),
        )}
        <div>
          <dt>تاریخ سرور</dt>
          <dd>
            <DateDisplay value={new Date(serverTimeUtc)} />
          </dd>
        </div>
      </dl>
    </Card>
  )
}
export function Planned({ title, icon }: { title: string; icon: LucideIcon }) {
  return (
    <Card className="text-center">
      <EmptyState icon={icon} title={`${title} در دست توسعه است`}>
        این بخش در نسخه‌های آینده در دسترس قرار می‌گیرد.
      </EmptyState>
      <Button variant="outline" asChild>
        <Link to="/">بازگشت به خانه</Link>
      </Button>
    </Card>
  )
}
