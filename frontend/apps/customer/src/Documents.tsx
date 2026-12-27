import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ImagePlus } from 'lucide-react'
import { persianDigits } from '@ry/localization'
import { Alert, Badge, Button, Card, Dialog, ErrorState, Input, PageHeader, Spinner } from '@ry/ui'
import { api, me, message, usePrivate, type Application, type Customer, type Evidence, type Side } from './api'
import { useApplicationAction } from './Kyc'
import { Progress } from './Profile'
import './documents.css'

const sides = ['NationalCardFront', 'NationalCardBack'] as const
const labels = { NationalCardFront: 'روی کارت ملی', NationalCardBack: 'پشت کارت ملی' }
const review = { Pending: 'در انتظار بررسی', Approved: 'تأیید شده', Rejected: 'رد شده', ReplacementRequested: 'نیاز به جایگزینی' }

export function fileError(file: File) {
  if (!file.size || file.size > 5 * 1024 * 1024) return 'تصویر باید غیرخالی و حداکثر ۵ مگابایت باشد.'
  if (!(file.type === 'image/png' && /\.png$/i.test(file.name)) &&
      !(file.type === 'image/jpeg' && /\.jpe?g$/i.test(file.name))) return 'تصویر JPEG یا PNG انتخاب کنید.'
}

function Preview({ blob, side, local }: { blob: Blob; side: Side; local?: boolean }) {
  const [preview, setPreview] = useState<{ blob: Blob; url: string }>()
  useEffect(() => {
    const url = URL.createObjectURL(blob)
    setPreview({ blob, url })
    return () => URL.revokeObjectURL(url)
  }, [blob])
  return preview?.blob === blob && <img className="document-preview" src={preview.url} alt={labels[side]} data-testid={`${local ? 'local' : 'preview'}-${side}`} />
}

function SavedPreview({ doc }: { doc: Evidence }) {
  const image = useQuery({
    queryKey: ['preview', doc.id],
    queryFn: ({ signal }) => api.blob(`${me}/documents/${doc.id}`, signal),
    networkMode: 'always',
    gcTime: 0,
    staleTime: Infinity,
  })
  if (image.isPending) return <Spinner />
  if (image.isError) return <ErrorState message="دریافت تصویر ممکن نشد." retry={image.refetch} />
  return <Preview side={doc.documentType} blob={image.data} />
}

type Selection = { file: File } & (
  | { state: 'invalid'; error: string }
  | { state: 'uploading'; percent?: number }
  | { state: 'saving' }
  | { state: 'failed'; error: string }
)

export function Documents({ customer }: { customer: Customer }) {
  const application = usePrivate<Application>(`${me}/kyc`)
  if (application.isPending) return <Spinner />
  if (application.isError) return <ErrorState message={message(application.error)} retry={application.refetch} />
  const current = application.data
  return <DocumentCards key={`${current.id}:${current.applicationVersion}:${current.status}`} application={current} customer={customer} />
}

