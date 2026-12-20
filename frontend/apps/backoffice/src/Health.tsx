import { useQuery } from '@tanstack/react-query'
import { Activity, RefreshCw } from 'lucide-react'
import { Information, useApi, useOnline } from '@ry/shell'
import { Card, IconButton, Spinner, StatusIndicator } from '@ry/ui'
function Probe({ kind, label }: { kind: 'live' | 'ready'; label: string }) {
  const api = useApi(),
    online = useOnline()
  const query = useQuery({
    queryKey: [kind],
    queryFn: ({ signal }) => api[kind](signal),
    refetchInterval: 30000,
  })
  return (
    <div className="between border-t border-line pt-3">
      <span>{label}</span>
      <div className="row">
        {!online ? (
          <StatusIndicator tone="warning">آفلاین</StatusIndicator>
        ) : query.isPending ? (
          <Spinner />
        ) : query.isError || query.data.status !== 'Healthy' ? (
          <StatusIndicator tone="danger">در دسترس نیست</StatusIndicator>
        ) : (
          <StatusIndicator tone="success">سالم</StatusIndicator>
        )}
        <IconButton
          label={`بررسی مجدد ${label}`}
          disabled={query.isFetching}
          onClick={() => query.refetch()}
        >
          <RefreshCw size={17} />
        </IconButton>
      </div>
    </div>
  )
}
export default function Health() {
  return (
    <div className="grid gap-4 xl:grid-cols-2">
      <Card className="stack">
        <h2 className="row">
          <Activity className="text-primary" />
          سلامت سرویس‌ها
        </h2>
        <Probe kind="live" label="سرویس مرکزی" />
        <Probe kind="ready" label="آمادگی سامانه" />
        <small>وضعیت هر ۳۰ ثانیه به‌روز می‌شود.</small>
      </Card>
      <Information />
    </div>
  )
}
