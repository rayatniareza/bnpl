import type { ReactNode } from 'react'
import { Link, NavLink, useLocation } from 'react-router'
import { ChevronLeft, Menu, PanelRight, type LucideIcon } from 'lucide-react'
import { create } from 'zustand'
import { Breadcrumb, Drawer, IconButton, PageHeader } from '@ry/ui'
import { Brand, Connection } from './index'

export type Item = { path: string; title: string; icon: LucideIcon; group?: string }
const useNav = create<{ collapsed: boolean; mobile: boolean }>(() => ({
  collapsed: false,
  mobile: false,
}))
const setOpen = (mobile: boolean) => useNav.setState({ mobile })
function Navigation({ items }: { items: Item[] }) {
  const { pathname } = useLocation()
  const active = items.filter(({ path }) => pathname === path || (path !== '/' && pathname.startsWith(`${path}/`)))
    .reduce<string | null>((match, item) => !match || item.path.length > match.length ? item.path : match, null)
  return (
    <nav className="navlist" aria-label="منوی اصلی">
      {items.map(({ path, title, icon: Icon, group }, i) => (
        <div key={path}>
          {group && items[i - 1]?.group !== group && <strong>{group}</strong>}
          <NavLink end={active !== path} to={path} title={title} aria-label={title} onClick={() => setOpen(false)}>
            <Icon size={20} aria-hidden="true" />
            <span>{title}</span>
          </NavLink>
        </div>
      ))}
    </nav>
  )
}
export function Portal({
  items,
  title,
  children,
  variant,
  actions,
  pageTitle,
}: {
  items: Item[]
  title: string
  children: ReactNode
  variant: 'admin' | 'merchant'
  actions?: ReactNode
  pageTitle?: string
}) {
  const { collapsed, mobile } = useNav()
  const { pathname } = useLocation()
  const current =
    pageTitle ?? items.filter(({ path }) => pathname === path || (path !== '/' && pathname.startsWith(`${path}/`)))
      .reduce<Item | undefined>((match, item) => !match || item.path.length > match.path.length ? item : match, undefined)?.title ?? 'صفحه پیدا نشد'
  return (
    <div className={`portal ${variant} ${collapsed ? 'compact' : ''}`}>
      <aside>
        <Brand title={collapsed ? '' : title} />
        <Navigation items={items} />
      </aside>
      <div className="min-w-0">
        <header className="topbar between">
          <div className="row">
            <div className="portal:hidden">
              <Drawer
                title={title}
                open={mobile}
                onOpenChange={setOpen}
                trigger={
                  <IconButton label="باز کردن منو">
                    <Menu />
                  </IconButton>
                }
              >
                <Navigation items={items} />
              </Drawer>
            </div>
            <div className="hidden portal:block">
              <IconButton
                label="تغییر اندازه منو"
                aria-expanded={!collapsed}
                onClick={() => useNav.setState({ collapsed: !collapsed })}
              >
                <PanelRight size={20} />
              </IconButton>
            </div>
            <span className="hidden sm:block font-semibold">{title}</span>
          </div>
          <Connection />
          {actions}
        </header>
        <main className="stack">
          <Breadcrumb>{current}</Breadcrumb>
          <PageHeader title={current} />
          {children}
        </main>
      </div>
    </div>
  )
}
export function Shortcuts({ items }: { items: Item[] }) {
  return (
    <section className="cards" aria-label="دسترسی سریع">
      {items.map(({ path, title, icon: Icon }) => (
        <Link className="panel shortcut" to={path} key={path}>
          <Icon className="tile" />
          <h3>{title}</h3>
          <ChevronLeft size={18} />
        </Link>
      ))}
    </section>
  )
}
