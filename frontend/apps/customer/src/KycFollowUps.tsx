import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '@ry/api-client'
import { Alert, Badge, Button, Card, DateDisplay, ErrorState, Spinner } from '@ry/ui'
import { api, me, message, usePrivate } from './api'

const path = `${me}/kyc/follow-ups`
const key = ['customer', path] as const

type FollowUp = {
  trackingReference: string
  applicationId: string
  status: 'Open' | 'Resolved'
  createdAt: string
  resolvedAt: string | null
}

function duplicate(error: unknown) {
  return error instanceof ApiError && error.problem?.code === 'kyc.follow_up_open'
}

export function KycFollowUps({ applicationId, version, canRequest }: {
  applicationId: string
  version: number
  canRequest: boolean
}) {
  const cache = useQueryClient()
  const followUps = usePrivate<FollowUp[]>(path)
  const create = useMutation({
    mutationFn: () => api.post<FollowUp>(path, { applicationId, version }),
    retry: false,
    onSuccess: async (created) => {
      await cache.cancelQueries({ queryKey: key })
      cache.setQueryData<FollowUp[]>(key, existing => [
        created, ...(existing ?? []).filter(item => item.trackingReference !== created.trackingReference),
      ])
    },
    onError: async (error) => {
      if (duplicate(error)) {
        await cache.invalidateQueries({ queryKey: key })
      } else if (error instanceof ApiError && error.status === 409) {
        await cache.invalidateQueries({ queryKey: ['customer', `${me}/kyc`], exact: true })
      }
    },
  })
  const items = followUps.data ?? []
  const hasOpenForCurrent = items.some(item => item.applicationId === applicationId && item.status === 'Open')
  if (!canRequest && followUps.isSuccess && !items.length) return null

  return (
    <section className="stack" aria-label="پیگیری احراز هویت" data-testid="kyc-follow-ups">
      <Card className="stack">
        <h2>پیگیری احراز هویت</h2>
        {create.isSuccess && <Alert tone="success">درخواست پیگیری ثبت شد. کد پیگیری در همین بخش نمایش داده می‌شود.</Alert>}
        {followUps.isPending && <Spinner />}
        {followUps.isError && <ErrorState message={message(followUps.error)} retry={followUps.refetch} />}
        <div className="stack" aria-live="polite">
          {items.map(item => (
            <div className="stack border-t border-line pt-3" key={item.trackingReference}>
              <div className="between">
                <span>کد پیگیری</span>
                <Badge tone={item.status === 'Open' ? 'warning' : 'success'}>
                  {item.status === 'Open' ? 'در انتظار رسیدگی' : 'رسیدگی‌شده'}
                </Badge>
              </div>
              <strong className="[overflow-wrap:anywhere]">
                <bdi dir="ltr" data-testid="kyc-follow-up-reference">{item.trackingReference}</bdi>
              </strong>
              <small>{item.applicationId === applicationId ? 'درخواست احراز هویت فعلی' : 'درخواست احراز هویت قبلی'}</small>
              <small>
                ثبت: <DateDisplay value={new Date(item.createdAt)} />
                {item.resolvedAt && <> · رسیدگی: <DateDisplay value={new Date(item.resolvedAt)} /></>}
              </small>
            </div>
          ))}
          {hasOpenForCurrent && <p>تا زمان رسیدگی، نمی‌توانید برای درخواست احراز هویت فعلی پیگیری دیگری ثبت کنید.</p>}
        </div>
        {create.isError && (duplicate(create.error)
          ? !hasOpenForCurrent && <Alert>یک درخواست پیگیری باز ثبت شده است. وضعیت را دوباره بررسی کنید.</Alert>
          : <Alert tone="danger">{message(create.error)}</Alert>)}
        {canRequest && followUps.isSuccess && !hasOpenForCurrent && (
          <>
            <p>برای درخواست رسیدگی به وضعیت احراز هویت، یک پیگیری ثبت کنید. ثبت پیگیری نتیجه احراز هویت را تغییر نمی‌دهد.</p>
            <Button disabled={create.isPending} onClick={() => create.mutate()}>
              {create.isPending ? 'در حال ثبت پیگیری…' : 'ثبت درخواست پیگیری'}
            </Button>
          </>
        )}
      </Card>
    </section>
  )
}
