// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { afterEach, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { ApiError } from '@ry/api-client'
import { Auth, CredentialsForm } from './Auth'
import { Staff, api, auth, admin, type Session } from './common'
import { Decisions, Documents, type Application } from './Reviews'
import { Customers } from './Customers'
import { auditQuery } from './Audit'
import { Roles, Users } from './Management'
import { Actions, field, fieldValues } from './Business'
import { CommissionPreview, MerchantMetrics } from './Merchants'
import { OrganizationImports } from './OrganizationImports'
import type { ReactNode } from 'react'

vi.hoisted(() => vi.stubEnv('VITE_API_URL', 'http://localhost:8080'))

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})
const staff: Session = {
  id: 'reviewer',
  sessionId: 'session',
  username: 'operator',
  permissions: [],
  roles: [],
  expiresAt: new Date(Date.now() + 3600000).toISOString(),
  mustChangePassword: false,
}
function show(content: ReactNode, permissions: string[] = []) {
  const client = new QueryClient()
  render(
    <MemoryRouter>
      <QueryClientProvider client={client}>
        <Staff.Provider value={{ ...staff, permissions }}>{content}</Staff.Provider>
      </QueryClientProvider>
    </MemoryRouter>,
  )
  return client
}
it('blocks protected content when anonymous', async () => {
  vi.spyOn(api, 'get').mockResolvedValue({ authenticated: false })
  show(<Auth>{() => 'private'}</Auth>)
  expect(await screen.findByText('ورود به پنل مدیریت')).toBeVisible()
  expect(screen.queryByText('private')).not.toBeInTheDocument()
})
it('clears private caches and returns to login on expiration', async () => {
  vi.spyOn(api, 'get').mockResolvedValueOnce({ authenticated: true }).mockResolvedValueOnce(staff)
  const client = show(<Auth>{() => 'private'}</Auth>)
  await screen.findByText('private')
  client.setQueryData(['private'], 'secret')
  act(() => {
    window.dispatchEvent(new Event('ry:expired'))
  })
  expect(await screen.findByText(/نشست شما/)).toBeVisible()
  expect(client.getQueryData(['private'])).toBeUndefined()
  expect(screen.queryByText('private')).toBeNull()
})
it('forces password rotation before rendering protected pages', async () => {
  vi.spyOn(api, 'get')
    .mockResolvedValueOnce({ authenticated: true })
    .mockResolvedValueOnce({ ...staff, mustChangePassword: true })
  const post = vi.spyOn(api, 'post').mockResolvedValue(staff)
  const user = userEvent.setup()
  show(<Auth>{() => 'private'}</Auth>)
  fireEvent.change(await screen.findByLabelText('رمز عبور فعلی'), {
    target: { value: 'temporary' },
  })
  expect(screen.queryByText('private')).toBeNull()
  const next = 'TestOnly34!x'
  fireEvent.change(screen.getByLabelText('رمز عبور جدید'), { target: { value: next } })
  fireEvent.change(screen.getByLabelText('تکرار رمز عبور جدید'), { target: { value: next } })
  await user.click(screen.getByRole('button', { name: 'تغییر رمز عبور' }))
  expect(await screen.findByText('private')).toBeVisible()
  expect(post).toHaveBeenCalledWith(`${auth}/change-password`, {
    currentPassword: 'temporary',
    newPassword: next,
  })
})
it('validates credentials, toggles visibility and keeps login failures generic', async () => {
  const user = userEvent.setup()
  const post = vi
    .spyOn(api, 'post')
    .mockRejectedValue(new ApiError('http', 401, { title: 'internal failure' }))
  show(<CredentialsForm change={false} success={vi.fn()} />)
  const submit = screen.getByRole('button', { name: 'ورود' })
  await user.click(submit)
  expect(post).not.toHaveBeenCalled()
  await user.type(screen.getByLabelText(/نام کاربری/), 'operator')
  await user.type(screen.getByLabelText(/^رمز عبور/), 'invalid')
  await user.click(screen.getByRole('button', { name: 'نمایش رمز عبور' }))
  expect(screen.getByLabelText('رمز عبور')).toHaveAttribute('type', 'text')
  await user.click(submit)
  expect(await screen.findByText(/نادرست است/)).toBeVisible()
  expect(post).toHaveBeenCalledExactlyOnceWith(`${auth}/login`, { username: 'operator', password: 'invalid' })
  expect(screen.queryByText('internal failure')).toBeNull()
})
const application: Application = {
  id: 'a',
  customerId: 'c',
  customerNumber: '1',
  firstName: null,
  lastName: null,
  birthDate: null,
  nationalId: null,
  assignedReviewerId: staff.id,
  version: 4,
  applicationVersion: 1,
  status: 'UnderReview',
  history: [],
  reviewedAt: null,
  submittedAt: null,
  decidedAt: null,
  internalReviewNotes: null,
  customerVisibleMessage: null,
  documents: ['NationalCardFront', 'NationalCardBack'].map((documentType) => ({
    id: documentType,
    documentType,
    version: 1,
    uploadedAt: '2026-01-01',
    reviewedAt: null,
    reviewStatus: 'Approved',
    reviewReason: null,
  })),
}
it('hides decisions and documents from read-only staff', () => {
  show(
    <>
      <Decisions application={application} />
      <Documents items={application.documents} review />
    </>,
    ['customers.kyc.read'],
  )
  expect(screen.queryByRole('button')).toBeNull()
})
it('does not allow another reviewer to decide', () => {
  show(<Decisions application={{ ...application, assignedReviewerId: 'other' }} />, [
    'customers.kyc.approve',
  ])
  expect(screen.queryByRole('button')).toBeNull()
})
it('requires both document approvals before final approval', () => {
  show(
    <Decisions application={{ ...application, documents: application.documents.slice(0, 1) }} />,
    ['customers.kyc.approve'],
  )
  expect(screen.getByText('تأیید درخواست')).toBeDisabled()
})
it('requires a customer reason and confirms against the displayed revision', async () => {
  const user = userEvent.setup()
  const post = vi.spyOn(api, 'post').mockResolvedValue(application)
  show(<Decisions application={application} />, ['customers.kyc.request_changes'])
  await user.click(screen.getByText('درخواست اصلاح اطلاعات'))
  await user.click(screen.getByText('تأیید'))
  expect(post).not.toHaveBeenCalled()
  await user.type(screen.getByLabelText('دلیل'), 'اصلاح')
  await user.click(screen.getByText('تأیید'))
  expect(post).toHaveBeenCalledWith(`${admin}/kyc/applications/a/request-changes`, {
    reason: 'اصلاح',
    internalReviewNotes: '',
    version: 4,
  })
})
it('keeps normalized mobile searches in the POST body', async () => {
  const user = userEvent.setup()
  const post = vi
    .spyOn(api, 'post')
    .mockResolvedValue({ items: [], total: 0, page: 1, pageSize: 20 })
  const client = show(<Customers />, ['customers.read_sensitive'])
  await user.type(screen.getByLabelText(/موبایل/), '۰۹۱۲۳۴۵۶۷۸۹')
  await user.click(screen.getByText('جست‌وجو'))
  expect(post).toHaveBeenLastCalledWith(
    `${admin}/customers/search`,
    expect.objectContaining({ search: '09123456789' }),
  )
  expect(
    JSON.stringify(
      client
        .getQueryCache()
        .getAll()
        .map((q) => q.queryKey),
    ),
  ).not.toContain('09123456789')
})
it('includes the last Tehran business date through year rollover', () => {
  const query = auditQuery({ from: '2026-12-30', to: '2026-12-31' }, 1)
  expect(query.get('from')).toBe('2026-12-30T00:00:00+03:30')
  expect(query.get('to')).toBe('2027-01-01T00:00:00+03:30')
})
it('logs out through the admin context and clears private data', async () => {
  vi.spyOn(api, 'get').mockResolvedValueOnce({ authenticated: true }).mockResolvedValueOnce(staff)
  const post = vi.spyOn(api, 'post').mockResolvedValue(undefined)
  const client = show(<Auth>{(actions) => actions}</Auth>)
  client.setQueryData(['private'], 'secret')
  await userEvent.click(await screen.findByText('خروج'))
  expect(await screen.findByText('ورود به پنل مدیریت')).toBeVisible()
  expect(post).toHaveBeenCalledWith(`${auth}/logout`)
  expect(client.getQueryData(['private'])).toBeUndefined()
})
it('shows system permissions as read only even with edit privileges', async () => {
  vi.spyOn(api, 'get')
    .mockResolvedValueOnce({
      items: [
        { id: 'support', name: 'CustomerSupport', permissions: ['customers.read'], system: true },
      ],
      total: 1,
      pageSize: 20,
    })
    .mockResolvedValueOnce([
      { code: 'customers.read', name: 'مشاهده مشتریان', description: 'وضعیت مشتری' },
    ])
  show(<Roles />, ['identity.roles.read', 'identity.roles.update', 'customers.read'])
  await userEvent.click(await screen.findByText('نمایش دسترسی‌ها'))
  expect(await screen.findByLabelText('مشاهده مشتریان')).toBeDisabled()
  expect(screen.getByLabelText('مشاهده مشتریان')).toBeChecked()
  expect(screen.queryByText('ویرایش نقش')).toBeNull()
})
it('creates an administrative user with only the chosen role', async () => {
  const user = userEvent.setup()
  const role = {
    id: 'support',
    name: 'CustomerSupport',
    permissions: ['customers.read'],
    system: true,
  }
  vi.spyOn(api, 'get').mockImplementation(async (path) =>
    path.startsWith(`${admin}/roles`)
      ? { items: [role], total: 1, pageSize: 20 }
      : { items: [], total: 0, pageSize: 20 },
  )
  const post = vi.spyOn(api, 'post').mockResolvedValue({})
  show(<Users />, [
    'identity.roles.read',
    'identity.roles.assign',
    'identity.users.create',
    'customers.read',
  ])
  await user.click(screen.getByText('ایجاد کاربر'))
  fireEvent.change(screen.getByLabelText('نام کاربری یا ایمیل'), { target: { value: 'operator' } })
  fireEvent.change(screen.getByLabelText('نام نمایشی'), { target: { value: 'پشتیبان' } })
  fireEvent.change(screen.getByLabelText('رمز عبور موقت'), { target: { value: 'TestOnly34!x' } })
  await user.click(await screen.findByLabelText('پشتیبان مشتریان'))
  await user.click(screen.getByText('تأیید'))
  expect(post).toHaveBeenCalledWith(`${admin}/users`, {
    username: 'operator',
    displayName: 'پشتیبان',
    password: 'TestOnly34!x',
    roles: ['CustomerSupport'],
  })
})
it('loads a document only on demand and releases its private image URL', async () => {
  const blob = vi.spyOn(api, 'blob').mockResolvedValue(new Blob())
  const revoke = vi.fn()
  vi.stubGlobal(
    'URL',
    class extends URL {
      static createObjectURL = () => 'blob:preview'
      static revokeObjectURL = revoke
    },
  )
  show(<Documents items={application.documents.slice(0, 1)} review />, [
    'customers.documents.read',
    'customers.documents.review',
  ])
  expect(blob).not.toHaveBeenCalled()
  expect(screen.queryByText('تأیید مدرک')).toBeNull()
  await userEvent.click(screen.getByText('نمایش مدرک'))
  expect(await screen.findByAltText('روی کارت ملی')).toHaveAttribute('src', 'blob:preview')
  await userEvent.click(screen.getByText('بستن تصویر'))
  expect(revoke).toHaveBeenCalledWith('blob:preview')
})

