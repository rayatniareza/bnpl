import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ImagePlus } from 'lucide-react'
import { persianDigits } from '@ry/localization'
import { Alert, Badge, Button, Card, Dialog, ErrorState, Input, PageHeader, Spinner } from '@ry/ui'
import { api, me, message, usePrivate, type Application, type Customer, type Evidence, type Side } from './api'
import { useApplicationAction } from './Kyc'
import { Progress } from './Profile'

const sides = ['NationalCardFront', 'NationalCardBack'] as const
const labels = { NationalCardFront: 'روی کارت ملی', NationalCardBack: 'پشت کارت ملی' }
const review = { Pending: 'در انتظار بررسی', Approved: 'تأیید شده', Rejected: 'رد شده', ReplacementRequested: 'نیاز به جایگزینی' }

export function fileError(file: File) {
  if (!file.size || file.size > 5 * 1024 * 1024) return 'تصویر باید غیرخالی و حداکثر ۵ مگابایت باشد.'
  if (!(file.type === 'image/png' && /\.png$/i.test(file.name)) &&
      !(file.type === 'image/jpeg' && /\.jpe?g$/i.test(file.name))) return 'تصویر JPEG یا PNG انتخاب کنید.'
}

function Preview({ blob, side, local }: { blob: Blob; side: Side; local?: boolean }) {
  const [url, setUrl] = useState('')
  useEffect(() => {
    const src = URL.createObjectURL(blob)
    setUrl(src)
    return () => URL.revokeObjectURL(src)
  }, [blob])
  return url && <img className="document-preview" src={url} alt={labels[side]} data-testid={`${local ? 'local' : 'preview'}-${side}`} />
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

export function Documents({ customer }: { customer: Customer }) {
  const application = usePrivate<Application>(`${me}/kyc`)
  const cache = useQueryClient()
  const [files, setFiles] = useState<Partial<Record<Side, File>> >({})
  const [percent, setPercent] = useState(0)
  const [confirming, setConfirming] = useState(false)
  const submit = useApplicationAction('submit')
  const upload = useMutation({
    mutationFn: (side: Side) => {
      const body = new FormData()
      body.append('documentType', side)
      body.append('file', files[side]!)
      setPercent(0)
      return api.upload<Evidence>(`${me}/documents`, body, setPercent)
    },
    onSuccess: async (_, side) => {
      await cache.invalidateQueries({ queryKey: ['customer'] })
      setFiles(previous => ({ ...previous, [side]: undefined }))
    },
  })
  if (application.isPending) return <Spinner />
  if (application.isError) return <ErrorState message={message(application.error)} retry={application.refetch} />
  const { status, documents } = application.data
  const editable = status === 'Draft'
  const busy = upload.isPending || submit.isPending
  const ready = !busy && customer.onboarding.nextAction === 'Submit' && sides.every(side => !files[side] &&
    documents.some(doc => doc.documentType === side && ['Pending', 'Approved'].includes(doc.reviewStatus)))
  return <>
    <PageHeader title="مدارک من" />
    <Progress customer={customer} />
    {import.meta.env.DEV && <Alert>محیط آزمایشی است. لطفاً از مدارک واقعی استفاده نکنید.</Alert>}
    {editable && <p>تصویر کامل و خوانای هر دو سمت کارت را با قالب JPEG یا PNG و حداکثر حجم ۵ مگابایت برای هر تصویر بارگذاری کنید.</p>}
    <div className="field-grid">
      {sides.map(side => {
        const doc = documents.find(d => d.documentType === side)
        const file = files[side]
        const error = file && fileError(file)
        return <Card className="stack" key={side}>
          <div className="between"><h2>{labels[side]}</h2>
            {doc && <Badge tone={doc.reviewStatus === 'Approved' ? 'success' : 'warning'}>{review[doc.reviewStatus]}</Badge>}
          </div>
          {doc?.reviewReason && <Alert>{doc.reviewReason}</Alert>}
          {file && !error ? <Preview side={side} blob={file} local /> : doc ? <SavedPreview doc={doc} /> :
            <div className="empty"><ImagePlus /><p>هنوز تصویری ثبت نشده است.</p></div>}
          {editable && <>
            <Input type="file" label={doc ? 'جایگزینی تصویر' : 'انتخاب تصویر'} data-testid={side}
              accept="image/png,image/jpeg" disabled={busy} error={error}
              onChange={event => {
                const next = event.target.files?.[0]
                if (!next) return
                event.target.value = ''
                upload.reset()
                setFiles(previous => ({ ...previous, [side]: next }))
              }} />
            {file && <>
              <small><bdi>{file.name}</bdi></small>
              {upload.variables === side && upload.isPending && <>
                <progress aria-label="پیشرفت بارگذاری" value={percent} max={100} />
                <small role="status">در حال بارگذاری {persianDigits(String(percent))}٪</small>
              </>}
              {upload.variables === side && upload.error && <Alert tone="danger">{message(upload.error)}</Alert>}
              <Button data-testid={`upload-${side}`} disabled={!!error || busy} onClick={() => upload.mutate(side)}>{doc ? 'بارگذاری تصویر جایگزین' : 'بارگذاری تصویر'}</Button>
              <Button variant="ghost" disabled={busy} onClick={() => setFiles(previous => ({ ...previous, [side]: undefined }))}>لغو انتخاب</Button>
            </>}
            {!file && doc && <small role="status">تصویر بارگذاری شد.</small>}
          </>}
        </Card>
      })}
    </div>
    {editable && <Dialog title="ارسال درخواست احراز هویت" open={confirming} onOpenChange={setConfirming}
      trigger={<Button disabled={!ready} data-testid="submit-kyc">ارسال درخواست احراز هویت</Button>}>
      <div className="stack">
        <p>پس از ارسال، اطلاعات هویتی و تصاویر تا پایان بررسی قابل تغییر نیستند.</p>
        {submit.error && <Alert tone="danger">{message(submit.error)}</Alert>}
        <Button data-testid="confirm-submit" disabled={!ready} onClick={() => submit.mutate()}>{submit.isPending ? <Spinner /> : 'تأیید و ارسال'}</Button>
        <Button variant="outline" disabled={busy} onClick={() => setConfirming(false)}>بازگشت</Button>
      </div>
    </Dialog>}
    <Button variant="outline" asChild><Link to="/kyc">{status === 'NotStarted' ? 'شروع احراز هویت' : 'وضعیت احراز هویت'}</Link></Button>
  </>
}
