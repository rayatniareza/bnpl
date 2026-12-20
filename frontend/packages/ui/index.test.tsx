// @vitest-environment jsdom
import '@testing-library/jest-dom/vitest'
import { it, expect, vi, afterEach } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Button, Dialog, EmptyState, ErrorState, Input, Skeleton, Spinner } from './index'
afterEach(cleanup)
it('activates from keyboard, but not while disabled', async () => {
  const user = userEvent.setup(),
    click = vi.fn()
  render(
    <>
      <Button onClick={click}>اول</Button>
      <Button onClick={click} disabled>
        دوم
      </Button>
    </>,
  )
  await user.tab()
  await user.keyboard('{Enter}')
  await user.click(screen.getByText('دوم'))
  expect(click).toHaveBeenCalledOnce()
})
it('associates validation text with the invalid input', () => {
  render(<Input label="نام" error="الزامی" required />)
  const input = screen.getByRole('textbox', { name: /نام/ })
  expect(input).toBeInvalid()
  expect(input).toHaveAccessibleDescription('الزامی')
})
it('names dialog, moves focus, closes on Escape and restores focus', async () => {
  const user = userEvent.setup()
  render(
    <Dialog title="تنظیمات" trigger={<Button>باز</Button>}>
      متن
    </Dialog>,
  )
  const button = screen.getByText('باز')
  await user.click(button)
  expect(screen.getByRole('dialog', { name: 'تنظیمات' })).toContainElement(
    document.activeElement as HTMLElement,
  )
  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(button).toHaveFocus()
})
it('presents the empty state and guidance', () => {
  render(<EmptyState title="خالی">بعداً بررسی کنید</EmptyState>)
  expect(screen.getByRole('heading')).toHaveTextContent('خالی')
  expect(screen.getByText('بعداً بررسی کنید')).toBeVisible()
})
it('announces errors and allows retry', async () => {
  const retry = vi.fn()
  render(<ErrorState message="خطا" retry={retry} />)
  expect(screen.getByRole('alert')).toHaveTextContent('خطا')
  await userEvent.click(screen.getByRole('button'))
  expect(retry).toHaveBeenCalledOnce()
})
it('announces only one loading status', () => {
  render(
    <>
      <Skeleton />
      <Spinner />
    </>,
  )
  expect(screen.getByRole('status')).toHaveTextContent('در حال بارگذاری')
})
