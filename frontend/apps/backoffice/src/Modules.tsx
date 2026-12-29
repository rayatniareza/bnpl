import { useQuery } from '@tanstack/react-query'
import { useApi } from '@ry/shell'
import { Card, ErrorState, Spinner, Table } from '@ry/ui'
export default function Modules() {
  const api = useApi()
  const query = useQuery({ queryKey: ['modules'], queryFn: ({ signal }) => api.modules(signal) })
  if (query.isPending) return <Spinner />
  if (query.isError)
    return <ErrorState message="فهرست ماژول‌ها در دسترس نیست." retry={query.refetch} />
  return (
    <Card>
      <Table
        caption="ماژول‌های ثبت‌شده در محیط توسعه"
        headers={['نام', 'طرح پایگاه داده', 'وضعیت']}
        rows={query.data.map((m) => [
          m.name,
          m.schema,
          m.status === 'ReadOnly' ? 'فقط خواندنی' : m.status === 'Foundation' ? 'زیرساخت' : 'برنامه‌ریزی شده',
        ])}
      />
    </Card>
  )
}