function DocumentCards({ application, customer }: { application: Application; customer: Customer }) {
  const cache = useQueryClient()
  const [selections, setSelections] = useState<Partial<Record<Side, Selection>>>({})
  const active = useRef<AbortController | null>(null)
  const [confirming, setConfirming] = useState(false)
  const submit = useApplicationAction('submit')
  const { status, documents } = application
  const editable = status === 'Draft'
  const busy = sides.some(side => ['uploading', 'saving'].includes(selections[side]?.state ?? '')) || submit.isPending
  const ready = !busy && customer.onboarding.nextAction === 'Submit' && sides.every(side => !selections[side] &&
    documents.some(doc => doc.documentType === side && ['Pending', 'Approved'].includes(doc.reviewStatus)))

  useEffect(() => () => {
    active.current?.abort()
    active.current = null
  }, [])

  function setSelection(side: Side, selection?: Selection) {
    setSelections(previous => ({ ...previous, [side]: selection }))
  }

  async function upload(side: Side, file: File) {
    // Both sides share one write lock; a rapid change event cannot race a replacement or submit.
    if (active.current || submit.isPending || confirming || !editable) return
    const invalid = fileError(file)
    if (invalid) {
      setSelection(side, { file, state: 'invalid', error: invalid })
      return
    }
    const controller = new AbortController()
    active.current = controller
    setSelection(side, { file, state: 'uploading' })
    try {
      const body = new FormData()
      body.append('documentType', side)
      body.append('file', file)
      await api.upload<Evidence>(`${me}/documents`, body, percent => {
        if (active.current === controller) {
          setSelections(previous => previous[side]?.state === 'uploading' ? {
            ...previous, [side]: { file, state: 'uploading', percent },
          } : previous)
        }
      }, controller.signal)
    } catch (error) {
      if (active.current === controller) {
        active.current = null
        setSelection(side, { file, state: 'failed', error: message(error) })
      }
      return
    }
    if (active.current !== controller) return
    setSelection(side, { file, state: 'saving' })
    // Keep the selected preview until both application evidence and profile readiness refresh.
    // A read failure is handled by the query UI; it must not offer to replay a successful upload.
    await cache.invalidateQueries({ queryKey: ['customer'] })
    if (active.current === controller) {
      active.current = null
      setSelection(side)
    }
  }

  return <>
    <PageHeader title="مدارک من" />
    <Progress customer={customer} />
    {import.meta.env.DEV && <Alert>محیط آزمایشی است. لطفاً از مدارک واقعی استفاده نکنید.</Alert>}
    {editable && <p>تصویر کامل و خوانای هر دو سمت کارت را با قالب JPEG یا PNG و حداکثر حجم ۵ مگابایت برای هر تصویر انتخاب کنید. بارگذاری پس از انتخاب شروع می‌شود.</p>}
    <div className="field-grid">
      {sides.map(side => {
        const doc = documents.find(d => d.documentType === side)
        const selection = selections[side]
        const local = selection && selection.state !== 'invalid'
        const uploading = selection?.state === 'uploading' || selection?.state === 'saving'
        const percent = selection?.state === 'uploading' ? selection.percent : undefined
        return <Card className="stack" key={side}>
          <div className="between"><h2>{labels[side]}</h2>
            {doc && !local && <Badge tone={doc.reviewStatus === 'Approved' ? 'success' : 'warning'}>{review[doc.reviewStatus]}</Badge>}
          </div>
          {doc?.reviewReason && !local && <Alert>{doc.reviewReason}</Alert>}
          {local ? <Preview side={side} blob={selection.file} local /> : doc ? <SavedPreview key={doc.id} doc={doc} /> :
            <div className="empty"><ImagePlus aria-hidden="true" /><p>هنوز تصویری ثبت نشده است.</p></div>}
          {editable && <>
            <Input type="file" label={doc ? 'جایگزینی تصویر' : 'انتخاب تصویر'} data-testid={side}
              accept="image/png,image/jpeg" disabled={busy || confirming} error={selection?.state === 'invalid' ? selection.error : undefined}
              onChange={event => {
                const next = event.target.files?.[0]
                if (!next) return
                event.target.value = ''
                void upload(side, next)
              }} />
            {selection && <>
              <small className="document-filename"><bdi>{selection.file.name}</bdi></small>
              {uploading && <>
                <progress className="document-upload-progress" data-testid={`upload-progress-${side}`} aria-label="پیشرفت بارگذاری"
                  value={selection.state === 'saving' ? 100 : percent} max={100} />
                <small role="status">{selection.state === 'saving' ? 'در حال به‌روزرسانی مدارک…' : percent === 100 ? 'در انتظار تأیید بارگذاری… ۱۰۰٪' :
                  percent === undefined ? 'در حال آماده‌سازی بارگذاری…' : `در حال بارگذاری ${persianDigits(String(percent))}٪`}</small>
              </>}
              {selection.state === 'failed' && <>
                <Alert tone="danger">بارگذاری تصویر تأیید نشد. {selection.error}</Alert>
                <Button data-testid={`upload-${side}`} disabled={busy} onClick={() => void upload(side, selection.file)}>تلاش دوباره</Button>
              </>}
              {!uploading && <Button variant="ghost" disabled={busy} onClick={() => setSelection(side)}>لغو انتخاب</Button>}
            </>}
            {!selection && doc && <small role="status">تصویر بارگذاری شد.</small>}
          </>}
        </Card>
      })}
    </div>
    {editable && <Dialog title="ارسال درخواست احراز هویت" open={confirming} onOpenChange={setConfirming}
      trigger={<Button disabled={!ready} data-testid="submit-kyc">ارسال درخواست احراز هویت</Button>}>
      <div className="stack">
        <p>پس از ارسال، اطلاعات هویتی و تصاویر تا پایان بررسی قابل تغییر نیستند.</p>
        {submit.error && <Alert tone="danger">{message(submit.error)}</Alert>}
        <Button data-testid="confirm-submit" disabled={!ready} onClick={() => { if (!active.current && ready) submit.mutate() }}>{submit.isPending ? <Spinner /> : 'تأیید و ارسال'}</Button>
        <Button variant="outline" disabled={busy} onClick={() => setConfirming(false)}>بازگشت</Button>
      </div>
    </Dialog>}
    <Button variant="outline" asChild><Link to="/kyc">{status === 'NotStarted' ? 'شروع احراز هویت' : 'وضعیت احراز هویت'}</Link></Button>
  </>
}
