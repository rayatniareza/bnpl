import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { Link, NavLink, useLocation } from 'react-router'
import { ChevronDown, ChevronLeft, Menu, PanelRightClose, PanelRightOpen, type LucideIcon } from 'lucide-react'
import { Breadcrumb, Drawer, IconButton, PageHeader } from '@ry/ui'
import { Brand, Connection } from './index'

export type Item = { path: string; title: string; icon: LucideIcon; group?: string }
const backofficePreference = 'ry-backoffice-sidebar'
function savedCompact() {
  try { return window.localStorage.getItem(backofficePreference) === 'compact' } catch { return false }
}
function Navigation({ items, active, groups, onGroupToggle, onNavigate }: {
  items: Item[]
  active?: Item
  groups?: ReadonlySet<string>
  onGroupToggle?: (group: string) => void
  onNavigate?: () => void
}) {
  const navId = useId()
  const sections: { key: string; group?: string; items: Item[] }[] = []
  for (const item of items) {
    const previous = sections.at(-1)
    if (item.group && previous?.group === item.group) previous.items.push(item)
    else sections.push({ key: item.path, group: item.group, items: [item] })
  }
  function links(entries: Item[]) {
    return entries.map(({ path, title, icon: Icon }) => (
      <NavLink key={path} end={active?.path !== path} to={path} title={title} aria-label={title} onClick={onNavigate}>
        <Icon size={20} aria-hidden="true" />
        <span>{title}</span>
      </NavLink>
    ))
  }
  return (
    <nav className="navlist" aria-label="منوی اصلی">
      {sections.map(({ key, group, items: entries }, i) => {
        if (!group) return <div key={key}>{links(entries)}</div>
        const id = `${navId}-group-${i}`
        const open = groups?.has(group) ?? true
        return (
          <div key={key} className="nav-group-start">
            {onGroupToggle ? (
              <button
                type="button"
                className="nav-group-toggle"
                data-active={active?.group === group}
                aria-controls={id}
                aria-expanded={open}
                onClick={() => onGroupToggle(group)}
              >
                {group}
                <ChevronDown size={16} aria-hidden="true" />
              </button>
            ) : <strong>{group}</strong>}
            <div id={id} hidden={!open}>{links(entries)}</div>
          </div>
        )
      })}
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
  const [collapsed, setCollapsed] = useState(() => variant === 'admin' && savedCompact())
  const [mobile, setOpen] = useState(false)
  const sidebarId = useId()
  const desktopToggle = useRef<HTMLButtonElement>(null)
  const location = useLocation()
  const active = items.filter(({ path }) => location.pathname === path || (path !== '/' && location.pathname.startsWith(`${path}/`)))
    .reduce<Item | undefined>((match, item) => !match || item.path.length > match.path.length ? item : match, undefined)
  const activeGroup = variant === 'admin' ? active?.group : undefined
  const [disclosure, setDisclosure] = useState(() => ({
    location,
    activeGroup,
    expanded: new Set(activeGroup ? [activeGroup] : []),
  }))
  if (variant === 'admin' && (disclosure.location !== location || disclosure.activeGroup !== activeGroup)) {
    // Reopen the current section on each navigation, without closing independently opened sections.
    setDisclosure({ location, activeGroup, expanded: activeGroup ? new Set(disclosure.expanded).add(activeGroup) : disclosure.expanded })
  }
  function toggleGroup(group: string) {
    setDisclosure((previous) => {
      const expanded = new Set(previous.expanded)
      if (expanded.has(group)) expanded.delete(group)
      else expanded.add(group)
      return { ...previous, expanded }
    })
  }
  const collapsible = variant === 'admin' ? { groups: disclosure.expanded, onGroupToggle: toggleGroup } : undefined
  useEffect(() => {
    // Keep this aligned with --breakpoint-portal: a hidden trigger must not leave the page modal.
    const desktop = window.matchMedia?.('(min-width: 60rem)')
    if (!desktop) return
    const closeOnDesktop = (event: MediaQueryListEvent) => { if (event.matches) setOpen(false) }
    desktop.addEventListener('change', closeOnDesktop)
    return () => desktop.removeEventListener('change', closeOnDesktop)
  }, [])
  function toggleSidebar() {
    const next = !collapsed
    setCollapsed(next)
    if (variant === 'admin') {
      try { window.localStorage.setItem(backofficePreference, next ? 'compact' : 'expanded') } catch { /* Keep the in-memory preference. */ }
    }
  }
  const toggleLabel = collapsed ? 'باز کردن نوار کناری' : 'جمع کردن منو'
  const current = pageTitle ?? active?.title ?? 'صفحه پیدا نشد'
  return (
    <div className={`portal ${variant} ${collapsed ? 'compact' : ''}`}>
      <aside id={sidebarId}>
        <Brand reversed={variant === 'admin'} />
        <Navigation items={items} active={active} {...(collapsed ? undefined : collapsible)} />
      </aside>
      <div className="min-w-0">
        <header className="topbar between">
          <div className="row">
            <div className="portal:hidden">
              <Drawer
                title={title}
                open={mobile}
                onOpenChange={setOpen}
                onCloseAutoFocus={(event) => {
                  const toggle = desktopToggle.current
                  if (toggle?.getClientRects().length) {
                    event.preventDefault()
                    toggle.focus()
                  }
                }}
                trigger={
                  <IconButton label="باز کردن منو">
                    <Menu />
                  </IconButton>
                }
              >
                <Navigation items={items} active={active} {...collapsible} onNavigate={() => setOpen(false)} />
              </Drawer>
            </div>
            <div className="hidden portal:block">
              <IconButton
                ref={desktopToggle}
                label={toggleLabel}
                title={toggleLabel}
                aria-controls={sidebarId}
                aria-expanded={!collapsed}
                onClick={toggleSidebar}
              >
                {collapsed ? <PanelRightOpen size={20} aria-hidden="true" /> : <PanelRightClose size={20} aria-hidden="true" />}
              </IconButton>
            </div>
            <div className="portal:hidden"><Brand /></div>
            <span className="hidden portal:block font-semibold">{title}</span>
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
