import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { latinDigits } from '@ry/localization'
import { Badge, Input, Select } from '@ry/ui'
import { admin, date, Resource, type Page, useStaff } from '../common'

export const finance = `${admin}/finance`
export const statuses: Record<string, string> = {
  Active: 'فعال',
  Inactive: 'غیرفعال',
  Suspended: 'معلق',
  Open: 'باز',
  Closed: 'بسته',
  Draft: 'پیش‌نویس',
  PendingApproval: 'در انتظار تأیید',
  Posted: 'ثبت قطعی',
  Rejected: 'رد شده',
  Cancelled: 'لغو شده',
  Canceled: 'لغو شده',
  Locked: 'قفل شده',
}
export function Status({ value }: { value: string }) {
  return (
    <Badge
      tone={
        ['Posted', 'Active', 'Open'].includes(value)
          ? 'success'
          : value === 'PendingApproval'
            ? 'warning'
            : value === 'Rejected'
              ? 'danger'
              : 'neutral'
      }
    >
      {statuses[value] ?? value}
    </Badge>
  )
}
export function JournalLink({ id, text }: { id: string; text: string }) {
  return useStaff().can('finance.journals.read') ? (
    <Link className="fin-link" data-testid="journal-detail" to={`/finance/journals/${id}`}>
      <bdi>{text}</bdi>
    </Link>
  ) : (
    <bdi>{text}</bdi>
  )
}
export function DateField({
  label,
  name,
  initial = '',
  required = false,
}: {
  label: string
  name: string
  initial?: string
  required?: boolean
}) {
  const [day, setDay] = useState(initial)
  return (
    <div>
      <Input
        label={`${label} (میلادی)`}
        type="date"
        name={name}
        required={required}
        value={day}
        onChange={(e) => setDay(e.target.value)}
      />
      {day && <small>{date(day)}</small>}
    </div>
  )
}
export type Account = {
  id: string
  code: string
  name: string
  description?: string
  accountType: string
  normalBalance: string
  parentId?: string
  level: number
  isPosting: boolean
  isSystem: boolean
  status: string
  partyPolicy: string
  partyType?: string
  version: number
}
export type Party = {
  id: string
  partyType: string
  displayReference: string
  status: string
  sourceModule: string
  externalReferenceId: string
}
export function Picker({
  party = false,
  posting = false,
  parent = false,
  initial = '',
  required = false,
  onSelect,
}: {
  party?: boolean
  posting?: boolean
  parent?: boolean
  initial?: string
  required?: boolean
  onSelect?: (id: string) => void
}) {
  const [value, setValue] = useState(initial)
  const [term, setTerm] = useState('')
  const [search, setSearch] = useState('')
  useEffect(() => {
    const timer = setTimeout(() => setSearch(latinDigits(term.trim())), 250)
    return () => clearTimeout(timer)
  }, [term])
  const label = party ? 'حساب تفصیلی' : parent ? 'حساب والد' : 'حساب'
  const params = new URLSearchParams({ search, pageSize: '50', page: '1' })
  return (
    <div className="fin-pick">
      <Input
        name={party ? 'partySearch' : 'accountSearch'}
        label={`جست‌وجوی ${label}`}
        maxLength={100}
        value={term}
        onChange={(e) => {
          setTerm(e.target.value)
          setValue('')
          onSelect?.('')
        }}
      />
      <Resource<Page<Account | Party>>
        path={`${finance}/${party ? 'parties' : 'accounts'}?${params}`}
      >
        {({ items }) => (
          <Select
            label={label}
            name={party ? 'partyId' : parent ? 'parentId' : 'accountId'}
            value={value}
            required={required}
            onChange={(e) => {
              setValue(e.target.value)
              onSelect?.(e.target.value)
            }}
          >
            <option value="">{required ? 'انتخاب کنید' : 'بدون انتخاب'}</option>
            {value && !items.some((x) => x.id === value) && <option value={value}>{value}</option>}
            {items.map((x) => (
              <option
                key={x.id}
                value={x.id}
                disabled={
                  (posting && (x.status !== 'Active' || ('isPosting' in x && !x.isPosting))) ||
                  (parent && 'isPosting' in x && x.isPosting)
                }
              >
                {'code' in x ? `${x.code} · ${x.name}` : x.displayReference}
              </option>
            ))}
          </Select>
        )}
      </Resource>
    </div>
  )
}
