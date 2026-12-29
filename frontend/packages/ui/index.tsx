import { useId, useState, type ComponentProps, type ReactNode, type ReactElement } from 'react'
import {
  Dialog as D,
  DropdownMenu as Menu,
  Tabs as T,
  Tooltip as Tip,
  Toast as Notice,
  Slot,
} from 'radix-ui'
import { AlertCircle, ChevronLeft, Eye, EyeOff, Inbox, LoaderCircle, X, type LucideIcon } from 'lucide-react'
import { formatToman, jalali, type Money } from '@ry/localization'

type Children = { children: ReactNode }
type ButtonProps = ComponentProps<'button'> & {
  variant?: 'primary' | 'outline' | 'ghost' | 'danger'
  asChild?: boolean
}
export function Button({
  variant = 'primary',
  className = '',
  asChild,
  type = 'button',
  ...props
}: ButtonProps) {
  const Tag = asChild ? Slot.Root : 'button'
  return (
    <Tag type={asChild ? undefined : type} className={`btn ${variant} ${className}`} {...props} />
  )
}
export function IconButton({ label, ...props }: ButtonProps & { label: string }) {
  return <Button variant="ghost" className="icon" aria-label={label} {...props} />
}
type FieldProps = { label: string; error?: string }
function Field({
  label,
  error,
  children,
}: FieldProps & {
  children: (aria: { 'aria-invalid': boolean; 'aria-describedby'?: string }) => ReactNode
}) {
  const id = useId()
  return (
    <label className="field">
      {label}
      {children({ 'aria-invalid': !!error, 'aria-describedby': error ? id : undefined })}
      {error && (
        <small role="alert" id={id}>
          {error}
        </small>
      )}
    </label>
  )
}
export function Input({ label, error, 'aria-describedby': description, ...props }: FieldProps & ComponentProps<'input'>) {
  return (
    <Field label={label} error={error}>
      {(aria) => <input {...props} {...aria} aria-describedby={[description, aria['aria-describedby']].filter(Boolean).join(' ') || undefined} />}
    </Field>
  )
}
export function PasswordInput({
  label,
  error,
  id,
  'aria-describedby': description,
  ...props
}: FieldProps & Omit<ComponentProps<'input'>, 'type'>) {
  const generatedId = useId()
  const inputId = id ?? generatedId
  const errorId = `${generatedId}-error`
  const [visible, setVisible] = useState(false)
  return (
    <div className="field">
      <label htmlFor={inputId}>{label}</label>
      <div className="password-control">
        <input
          dir="ltr"
          {...props}
          id={inputId}
          type={visible ? 'text' : 'password'}
          aria-invalid={!!error}
          aria-describedby={[description, error && errorId].filter(Boolean).join(' ') || undefined}
        />
        <IconButton
          label={`نمایش ${label}`}
          title={visible ? `پنهان کردن ${label}` : `نمایش ${label}`}
          disabled={props.disabled}
          aria-controls={inputId}
          aria-pressed={visible}
          onPointerDown={(event) => {
            if (event.button === 0 && event.currentTarget.previousElementSibling === document.activeElement) {
              event.preventDefault()
            }
          }}
          onClick={() => setVisible((value) => !value)}
        >
          {visible ? <EyeOff size={18} aria-hidden="true" /> : <Eye size={18} aria-hidden="true" />}
        </IconButton>
      </div>
      {error && <small id={errorId} role="alert">{error}</small>}
    </div>
  )
}
export function Textarea({ label, error, ...props }: FieldProps & ComponentProps<'textarea'>) {
  return (
    <Field label={label} error={error}>
      {(aria) => <textarea {...props} {...aria} />}
    </Field>
  )
}
export function Select({ label, error, ...props }: FieldProps & ComponentProps<'select'>) {
  return (
    <Field label={label} error={error}>
      {(aria) => <select {...props} {...aria} />}
    </Field>
  )
}
export function Checkbox({ label, ...props }: ComponentProps<'input'> & { label: string }) {
  return (
    <label className="choice">
      <input {...props} type="checkbox" />
      {label}
    </label>
  )
}
export function Switch(props: ComponentProps<typeof Checkbox>) {
  return <Checkbox {...props} role="switch" />
}
export function RadioGroup({ label, options }: { label: string; options: string[] }) {
  const id = useId()
  return (
    <fieldset>
      <legend>{label}</legend>
      {options.map((option) => (
        <label key={option} className="choice">
          <input type="radio" name={id} value={option} />
          {option}
        </label>
      ))}
    </fieldset>
  )
}
export function Card({ children, className = '' }: Children & { className?: string }) {
  return <div className={`panel ${className}`}>{children}</div>
}
type Tone = 'success' | 'warning' | 'danger' | 'neutral'
export function Badge({ children, tone = 'neutral' }: Children & { tone?: Tone }) {
  return <span className={`badge ${tone}`}>{children}</span>
}
export function Alert({ children, tone = 'warning' }: Children & { tone?: Tone }) {
  return (
    <div className={`notice ${tone}`} role="alert">
      <AlertCircle />
      {children}
    </div>
  )
}
export function StatusIndicator({ children, tone }: ComponentProps<typeof Badge>) {
  return (
    <span role="status">
      <Badge tone={tone}>
        <i />
        {children}
      </Badge>
    </span>
  )
}