it('preserves exact Rial text beyond JavaScript safe integer range and rejects overflow', () => {
  const form = new FormData()
  const fields = [field('ceiling', 'سقف', true, 'rial')]
  form.set('ceiling', '۹۰۰۷۱۹۹۲۵۴۷۴۰۹۹۳')
  expect(fieldValues(fields, form)).toEqual({ ceiling: '9007199254740993' })
  form.set('ceiling', '9223372036854775808')
  expect(() => fieldValues(fields, form)).toThrow('عدد صحیح معتبر')
})

it('gates lifecycle controls by permission and current status', () => {
  show(
    <Actions
      path={`${admin}/merchants/sample`}
      item={{ id: 'sample', status: 'Draft', version: 7 }}
      transitions={[
        {
          action: 'verify',
          label: 'اعتبارسنجی',
          permission: 'merchants.approve',
          from: ['PendingReview'],
        },
        { action: 'submit', label: 'ارسال', permission: 'merchants.update', from: ['Draft'] },
      ]}
    />,
    ['merchants.approve'],
  )
  expect(screen.queryByRole('button')).not.toBeInTheDocument()
})

it('uses the server commission calculator and renders the exact Toman result', async () => {
  const post = vi
    .spyOn(api, 'post')
    .mockResolvedValue({ amountRial: '100000', commissionRial: '3501', merchantNetRial: '96499' })
  show(<CommissionPreview />)
  await userEvent.click(screen.getByTestId('merchant-fee-preview'))
  fireEvent.change(screen.getByLabelText('مبلغ خرید (ریال)'), { target: { value: '۱۰۰۰۰۰' } })
  await userEvent.click(screen.getByRole('button', { name: 'محاسبه' }))
  expect(await screen.findByTestId('merchant-fee-result')).toHaveTextContent('۳۵۰٫۱ تومان')
  expect(post).toHaveBeenCalledWith(`${admin}/merchants/commission-preview`, {
    amountRial: '100000',
    commissionPolicy: {
      percentageBasisPoints: 0,
      fixedAmountRial: '0',
      minimumCommissionRial: null,
      maximumCommissionRial: null,
    },
  })
})

