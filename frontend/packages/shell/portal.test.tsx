// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { LayoutDashboard } from 'lucide-react'
import { Link, MemoryRouter } from 'react-router'
import { afterEach, expect, it, vi } from 'vitest'
import { Portal } from './portal'

vi.mock('./index', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./index')>()),
  Connection: () => null,
}))

afterEach(() => {
  cleanup()
  window.localStorage.clear()
})

const items = [
  { path: '/', title: 'داشبورد', group: 'مدیریت' },
  { path: '/customers', title: 'مشتریان', group: 'مشتریان و اعتبار' },
  { path: '/customers/reports', title: 'گزارش مشتریان', group: 'مشتریان و اعتبار' },
  { path: '/orders', title: 'سفارش‌ها', group: 'عملیات' },
].map((item) => ({ ...item, icon: LayoutDashboard }))

function show(path = '/') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Portal title="مدیریت سامانه" variant="admin" items={items}>
        <Link to="/customers/reports/case">باز کردن پرونده</Link>
      </Portal>
    </MemoryRouter>,
  )
}

it('independently toggles filtered groups and reopens the most specific active group on navigation', async () => {
  const user = userEvent.setup()
  show()
  const nav = within(screen.getByRole('navigation', { name: 'منوی اصلی' }))
  const management = nav.getByRole('button', { name: 'مدیریت' })
  const customers = nav.getByRole('button', { name: 'مشتریان و اعتبار' })
  const operations = nav.getByRole('button', { name: 'عملیات' })
  expect(nav.queryByRole('button', { name: 'مالی' })).not.toBeInTheDocument()
  expect(management).toHaveAttribute('aria-expanded', 'true')
  expect(customers).toHaveAttribute('aria-expanded', 'false')
  expect(nav.queryByRole('link', { name: 'مشتریان' })).not.toBeInTheDocument()
  await user.click(operations)
  await user.click(customers)
  expect(operations).toHaveAttribute('aria-expanded', 'true')
  expect(customers).toHaveAttribute('aria-expanded', 'true')
  expect(management).toHaveAttribute('aria-expanded', 'true')
  await user.click(nav.getByRole('link', { name: 'مشتریان' }))
  await user.click(customers)
  expect(customers).toHaveAttribute('aria-expanded', 'false')
  await user.click(screen.getByRole('link', { name: 'باز کردن پرونده' }))
  expect(customers).toHaveAttribute('aria-expanded', 'true')
  expect(operations).toHaveAttribute('aria-expanded', 'true')
  expect(nav.getByRole('link', { name: 'گزارش مشتریان' })).toHaveAttribute('aria-current', 'page')
  expect(nav.getByRole('link', { name: 'مشتریان' })).not.toHaveAttribute('aria-current')
})

it('keeps all permitted links usable in the saved compact rail and uses disclosures in the drawer', async () => {
  const user = userEvent.setup()
  const view = show()
  await user.click(screen.getByRole('button', { name: 'جمع کردن منو' }))
  view.unmount()
  show()
  const nav = within(screen.getByRole('navigation', { name: 'منوی اصلی' }))
  expect(nav.queryByRole('button')).not.toBeInTheDocument()
  expect(nav.getByRole('link', { name: 'مشتریان' })).toBeVisible()
  expect(nav.getByRole('link', { name: 'سفارش‌ها' })).toBeVisible()
  const trigger = screen.getByRole('button', { name: 'باز کردن منو' })
  await user.click(trigger)
  const drawer = within(screen.getByRole('dialog', { name: 'مدیریت سامانه' }))
  await user.click(drawer.getByRole('button', { name: 'عملیات' }))
  await user.click(drawer.getByRole('link', { name: 'سفارش‌ها' }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
  expect(screen.getByRole('button', { name: 'باز کردن نوار کناری' })).toHaveAttribute('aria-expanded', 'false')
  expect(nav.getByRole('link', { name: 'سفارش‌ها' })).toHaveAttribute('aria-current', 'page')
})
