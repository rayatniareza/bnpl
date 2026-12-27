import { useState } from 'react'
import { Link } from 'react-router'
import { Button, Card, EmptyState, ErrorState, PageHeader, Spinner } from '@ry/ui'
import { me, message, usePrivate } from './api'

type DirectoryPage = { items: { id: string; displayName: string }[]; hasNext: boolean }
const directoryPath = `${me}/merchant-directory`

export function MerchantPreview() {
  const directory = usePrivate<DirectoryPage>(`${directoryPath}?page=1`)
  return <Card className="stack">
    <h2>پذیرندگان فعال</h2>
    <p>پذیرنده سفارش و لینک پرداخت را ایجاد می‌کند. امکان استفاده از اعتبار برای هر سفارش در درگاه بررسی می‌شود.</p>
    {directory.isPending ? <Spinner /> : directory.isError ? <ErrorState message={message(directory.error)} retry={directory.refetch} />
      : directory.data.items.length ? <ul className="stack" aria-label="نمونه پذیرندگان فعال">
        {directory.data.items.slice(0, 3).map(item => <li key={item.id}>{item.displayName}</li>)}
      </ul> : <p>در این بخش هنوز پذیرنده فعالی نمایش داده نمی‌شود.</p>}
    <Button asChild variant="outline"><Link to="/stores">مشاهده فروشگاه‌ها</Link></Button>
  </Card>
}

export function Stores() {
  const [page, setPage] = useState(1)
  const directory = usePrivate<DirectoryPage>(`${directoryPath}?page=${page}`)
  return <section className="stack">
    <PageHeader title="فروشگاه‌ها" />
    <p>برای خرید اعتباری از فروشگاه بخواهید سفارش شما را ثبت کند. لینک پرداخت یا کد QR را از همان فروشگاه بگیرید. در درگاه رای، اعتبار قابل استفاده برای همان سفارش بررسی می‌شود.</p>
    {directory.isPending ? <Spinner /> : directory.isError ? <ErrorState message={message(directory.error)} retry={directory.refetch} /> : <>
      {directory.data.items.length ? <ul className="stack" aria-label="پذیرندگان فعال">
        {directory.data.items.map(merchant => <li key={merchant.id}><Card><h2>{merchant.displayName}</h2></Card></li>)}
      </ul> : <EmptyState title="پذیرنده فعالی در این صفحه نیست">
        {directory.data.hasNext ? 'صفحه بعد را بررسی کنید.' : 'فهرست پذیرندگان فعال در این بخش نمایش داده می‌شود.'}
      </EmptyState>}
      {(page > 1 || directory.data.hasNext) && <div className="between">
        <Button disabled={page === 1} onClick={() => setPage(page - 1)}>قبلی</Button>
        <Button disabled={!directory.data.hasNext} onClick={() => setPage(page + 1)}>بعدی</Button>
      </div>}
    </>}
  </section>
}