type DialogProps = Children & {
  title: string
  trigger: ReactElement
  open?: boolean
  onOpenChange?: (value: boolean) => void
  onCloseAutoFocus?: ComponentProps<typeof D.Content>['onCloseAutoFocus']
}
export function Dialog({
  title,
  children,
  trigger,
  drawer,
  onCloseAutoFocus,
  ...props
}: DialogProps & { drawer?: boolean }) {
  return (
    <D.Root {...props}>
      <D.Trigger asChild>{trigger}</D.Trigger>
      <D.Portal>
        <D.Overlay className="veil" />
        <D.Content aria-describedby={undefined} onCloseAutoFocus={onCloseAutoFocus} className={`modal ${drawer ? 'drawer' : ''}`}>
          <div className="between">
            <D.Title>{title}</D.Title>
            <D.Close asChild>
              <IconButton label="بستن">
                <X />
              </IconButton>
            </D.Close>
          </div>
          {children}
        </D.Content>
      </D.Portal>
    </D.Root>
  )
}
export function Drawer(props: DialogProps) {
  return <Dialog {...props} drawer />
}
export function DropdownMenu({
  trigger,
  items,
}: {
  trigger: ReactElement
  items: { label: string; action: () => void }[]
}) {
  return (
    <Menu.Root dir="rtl">
      <Menu.Trigger asChild>{trigger}</Menu.Trigger>
      <Menu.Portal>
        <Menu.Content className="popup" sideOffset={4}>
          {items.map(({ label, action }) => (
            <Menu.Item className="menu-item" key={label} onSelect={action}>
              {label}
            </Menu.Item>
          ))}
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
  )
}
export function Tooltip({ label, children }: { label: string; children: ReactElement }) {
  return (
    <Tip.Provider>
      <Tip.Root>
        <Tip.Trigger asChild>{children}</Tip.Trigger>
        <Tip.Portal>
          <Tip.Content className="popup" sideOffset={8}>
            {label}
          </Tip.Content>
        </Tip.Portal>
      </Tip.Root>
    </Tip.Provider>
  )
}
export function Tabs({ items, label }: { items: Record<string, ReactNode>; label: string }) {
  return (
    <T.Root dir="rtl" defaultValue={Object.keys(items)[0]}>
      <T.List aria-label={label}>
        {Object.keys(items).map((key) => (
          <T.Trigger key={key} value={key}>
            {key}
          </T.Trigger>
        ))}
      </T.List>
      {Object.entries(items).map(([key, node]) => (
        <T.Content key={key} value={key}>
          {node}
        </T.Content>
      ))}
    </T.Root>
  )
}
export function Toast({
  open,
  onOpenChange,
  children,
}: Children & { open: boolean; onOpenChange: (v: boolean) => void }) {
  return (
    <Notice.Provider label="پیام">
      <Notice.Root className="popup" open={open} onOpenChange={onOpenChange}>
        <Notice.Title>{children}</Notice.Title>
      </Notice.Root>
      <Notice.Viewport label="اعلان‌ها" className="toasts" />
    </Notice.Provider>
  )
}
export function Table({
  headers,
  rows,
  caption,
}: {
  headers: string[]
  rows: ReactNode[][]
  caption: string
}) {
  return (
    <div className="overflow-x-auto">
      <table>
        <caption>{caption}</caption>
        <thead>
          <tr>
            {headers.map((h) => (
              <th scope="col" key={h}>
                {h}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, i) => (
            <tr key={i}>
              {row.map((cell, j) => (
                <td key={j}>{cell}</td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
export function Skeleton() {
  return <div className="h-6 rounded-control bg-canvas" aria-hidden />
}
export function Spinner({ label = 'در حال بارگذاری' }: { label?: string }) {
  return (
    <span role="status" className="inline-flex items-center gap-2">
      <LoaderCircle className="animate-spin" />
      {label}
    </span>
  )
}
export function EmptyState({
  title,
  children,
  icon: Icon = Inbox,
}: Children & { title: string; icon?: LucideIcon }) {
  return (
    <div className="empty">
      <Icon />
      <h2>{title}</h2>
      <p>{children}</p>
    </div>
  )
}
export function ErrorState({ message, retry }: { message: string; retry?: () => void }) {
  return (
    <div className="stack">
      <Alert tone="danger">{message}</Alert>
      {retry && <Button onClick={retry}>تلاش دوباره</Button>}
    </div>
  )
}
export function PageHeader({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <header className="between">
      <h1>{title}</h1>
      {children}
    </header>
  )
}
export function Breadcrumb({ children }: Children) {
  return (
    <nav className="crumb" aria-label="مسیر صفحه">
      <a href={import.meta.env.RY_HTTP_DEMO === '1' ? import.meta.env.BASE_URL : '/'}>خانه</a>
      <ChevronLeft size={16} />
      <span aria-current="page">{children}</span>
    </nav>
  )
}
export function MoneyDisplay({ value }: { value: Money }) {
  return (
    <span>
      <bdi dir="ltr">{formatToman(value).split(' ')[0]}</bdi> تومان
    </span>
  )
}
export function DateDisplay({ value }: { value: Date }) {
  return <time dateTime={value.toISOString()}>{jalali(value)}</time>
}
