import { useEffect, useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { Eye, EyeOff, ShieldCheck } from 'lucide-react'
import { ApiError } from '@ry/api-client'
import { Brand } from '@ry/shell'
import { Alert, Button, Card, ErrorState, Input, Spinner } from '@ry/ui'
import { api, auth, errorText, Staff, type Session } from './common'

export const passwordHint = 'حداقل ۱۲ نویسه شامل حروف بزرگ و کوچک انگلیسی، عدد و نشانه'
export const password = z
  .string()
  .min(12)
  .regex(/[a-z]/)
  .regex(/[A-Z]/)
  .regex(/[0-9]/)
  .regex(/[^A-Za-z0-9]/)
type Credentials = {
  username: string
  password: string
  currentPassword: string
  newPassword: string
  confirmPassword: string
}
export function CredentialsForm({
  change,
  success,
  expired,
}: {
  change: boolean
  success: (session: Session) => void
  expired?: boolean
}) {
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
    setError,
  } = useForm<Credentials>()
  const [visible, toggle] = useState(false)
  const title = change ? 'تغییر رمز عبور' : 'ورود به پنل مدیریت'
  const type = visible ? 'text' : 'password'
  const required = 'این فیلد الزامی است.'
  return (
    <form
      className="stack"
      noValidate
      onSubmit={handleSubmit(async (data) => {
        try {
          const { username, password, currentPassword, newPassword } = data
          success(
            await api.post<Session>(
              `${auth}/${change ? 'change-password' : 'login'}`,
              change ? { currentPassword, newPassword } : { username: username.trim(), password },
            ),
          )
        } catch (e) {
          const invalid = e instanceof ApiError && [400, 401, 403].includes(e.status ?? 0)
          setError('root', {
            message: invalid
              ? change
                ? 'رمز فعلی یا رمز جدید معتبر نیست.'
                : 'نام کاربری یا رمز عبور نادرست است.'
              : errorText(e),
          })
        }
      })}
    >
      <h1>{title}</h1>
      {expired && <Alert>نشست شما پایان یافته است. دوباره وارد شوید.</Alert>}
      {change ? (
        <>
          <Input
            label="رمز عبور فعلی"
            dir="ltr"
            type={type}
            autoComplete="current-password"
            {...register('currentPassword', { required })}
            error={errors.currentPassword?.message}
          />
          <Input
            label="رمز عبور جدید"
            dir="ltr"
            type={type}
            autoComplete="new-password"
            {...register('newPassword', {
              required,
              validate: (v) => password.safeParse(v).success || passwordHint,
            })}
            error={errors.newPassword?.message}
          />
          <small>{passwordHint}</small>
          <Input
            label="تکرار رمز عبور جدید"
            dir="ltr"
            type={type}
            autoComplete="new-password"
            {...register('confirmPassword', {
              required,
              validate: (v, data) => v === data.newPassword || 'رمزهای عبور یکسان نیستند.',
            })}
            error={errors.confirmPassword?.message}
          />
        </>
      ) : (
        <>
          <Input
            label="نام کاربری یا ایمیل"
            dir="ltr"
            autoComplete="username"
            {...register('username', { required, validate: (v) => !!v.trim() || required })}
            error={errors.username?.message}
          />
          <Input
            label="رمز عبور"
            dir="ltr"
            autoComplete="current-password"
            type={type}
            {...register('password', { required })}
            error={errors.password?.message}
          />
        </>
      )}
      <Button variant="ghost" aria-pressed={visible} onClick={() => toggle(!visible)}>
        {visible ? <EyeOff size={18} /> : <Eye size={18} />}{' '}
        {visible ? 'پنهان کردن رمز' : 'نمایش رمز عبور'}
      </Button>
      {errors.root && <Alert tone="danger">{errors.root.message}</Alert>}
      <Button type="submit" disabled={isSubmitting}>
        {isSubmitting ? 'در حال بررسی…' : change ? title : 'ورود'}
      </Button>
    </form>
  )
}

export function Auth({ children }: { children: (actions: ReactNode) => ReactNode }) {
  const client = useQueryClient()
  const [session, setSession] = useState<Session | null>()
  const [expired, setExpired] = useState(false)
  const [failed, setFailed] = useState(false)
  const [leaving, setLeaving] = useState(false)
  const { pathname } = useLocation()
  const navigate = useNavigate()
  useEffect(() => {
    const controller = new AbortController()
    function expire() {
      client.clear()
      setSession(null)
      setExpired(true)
    }
    if (session === undefined) {
      api
        .get<{ authenticated: boolean }>(`${auth}/status`, controller.signal)
        .then((status) =>
          status.authenticated ? api.get<Session>(`${auth}/me`, controller.signal) : null,
        )
        .then((result) => {
          if (!controller.signal.aborted) setSession(result)
        })
        .catch((e) => {
          if (controller.signal.aborted) return
          if (e instanceof ApiError && e.status === 401) setSession(null)
          else setFailed(true)
        })
    }
    const timer = session
      ? window.setTimeout(expire, Math.max(0, Date.parse(session.expiresAt) - Date.now()))
      : undefined
    window.addEventListener('ry:expired', expire)
    return () => {
      controller.abort()
      window.clearTimeout(timer)
      window.removeEventListener('ry:expired', expire)
    }
  }, [client, session])
  if (failed)
    return (
      <ErrorState
        message="بررسی نشست یا خروج از سامانه ممکن نشد."
        retry={() => window.location.reload()}
      />
    )
  if (session === undefined || leaving) return <Spinner />
  if (!session && pathname != '/login') return <Navigate to="/login" replace />
  if (session?.mustChangePassword && pathname != '/password')
    return <Navigate to="/password" replace />
  if (session && pathname === '/login') return <Navigate to="/" replace />
  const logout = (
    <Button
      variant="outline"
      onClick={async () => {
        setLeaving(true)
        client.clear()
        try {
          await api.post(`${auth}/logout`)
          setSession(null)
          setExpired(false)
        } catch (e) {
          if (e instanceof ApiError && e.status === 401) setSession(null)
          else setFailed(true)
        } finally {
          setLeaving(false)
        }
      }}
    >
      خروج
    </Button>
  )
  if (!session || pathname === '/password')
    return (
      <main className="bo-auth">
        <Card className="stack">
          <div className="between">
            <Brand title="مدیریت سامانه" />
            <ShieldCheck />
          </div>
          {session?.mustChangePassword && <Alert>برای ادامه، رمز عبور موقت را تغییر دهید.</Alert>}
          <CredentialsForm
            key={pathname}
            change={!!session}
            expired={expired}
            success={(next) => {
              client.clear()
              setExpired(false)
              setSession(next)
              navigate(next.mustChangePassword ? '/password' : '/', { replace: true })
            }}
          />
          {session && logout}
        </Card>
      </main>
    )
  return (
    <Staff.Provider key={session.sessionId} value={session}>
      {children(logout)}
    </Staff.Provider>
  )
}