it('loads merchant metrics without replacing zero with unavailable', async () => {
  const get = vi
    .spyOn(api, 'get')
    .mockResolvedValue({
      totalMerchants: 0,
      activeMerchants: 21,
      totalBranches: 53,
      totalTerminals: 54,
    })
  show(<MerchantMetrics />)
  expect(await screen.findByText('۰')).toBeVisible()
  expect(screen.getByText('۲۱')).toBeVisible()
  expect(get).toHaveBeenCalledWith(`${admin}/merchants/metrics`, expect.any(AbortSignal))
})

it('uploads an Excel preview and refuses to commit an invalid batch', async () => {
  const path = `${admin}/organizations/sample/imports`
  const report = {
    id: 'batch',
    status: 'Preview',
    createdAt: '2026-12-20',
    expiresAt: '2099-01-01',
    totalRows: 1,
    validRows: 0,
    invalidRows: 1,
    importedRows: 0,
    rows: [
      {
        rowNumber: 2,
        employeeNumber: '001',
        errors: [{ column: 'mobile', code: 'invalid_mobile' }],
      },
    ],
  }
  vi.spyOn(api, 'get').mockImplementation(async (url) =>
    url === `${path}/batch` ? report : { items: [], total: 0, page: 1, pageSize: 20 },
  )
  const upload = vi.spyOn(api, 'upload').mockResolvedValue(report)
  const post = vi.spyOn(api, 'post')
  show(<OrganizationImports path={path} />, [
    'organizations.read',
    'organizations.employees.import',
  ])
  const file = new File(['synthetic'], 'synthetic.xlsx', {
    type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  })
  const input = screen.getByTestId('organization-import-file') as HTMLInputElement
  fireEvent.change(input, { target: { files: [file] } })
  fireEvent.submit(input.form!)
  expect(await screen.findByText('invalid_mobile')).toBeVisible()
  expect(screen.getByTestId('organization-import-commit')).toBeDisabled()
  expect(upload).toHaveBeenCalledWith(`${path}/preview`, expect.any(FormData), expect.any(Function))
  expect(post).not.toHaveBeenCalled()
})
