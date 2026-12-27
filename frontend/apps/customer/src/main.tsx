import { Link, NavLink, Routes, Route } from 'react-router'
import { Bell, CalendarDays, ChevronLeft, House, ShoppingBag, Store, UserRound, Wallet, Info } from 'lucide-react'
import { Button, PageHeader } from '@ry/ui'
import { Brand, Connection, Information, mount } from '@ry/shell'
import { Account } from './Account'
import { Installments } from './Installments'
import './style.css'

const pages = [
  { path: '/credit', title: 'اعتبار', icon: Wallet, detail: 'اعتبار خرید و پیگیری درخواست‌ها' },
  { path: '/stores', title: 'فروشگاه‌ها', icon: Store, detail: 'پذیرندگان طرف قرارداد' },
  { path: '/installments', title: 'اقساط', icon: CalendarDays, detail: 'سررسید و پرداخت' },
  { path: '/profile', title: 'پروفایل', icon: UserRound, detail: 'اطلاعات شخصی' },
]
const services = [...pages,
  { path: '/purchases', title: 'خریدهای من', detail: 'خریدهای تأییدشده و جزئیات هر سفارش', icon: ShoppingBag },
  { path: '/notifications', title: 'اعلان‌ها', detail: 'تأیید خرید و یادآوری پرداخت', icon: Bell },
]
function BottomNav() {
  return (
    <nav aria-label="منوی اصلی" className="dock">
      {[{ path: '/', title: 'خانه', icon: House }, ...pages].map(({ path, title, icon: Icon }) => (
        <NavLink key={path} to={path}>
          <Icon />
          {title}
        </NavLink>
      ))}
    </nav>
  )
}
function Services() {
  return (
    <>
      <h2>خدمات رای</h2>
      <section className="services">
        {services.map(({ path, title, detail, icon: Icon }) => (
          <Link className="panel shortcut" key={path} to={path}>
            <Icon className="tile" />
            <div>
              <h3>{title}</h3>
              <small>{detail}</small>
            </div>
            <ChevronLeft size={18} />
          </Link>
        ))}
      </section>
      <Button asChild variant="ghost">
        <Link to="/info">
          <Info size={20} />
          درباره برنامه
        </Link>
      </Button>
    </>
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
          <Route path="*" element={<Account services={<Services />} />} />
        </Routes>
      </main>
      <BottomNav />
    </div>
  )
}
mount(<Customer />, import.meta.env.VITE_API_URL)
