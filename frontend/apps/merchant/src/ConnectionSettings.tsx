import { useState } from 'react'
import { useMutation } from '@tanstack/react-query'
import { Button, Card, Checkbox, EmptyState, ErrorState, PageHeader, Select, Spinner } from '@ry/ui'
import { api, merchantPath, message, useMerchant, useMerchantQuery, type Terminal } from './api'

const rights = {
  create: 'ایجاد سفارش', read: 'استعلام سفارش', cancel: 'لغو سفارش', refund: 'درخواست مرجوعی', webhooks: 'اعلان سروری آزمایشی',
}
type Client = { id: string; terminalId: string; scopes: string[]; subscribed: boolean; revoked: boolean; credential: string | null }
type Action = { terminalId: string; scopes: string[] } | { id: string; change: 'rotate' | 'revoke' }

export function ConnectionSettings() {
  const { merchantId } = useMerchant()
  const clients = useMerchantQuery<Client[]>('clients')
  const terminals = useMerchantQuery<Terminal[]>('terminals')
  const [credential, setCredential] = useState<string>()
  const action = useMutation({
    mutationFn: async (input: Action) => {
      setCredential(undefined)
      const { credential } = 'change' in input
        ? await api.post<Client>(merchantPath(merchantId, `clients/${input.id}/${input.change}`))
        : await api.post<Client>(merchantPath(merchantId, 'clients'), input)
      if (credential) setCredential(credential)
    },
    retry: false,
    onSuccess: async () => { await clients.refetch() },
  })
  const active = terminals.data?.filter(t => t.status === 'Active') ?? []
  const [scopes, setScopes] = useState<string[]>([])
  return <section className="stack">
    <PageHeader title="تنظیمات اتصال" />
    <p>اعتبارنامه آزمایشی به یک ترمینال و مجوزهای انتخاب‌شده محدود است. آن را فقط در سمت سرور نگه دارید. برای اعلان‌های سروری، تنها گیرنده محلی <bdi>local:ry-test</bdi> پشتیبانی می‌شود.</p>
    {action.isError && <p role="alert">{message(action.error)}</p>}
    {credential && <Card className="stack">
      <h2>اعتبارنامه جدید</h2>
      <p>این مقدار فقط در همین مرحله نمایش داده می‌شود. آن را در مخزن کد، مرورگر یا گزارش ذخیره نکنید.</p>
      <code className="break-all" dir="ltr">{credential}</code>
      <Button variant="outline" onClick={() => setCredential(undefined)}>پنهان کردن اعتبارنامه</Button>
    </Card>}
    {terminals.isPending ? <Spinner /> : terminals.isError ? <ErrorState message={message(terminals.error)} retry={terminals.refetch} />
      : active.length ? <Card><form className="stack" onSubmit={event => {
        event.preventDefault()
        const terminalId = String(new FormData(event.currentTarget).get('terminalId') ?? '')
        if (terminalId && scopes.length && !action.isPending) action.mutate({ terminalId, scopes })
      }}>
        <h2>صدور اعتبارنامه آزمایشی</h2>
        <Select label="ترمینال اتصال" name="terminalId" required>
          <option value="">انتخاب ترمینال</option>{active.map(t => <option key={t.id} value={t.id}>{t.terminalName}</option>)}
        </Select>
        <fieldset className="stack"><legend>مجوزها</legend>{Object.entries(rights).map(([key, title]) =>
          <Checkbox key={key} label={title} checked={scopes.includes(key)} onChange={event => {
            const checked = event.currentTarget.checked
            setScopes(previous => checked ? [...previous, key] : previous.filter(scope => scope !== key))
          }} />)}
        </fieldset>
        <Button type="submit" disabled={action.isPending || !scopes.length}>صدور اعتبارنامه</Button>
      </form></Card> : <EmptyState title="ترمینال فعالی وجود ندارد">پیش از صدور اعتبارنامه، ترمینال پذیرنده را فعال کنید.</EmptyState>}
    {clients.isPending ? <Spinner /> : clients.isError ? <ErrorState message={message(clients.error)} retry={clients.refetch} />
      : clients.data.length ? <ul className="stack" aria-label="اعتبارنامه‌های ثبت‌شده">
        {clients.data.map(client => <li key={client.id}><Card className="stack">
          <h2 className="break-all"><bdi>{client.id}</bdi></h2>
          <p>ترمینال: <bdi>{terminals.data?.find(t => t.id === client.terminalId)?.terminalName ?? client.terminalId}</bdi></p>
          <p>{client.revoked ? 'لغوشده' : 'صادرشده'} · {client.subscribed ? 'گیرنده محلی ثبت شده' : 'بدون گیرنده محلی'}</p>
          <p>{client.scopes.map(scope => rights[scope as keyof typeof rights] ?? scope).join('، ')}</p>
          {!client.revoked && <div className="row">
            <Button variant="outline" disabled={action.isPending} onClick={() => {
              if (window.confirm('اعتبارنامه فعلی پس از صدور مقدار جدید نامعتبر می‌شود. ادامه می‌دهید؟')) action.mutate({ id: client.id, change: 'rotate' })
            }}>جایگزینی اعتبارنامه</Button>
            <Button variant="outline" disabled={action.isPending} onClick={() => {
              if (window.confirm('اعتبارنامه لغو شود؟')) action.mutate({ id: client.id, change: 'revoke' })
            }}>لغو اعتبارنامه</Button>
          </div>}
        </Card></li>)}
      </ul> : <EmptyState title="اعتبارنامه‌ای ثبت نشده است">برای اتصال سرور پذیرنده، یک اعتبارنامه با مجوزهای موردنیاز صادر کنید.</EmptyState>}
  </section>
}
