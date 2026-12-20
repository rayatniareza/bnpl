import { Alert, Badge, Button, Checkbox, Dialog, Input } from '@ry/ui'
import { admin, api, Confirm, date, Listing, Resource, useStaff, type Page } from './common'
import { passwordHint } from './Auth'
import { Revoke, Sessions } from './Customers'

const users = `${admin}/users`
const roles = `${admin}/roles`
type Role = { id: string; name: string; permissions: string[]; system: boolean; version: string }
type User = {
  id: string
  username: string
  displayName: string
  roles: string[]
  suspended: boolean
  createdAt: string
  version: string
  mustChangePassword: boolean
}
type Permission = { code: string; name: string; description: string }
const groups = {
  'identity.users': 'کاربران',
  'identity.roles': 'نقش‌ها',
  'identity.sessions': 'نشست‌ها',
  customers: 'مشتریان',
  'customers.documents': 'مدارک',
  'customers.kyc': 'احراز هویت',
  merchants: 'پذیرندگان',
  organizations: 'سازمان‌ها',
  audit: 'رویدادها',
  system: 'سامانه',
}
const roleTitles: Record<string, string> = {
  SuperAdmin: 'مدیر کل',
  Administrator: 'مدیر سامانه',
  CustomerSupport: 'پشتیبان مشتریان',
  KycReviewer: 'کارشناس احراز هویت',
  OperationsOfficer: 'کارشناس عملیات',
  Auditor: 'حسابرس',
}
function Matrix({ role, readOnly = false }: { role?: Role; readOnly?: boolean }) {
  const { can } = useStaff()
  return (
    <Resource<Permission[]> path={`${admin}/permissions?details=true`}>
      {(items) => (
        <div className="bo-matrix">
          {Object.entries(groups).map(([prefix, title]) => {
            const entries = items.filter(
              (p) =>
                p.code.startsWith(`${prefix}.`) &&
                (prefix !== 'customers' || p.code.split('.').length === 2),
            )
            return (
              <fieldset key={prefix}>
                <legend>{title}</legend>
                {entries.map((p) => (
                  <div key={p.code}>
                    <Checkbox
                      name="permissions"
                      value={p.code}
                      label={p.name}
                      defaultChecked={role?.permissions.includes(p.code)}
                      disabled={readOnly || !can(p.code)}
                    />
                    <small>{p.description}</small>
                  </div>
                ))}
              </fieldset>
            )
          })}
        </div>
      )}
    </Resource>
  )
}
function RoleForm({ role }: { role?: Role }) {
  return (
    <Confirm
      title={role ? 'ویرایش نقش' : 'ایجاد نقش'}
      run={(form) => {
        const body = {
          name: form.get('name'),
          permissions: form.getAll('permissions'),
          version: role?.version,
        }
        return role ? api.put(`${roles}/${role.id}`, body) : api.post(roles, body)
      }}
    >
      <Input name="name" label="نام نقش" defaultValue={role?.name} required maxLength={64} />
      <Matrix role={role} />
    </Confirm>
  )
}
export function Roles() {
  const { can } = useStaff()
  return (
    <Listing<Role>
      path={roles}
      caption="نقش‌ها و دسترسی‌ها"
      extra={
        can('identity.roles.create') && (
          <div>
            <RoleForm />
          </div>
        )
      }
      headers={['نام نقش', 'نوع', 'تعداد مجوزها', 'عملیات']}
      row={(role) => [
        <bdi>{roleTitles[role.name] ?? role.name}</bdi>,
        role.system ? 'سیستمی' : 'سفارشی',
        role.permissions.length.toLocaleString('fa-IR'),
        <div className="bo-actions" key={`${role.id}-${role.version}`}>
          <Dialog
            title={roleTitles[role.name] ?? role.name}
            trigger={<Button variant="outline">نمایش دسترسی‌ها</Button>}
          >
            <Matrix role={role} readOnly />
          </Dialog>
          {!role.system && can('identity.roles.update') && role.permissions.every(can) && (
            <RoleForm role={role} />
          )}
        </div>,
      ]}
    />
  )
}
async function loadRoles() {
  const result: Role[] = []
  for (let page = 1; ; page++) {
    const data = await api.get<Page<Role>>(`${roles}?page=${page}&pageSize=20`)
    result.push(...data.items)
    if (result.length >= data.total || !data.items.length) return result
  }
}
function RoleChoices({ current = [] }: { current?: string[] }) {
  const { can, roles: held } = useStaff()
  return (
    <Resource<Role[]> path={`${roles}?choices`} load={loadRoles}>
      {(items) => (
        <fieldset>
          <legend>نقش‌های کاربر</legend>
          {items.map((role) => (
            <Checkbox
              key={role.id}
              name="roles"
              value={role.name}
              label={roleTitles[role.name] ?? role.name}
              defaultChecked={current.includes(role.name)}
              disabled={
                !role.permissions.every(can) ||
                (role.name === 'SuperAdmin' && !held.includes(role.name))
              }
            />
          ))}
        </fieldset>
      )}
    </Resource>
  )
}
function UserActions({ user }: { user: User }) {
  const { can, id } = useStaff()
  const path = `${users}/${user.id}`
  const { version, suspended } = user
  const action = suspended ? 'activate' : 'suspend'
  if (user.id === id) return <Badge>حساب شما</Badge>
  return (
    <div className="bo-actions">
      {can('identity.users.update') && (
        <Confirm
          title="ویرایش کاربر"
          run={(form) => api.put(path, { displayName: form.get('displayName'), version })}
        >
          <Input label="نام نمایشی" name="displayName" defaultValue={user.displayName} required />
        </Confirm>
      )}
      {can('identity.users.manage_roles') &&
        can('identity.roles.assign') &&
        can('identity.roles.read') && (
          <Confirm
            title="تخصیص نقش"
            run={(form) => api.put(`${path}/roles`, { roles: form.getAll('roles'), version })}
          >
            <RoleChoices current={user.roles} />
          </Confirm>
        )}
      {can(`identity.users.${action}`) && (
        <Confirm
          title={suspended ? 'فعال‌سازی کاربر' : 'تعلیق کاربر'}
          reason
          danger={!suspended}
          run={(form) => api.post(`${path}/${action}`, { reason: form.get('reason'), version })}
        >
          {user.displayName}
        </Confirm>
      )}
      {can('identity.sessions.read') && (
        <Dialog title="نشست‌های فعال" trigger={<Button variant="outline">نشست‌ها</Button>}>
          <Sessions path={path} />
        </Dialog>
      )}
      <Revoke path={path} />
    </div>
  )
}
export function Users() {
  const { can } = useStaff()
  const create = can('identity.users.create') &&
    can('identity.roles.assign') &&
    can('identity.roles.read') && (
      <div>
        <Confirm
          title="ایجاد کاربر"
          run={(form) =>
            api.post(users, {
              username: form.get('username'),
              displayName: form.get('displayName'),
              password: form.get('password'),
              roles: form.getAll('roles'),
            })
          }
        >
          <Input
            label="نام کاربری یا ایمیل"
            name="username"
            dir="ltr"
            autoComplete="off"
            required
          />
          <Input label="نام نمایشی" name="displayName" required />
          <Input
            label="رمز عبور موقت"
            name="password"
            dir="ltr"
            type="password"
            autoComplete="new-password"
            required
            minLength={12}
          />
          <small>{passwordHint}</small>
          <Alert>کاربر در اولین ورود باید رمز را تغییر دهد.</Alert>
          <RoleChoices />
        </Confirm>
      </div>
    )
  return (
    <Listing<User>
      path={users}
      caption="کاربران اداری"
      extra={create}
      headers={['نام کاربری', 'نام نمایشی', 'نقش‌ها', 'وضعیت', 'تاریخ ایجاد', 'عملیات']}
      row={(user) => [
        <bdi>{user.username}</bdi>,
        user.displayName,
        user.roles.map((r) => roleTitles[r] ?? r).join('، '),
        <Badge tone={user.suspended ? 'danger' : 'success'}>
          {user.suspended ? 'تعلیق شده' : user.mustChangePassword ? 'رمز موقت' : 'فعال'}
        </Badge>,
        date(user.createdAt),
        <UserActions key={`${user.id}-${user.version}`} user={user} />,
      ]}
    />
  )
}
