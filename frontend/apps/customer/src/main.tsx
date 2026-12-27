import { NavLink, Routes, Route } from 'react-router'
import { CalendarDays, House, Store, UserRound, Wallet } from 'lucide-react'
import { PageHeader } from '@ry/ui'
import { Brand, Connection, Information, mount } from '@ry/shell'
import { Account } from './Account'
import { Installments } from './Installments'
import './style.css'

const pages = [
  { path: '/credit', title: 'اعتبار', icon: Wallet },
  { path: '/stores', title: 'فروشگاه‌ها', icon: Store },
  { path: '/installments', title: 'اقساط', icon: CalendarDays },
  { path: '/profile', title: 'پروفایل', icon: UserRound },
]
function BottomNav() {
  return (
    <nav aria-label="منوی اصلی" className="dock">
      {[{ path: '/', title: 'خانه', icon: House }, ...pages].map(({ path, title, icon: Icon }) => (
        <NavLink key={path} to={path}>
          <Icon aria-hidden="true" />
          {title}
        </NavLink>
      ))}
    </nav>
  )
}
function Customer() {
  return (
    <div className="customer stack">
      <header className="between">
        <Brand title="رای" />
        <Connection />
      </header>
      <main className="stack">
        <Routes>
          <Route
            path="/info"
            element={
              <>
                <PageHeader title="درباره برنامه" />
                <Information />
              </>
            }
          />
          <Route path="/installments" element={<Installments />} />
          <Route path="*" element={<Account />} />
        </Routes>
      </main>
      <BottomNav />
    </div>
  )
}
mount(<Customer />, import.meta.env.VITE_API_URL)
