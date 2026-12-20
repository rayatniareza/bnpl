import { useState } from 'react'
import { Alert, Button, Card, Input, Table } from '@ry/ui'
import { useQueryClient } from '@tanstack/react-query'
import { api, Confirm, date, errorText, Facts, Resource, type Page } from './common'
import { PrivateBlob, Status } from './Business'

type Batch = {
  id: string
  status: string
  createdAt: string
  expiresAt: string
  totalRows: number
  validRows: number
  invalidRows: number
  importedRows: number
}
type Report = Batch & {
  rows: {
    rowNumber: number
    employeeNumber?: string
    programCode?: string
    errors: { column: string; code: string }[]
  }[]
}
const columnNames: Record<string, string> = {
  employee_number: 'شماره پرسنلی',
  first_name: 'نام',
  last_name: 'نام خانوادگی',
  mobile: 'موبایل',
  national_id: 'کد ملی',
  department: 'واحد',
  position: 'سمت',
  program_code: 'کد طرح',
  configured_ceiling_rial: 'سقف (ریال)',
  employment_start_date: 'شروع همکاری',
}
export function OrganizationImports({ path }: { path: string }) {
  const [selected, setSelected] = useState('')
  const [error, setError] = useState('')
  const [progress, setProgress] = useState<number>()
  const [busy, setBusy] = useState(false)
  const [page, setPage] = useState(1)
  const client = useQueryClient()
  return (
    <div className="stack">
      <Card className="stack">
        <h3>ورود گروهی کارکنان</h3>
        <p>
          الگوی Excel را دانلود کنید. شناسه‌ها را به‌صورت متن، سقف‌ها را به ریال و تاریخ‌ها را به
          قالب میلادی YYYY-MM-DD وارد کنید. پیش‌نمایش هیچ عضوی ایجاد نمی‌کند.
        </p>
        <PrivateBlob
          path={`${path}/template`}
          filename="employee-template.xlsx"
          label="دریافت الگوی Excel"
          testId="organization-import-template"
        />
        <form
          className="bo-fields"
          onSubmit={async (event) => {
            event.preventDefault()
            if (busy) return
            const form = event.currentTarget
            const data = new FormData(form)
            const file = form.querySelector<HTMLInputElement>('input[name="file"]')?.files?.[0]
            setError('')
            if (!(file instanceof File) || !file.size || !/\.xlsx$/i.test(file.name)) {
              setError('یک فایل Excel با پسوند xlsx انتخاب کنید.')
              return
            }
            data.set('file', file)
            setSelected('')
            setBusy(true)
            setProgress(0)
            try {
              const report = await api.upload<Report>(`${path}/preview`, data, setProgress)
              form.reset()
              setPage(1)
              setSelected(report.id)
              void client.invalidateQueries({ queryKey: ['private'] })
            } catch (error) {
              setError(errorText(error))
            } finally {
              setBusy(false)
              setProgress(undefined)
            }
          }}
        >
          <Input
            label="فایل کارکنان"
            type="file"
            name="file"
            data-testid="organization-import-file"
            accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            required
            disabled={busy}
          />
          <Button type="submit" data-testid="organization-import-upload" disabled={busy}>
            بارگذاری و پیش‌نمایش
          </Button>
        </form>
        {busy && <progress aria-label="پیشرفت بارگذاری" max={100} value={progress} />}{' '}
        {error && <Alert tone="danger">{error}</Alert>}
      </Card>
      {selected && (
        <Resource<Report> path={`${path}/${selected}`}>
          {(report) => <ImportReport key={report.id} report={report} path={path} />}
        </Resource>
      )}
      <Resource<Page<Batch>> path={`${path}?page=${page}&pageSize=20`}>
        {(result) => (
          <Card className="stack">
            <h3>تاریخچه ورود گروهی</h3>
            {result.items.length ? (
              <Table
                caption="بسته‌های ورود کارکنان"
                headers={['زمان ثبت', 'وضعیت', 'تعداد ردیف', 'عملیات']}
                rows={result.items.map((batch) => [
                  date(batch.createdAt),
                  <Status value={batch.status} />,
                  batch.totalRows.toLocaleString('fa-IR'),
                  <Button variant="outline" onClick={() => setSelected(batch.id)}>
                    مشاهده نتیجه
                  </Button>,
                ])}
              />
            ) : (
              <p>هنوز فایلی ثبت نشده است.</p>
            )}
            <div className="between">
              <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
                قبلی
              </Button>
              <Button
                variant="outline"
                disabled={page * result.pageSize >= result.total}
                onClick={() => setPage(page + 1)}
              >
                بعدی
              </Button>
            </div>
          </Card>
        )}
      </Resource>
    </div>
  )
}
function ImportReport({ report, path }: { report: Report; path: string }) {
  const [page, setPage] = useState(1)
  const [errorsOnly, setErrorsOnly] = useState(false)
  const rows = errorsOnly ? report.rows.filter((row) => row.errors.length) : report.rows
  const expired = Date.parse(report.expiresAt) <= Date.now()
  const endpoint = `${path}/${report.id}`
  return (
    <Card className="stack">
      <h3>نتیجه بررسی فایل</h3>
      <div data-testid="organization-import-result">
        <Status value={report.status} />
        <Facts
          values={{
            'کل ردیف‌ها': report.totalRows.toLocaleString('fa-IR'),
            معتبر: report.validRows.toLocaleString('fa-IR'),
            نامعتبر: report.invalidRows.toLocaleString('fa-IR'),
            'ثبت شده': report.importedRows.toLocaleString('fa-IR'),
          }}
        />
      </div>
      {report.invalidRows > 0 && (
        <Alert tone="danger">
          فایل خطا دارد. موارد نامعتبر را اصلاح کنید و دوباره بارگذاری کنید. هیچ ردیفی ثبت نشده است.
        </Alert>
      )}
      {report.status === 'Preview' && expired && (
        <Alert>مهلت ثبت پایان یافته است. فایل را دوباره بارگذاری کنید.</Alert>
      )}
      <div className="bo-actions">
        {report.status === 'Preview' && (
          <Confirm
            testId="organization-import-commit"
            title="ثبت کارکنان"
            disabled={expired || report.invalidRows > 0 || !report.validRows}
            run={() => api.post(`${endpoint}/confirm`)}
          >
            تمام ردیف‌های معتبر به‌صورت یک بسته ثبت می‌شوند.
          </Confirm>
        )}
        {report.status === 'Confirmed' && (
          <PrivateBlob
            path={`${endpoint}/result`}
            filename="employee-import-result.xlsx"
            label="دانلود گزارش نتیجه"
            testId="organization-import-report"
          />
        )}
        <Button
          variant="outline"
          onClick={() => {
            setErrorsOnly(!errorsOnly)
            setPage(1)
          }}
        >
          {errorsOnly ? 'همه ردیف‌ها' : 'فقط ردیف‌های نامعتبر'}
        </Button>
      </div>
      <Table
        caption="ردیف‌های فایل"
        headers={['ردیف', 'شماره پرسنلی', 'کد طرح', 'نتیجه']}
        rows={rows.slice((page - 1) * 20, page * 20).map((row) => [
          row.rowNumber.toLocaleString('fa-IR'),
          <bdi>{row.employeeNumber}</bdi>,
          <bdi>{row.programCode}</bdi>,
          row.errors.length ? (
            <ul>
              {row.errors.map((error, index) => (
                <li key={`${error.column}-${error.code}-${index}`}>
                  {columnNames[error.column] ?? error.column}: <bdi>{error.code}</bdi>
                </li>
              ))}
            </ul>
          ) : (
            'معتبر'
          ),
        ])}
      />
      <div className="between">
        <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
          قبلی
        </Button>
        <Button
          variant="outline"
          disabled={page * 20 >= rows.length}
          onClick={() => setPage(page + 1)}
        >
          بعدی
        </Button>
      </div>
    </Card>
  )
}
