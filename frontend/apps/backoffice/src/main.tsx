import { Suspense, lazy, type ReactNode } from 'react'
import { Routes, Route, Navigate, matchPath, useLocation, useParams } from 'react-router'
import {
  Activity,
  Building,
  ChartColumn,
  Cog,
  LayoutDashboard,
  Layers,
  Palette,
  KeyRound,
  ClipboardCheck,
  ScrollText,
  ShoppingCart,
  Store,
  Users,
  Wallet,
} from 'lucide-react'
import { Alert, Spinner } from '@ry/ui'
import { mount } from '@ry/shell'
import { Portal, Shortcuts, type Item } from '@ry/shell/portal'
import Health from './Health'
import { Auth } from './Auth'
import { useStaff } from './common'
import { CustomerDetail, Customers, Metrics } from './Customers'
import { Customer360Lookup, Customer360Profile, customer360Path } from './Customer360'
import { CreateTicket, SupportDashboard, TicketInbox } from './support/SupportPages'
import { TicketDetail } from './support/TicketDetail'
import { ticketsPath } from './support/shared'
import { Queue, Review } from './Reviews'
import { Roles, Users as AdminUsers } from './Management'
import { Audit } from './Audit'
import { DetailLink, Filters, Status, text, type RecordView } from './Business'
import { Listing } from './common'
import {
  CollectionOperations,
  LoanOperations,
  PaymentOperations,
  ReconciliationOperations,
  SettlementOperations,
  TreasuryOperations,
} from './Operations'
import { FinancialOverview, SettlementBatchDetail } from './Operations'
import { RefundDetail, RefundOperations } from './RefundOperations'
import { InstallmentRegister } from './InstallmentRegister'
import { OrderAllocationsDetail, OrderDetail, OrderOperations, OrderPayableDetail } from './OrderOperations'
import './admin.css'
import { financePages } from './finance/pages'
import { ApplicationDetail, Applications } from './credit/Applications'
import { ProductDetail, Products } from './credit/Products'
import {
  RiskAssessmentDetail,
  RiskAssessments,
  RiskPolicies,
  RiskPolicyDetail,
  RiskSimulation,
} from './credit/Risk'

const Finance = lazy(() => import('./finance/Finance'))
const Facilities = lazy(() =>
  import('./credit/Capacity').then((module) => ({ default: module.Facilities })),
)
const FacilityDetail = lazy(() =>
  import('./credit/Capacity').then((module) => ({ default: module.FacilityDetail })),
)
const Reservations = lazy(() =>
  import('./credit/Capacity').then((module) => ({ default: module.Reservations })),
)
const ReservationDetail = lazy(() =>
  import('./credit/Capacity').then((module) => ({ default: module.ReservationDetail })),
)
const ExposureReport = lazy(() =>
  import('./credit/Capacity').then((module) => ({ default: module.ExposureReport })),
)
const IntegrityCheck = lazy(() =>
  import('./credit/Capacity').then((module) => ({ default: module.IntegrityCheck })),
)

const MerchantCategories = lazy(() =>
  import('./Merchants').then((module) => ({ default: module.MerchantCategories })),
)
const MerchantDetail = lazy(() =>
  import('./Merchants').then((module) => ({ default: module.MerchantDetail })),
)
const MerchantMetrics = lazy(() =>
  import('./Merchants').then((module) => ({ default: module.MerchantMetrics })),
)
const MerchantSection = lazy(() =>
  import('./Merchants').then((module) => ({ default: module.MerchantSection })),
)
const Merchants = lazy(() =>
  import('./Merchants').then((module) => ({ default: module.Merchants })),
)
const OrganizationDetail = lazy(() =>
  import('./Organizations').then((module) => ({ default: module.OrganizationDetail })),
)
const OrganizationMetrics = lazy(() =>
  import('./Organizations').then((module) => ({ default: module.OrganizationMetrics })),
)
const OrganizationSection = lazy(() =>
  import('./Organizations').then((module) => ({ default: module.OrganizationSection })),
)
const Organizations = lazy(() =>
  import('./Organizations').then((module) => ({ default: module.Organizations })),
)

const features: Item[] = Object.entries({
  عملیات: {
    icon: ShoppingCart,
    pages: {
      orders: 'سفارش‌ها',
      transactions: 'تراکنش‌ها',
      contracts: 'قراردادهای اقساطی',
      installments: 'اقساط',
      refunds: 'مرجوعی‌ها',
      collections: 'وصول مطالبات',
    },
  },
  مالی: {
    icon: ChartColumn,
    pages: {
      settlement: 'تسویه‌ها',
      treasury: 'منابع مالی',
      reconciliation: 'مغایرت‌گیری',
    },
  },
}).flatMap(([group, { icon, pages }]) =>
  Object.entries(pages).map(([path, title]) => ({ path: `/${path}`, group, icon, title })),
)
const tools = [
  { path: '/health', title: 'وضعیت سامانه', icon: Activity, permission: 'system.health.read' },
  ...(import.meta.env.DEV
    ? [
        {
          path: '/modules',
          title: 'فهرست ماژول‌ها',
          icon: Layers,
          permission: 'system.modules.read',
        },
        {
          path: '/design-system',
          title: 'سیستم طراحی',
          icon: Palette,
          permission: 'system.modules.read',
        },
      ]
    : []),
]
const operationPermissions: Record<string, string> = {
  '/orders': 'orders.read', '/transactions': 'payments.read', '/contracts': 'lending.read',
  '/installments': 'lending.read', '/collections': 'collections.read', '/refunds': 'payments.read',
  '/settlement': 'settlement.read', '/treasury': 'treasury.read', '/reconciliation': 'reconciliation.review',
}
const navigationGroups = ['مدیریت', 'مشتریان و اعتبار', 'مدیریت ارتباط با مشتری', 'پذیرندگان و سازمان‌ها', 'عملیات', 'مالی', 'پیکربندی']

function navigationGroup(item: Item) {
  if (item.group === 'مالی' || item.group === 'عملیات') return item.group
  if (item.group === 'پذیرندگان' || item.group === 'سازمان‌ها') return 'پذیرندگان و سازمان‌ها'
  if (item.path === '/crm' || item.path.startsWith('/crm/')) return 'مدیریت ارتباط با مشتری'
  if (item.group === 'اعتبار' || ['/customers', '/kyc'].includes(item.path)) return 'مشتریان و اعتبار'
  if (['/settings', '/password', '/modules', '/design-system'].includes(item.path)) return 'پیکربندی'
  return 'مدیریت'
}
const creditPages = [
  ...(import.meta.env.DEV
    ? [
        {
          path: '/products',
          title: 'محصولات اعتباری',
          permission: 'products.read',
          element: <Products />,
        },
        {
          path: '/risk/simulate',
          title: 'شبیه‌سازی ریسک',
          permission: 'risk.simulate',
          element: <RiskSimulation />,
        },
      ]
    : []),
  {
    path: '/applications',
    title: 'درخواست‌های اعتبار',
    permission: 'credit.applications.read',
    element: <Applications />,
  },
  {
    path: '/credit',
    title: 'خطوط اعتباری',
    permission: 'credit.facilities.read',
    element: <Facilities />,
  },
  {
    path: '/credit/reservations',
    title: 'رزروهای اعتبار',
    permission: 'credit.reservations.read',
    element: <Reservations />,
  },
  {
    path: '/credit/exposure',
    title: 'مواجهه اعتباری',
    permission: 'credit.exposure.read',
    element: <ExposureReport />,
  },
  {
    path: '/credit/integrity',
    title: 'کنترل یکپارچگی اعتبار',
    permission: 'credit.integrity.execute',
    element: <IntegrityCheck />,
  },
  {
    path: '/risk',
    title: 'مدیریت ریسک',
    permission: 'risk.policies.read',
    element: <RiskPolicies />,
  },
  {
    path: '/risk/assessments',
    title: 'ارزیابی‌های ریسک',
    permission: 'risk.assessments.read',
    element: <RiskAssessments />,
  },
]
const creditDetails = [
  ...(import.meta.env.DEV
    ? [
        {
          path: '/products/:id',
          title: 'نسخه‌های محصول اعتباری',
          permission: 'products.read',
          element: <ProductDetail />,
        },
      ]
    : []),
  {
    path: '/applications/:id',
    title: 'پرونده درخواست اعتبار',
    permission: 'credit.applications.read',
    element: <ApplicationDetail />,
  },
  {
    path: '/credit/:id',
    title: 'پرونده خط اعتباری',
    permission: 'credit.facilities.read',
    element: <FacilityDetail />,
  },
  {
    path: '/risk/policies/:id',
    title: 'نسخه‌های سیاست ریسک',
    permission: 'risk.policies.read',
    element: <RiskPolicyDetail />,
  },
  {
    path: '/risk/assessments/:id',
    title: 'شواهد ارزیابی ریسک',
    permission: 'risk.assessments.read',
    element: <RiskAssessmentDetail />,
  },
]
const pages = [
  ...creditPages.map((page) => ({ ...page, group: 'اعتبار', icon: Wallet })),
  ...financePages.map(([section, title, permission]) => ({
    path: section ? `/finance/${section}` : '/finance',
    title,
    permission: `finance.${permission}`,
    icon: ChartColumn,
    group: 'مالی',
    element: <Finance key={section} section={section} />,
  })),
  {
    path: '/merchants',
    title: 'پذیرندگان',
    group: 'پذیرندگان',
    icon: Store,
    permission: 'merchants.read',
    element: <Merchants />,
  },
  {
    path: '/merchant-categories',
    title: 'دسته‌بندی پذیرندگان',
    group: 'پذیرندگان',
    icon: Store,
    permission: 'merchants.categories.manage',
    element: <MerchantCategories />,
  },
  {
    path: '/branches',
    title: 'شعب',
    group: 'پذیرندگان',
    icon: Store,
    permission: 'merchants.read',
    element: <ScopedIndex owner="merchants" scope="branches" />,
  },
  {
    path: '/terminals',
    title: 'ترمینال‌ها',
    group: 'پذیرندگان',
    icon: Store,
    permission: 'merchants.read',
    element: <ScopedIndex owner="merchants" scope="terminals" />,
  },
  {
    path: '/merchant-contracts',
    title: 'قراردادهای پذیرندگان',
    group: 'پذیرندگان',
    icon: Store,
    permission: 'merchants.read',
    element: <ScopedIndex owner="merchants" scope="contracts" />,
  },
  {
    path: '/organizations',
    title: 'سازمان‌ها',
    group: 'سازمان‌ها',
    icon: Building,
    permission: 'organizations.read',
    element: <Organizations />,
  },
  {
    path: '/employees',
    title: 'کارکنان',
    group: 'سازمان‌ها',
    icon: Building,
    permission: 'organizations.read',
    element: <ScopedIndex owner="organizations" scope="employees" />,
  },
  {
    path: '/organization-contracts',
    title: 'قراردادهای سازمانی',
    group: 'سازمان‌ها',
    icon: Building,
    permission: 'organizations.read',
    element: <ScopedIndex owner="organizations" scope="contracts" />,
  },
  {
    path: '/customers',
    title: 'مشتریان',
    icon: Users,
    permission: 'customers.read',
    element: <Customers />,
  },
  {
    path: customer360Path,
    title: 'نمای ۳۶۰ مشتری',
    icon: Users,
    permission: 'crm.customers.lookup',
    requires: 'customers.read',
    element: <Customer360Lookup />,
  },
  {
    path: '/kyc',
    title: 'صف احراز هویت',
    icon: ClipboardCheck,
    permission: 'customers.kyc.read',
    element: <Queue />,
  },
  {
    path: '/users',
    title: 'کاربران',
    icon: Users,
    permission: 'identity.users.read',
    element: <AdminUsers />,
  },
  {
    path: '/roles',
    title: 'نقش‌ها و دسترسی‌ها',
    icon: Cog,
    permission: 'identity.roles.read',
    element: <Roles />,
  },
  {
    path: '/audit',
    title: 'تاریخچه رویدادها',
    icon: ScrollText,
    permission: 'audit.read',
    element: <Audit />,
  },
]
const supportPages = [
  { path: '/crm', title: 'داشبورد پشتیبانی', icon: ClipboardCheck, permission: 'crm.tickets.read', element: <SupportDashboard /> },
  { path: ticketsPath, title: 'همه درخواست‌ها', icon: ScrollText, permission: 'crm.tickets.read', element: <TicketInbox view="all" /> },
  { path: `${ticketsPath}/mine`, title: 'درخواست‌های من', icon: ScrollText, permission: 'crm.tickets.read', element: <TicketInbox view="mine" /> },
  { path: `${ticketsPath}/unassigned`, title: 'درخواست‌های بدون مسئول', icon: ScrollText, permission: 'crm.tickets.read', element: <TicketInbox view="unassigned" /> },
  { path: `${ticketsPath}/new`, title: 'ثبت درخواست', icon: ClipboardCheck, permission: 'crm.tickets.create', requires: 'crm.tickets.read', element: <CreateTicket /> },
]
const crmDetails = [{
  path: `${customer360Path}/:id`,
  title: 'پرونده ۳۶۰ مشتری',
  permission: 'crm.customers.read',
  requires: 'customers.read',
  element: <Customer360Profile />,
}, { path: `${ticketsPath}/:id`, title: 'جزئیات درخواست', permission: 'crm.tickets.read', element: <TicketDetail /> }]
const denied = <Alert tone="danger">اجازه دسترسی به این بخش را ندارید.</Alert>
const diagnostics = import.meta.env.DEV
  ? (() => {
      const Modules = lazy(() => import('./Modules')),
        Showcase = lazy(() => import('./Showcase'))
      return (
        <>
          <Route path="/modules" element={<Modules />} />
          <Route path="/design-system" element={<Showcase />} />
        </>
      )
    })()
  : null
function Detail({ kyc = false }: { kyc?: boolean }) {
  const { id } = useParams()
  if (!id || !/^[\da-f-]{36}$/i.test(id)) return <Alert>شناسه معتبر نیست.</Alert>
  return kyc ? <Review key={id} id={id} /> : <CustomerDetail key={id} id={id} />
}
function RelatedDetail({ owner }: { owner: 'merchants' | 'organizations' }) {
  const { id } = useParams()
  if (!id || !/^[\da-f-]{36}$/i.test(id)) return <Alert>شناسه معتبر نیست.</Alert>
  return owner === 'merchants' ? (
    <MerchantDetail key={id} id={id} />
  ) : (
    <OrganizationDetail key={id} id={id} />
  )
}
function ScopedIndex({
  owner,
  scope,
}:
  | { owner: 'merchants'; scope: 'branches' | 'terminals' | 'contracts' }
  | { owner: 'organizations'; scope: 'employees' | 'contracts' }) {
  const { id } = useParams()
  if (id && /^[\da-f-]{36}$/i.test(id))
    return owner === 'merchants' ? (
      <MerchantSection key={id} id={id} section={scope} />
    ) : (
      <OrganizationSection key={id} id={id} section={scope} />
    )
  const title = owner === 'merchants' ? 'پذیرنده را انتخاب کنید' : 'سازمان را انتخاب کنید'
  const path =
    scope === 'contracts'
      ? owner === 'merchants'
        ? 'merchant-contracts'
        : 'organization-contracts'
      : scope
  return (
    <Listing<RecordView>
      path={`/api/v1/admin/${owner}`}
      caption={title}
      search={title}
      filters={<Filters statuses={['Draft', 'PendingReview', 'Active', 'Suspended', 'Rejected']} />}
      headers={['نام', 'وضعیت', 'عملیات']}
      row={(item) => [
        text(item.displayName),
        <Status value={item.status} />,
        <DetailLink id={item.id} path={path} />,
      ]}
    />
  )
}
function Backoffice({ actions }: { actions: ReactNode }) {
  const { can, username } = useStaff()
  const workspacePages = [...pages, ...supportPages]
  const { pathname } = useLocation()
  const canAccess = (page: { permission: string; requires?: string }) =>
    can(page.permission) && (!page.requires || can(page.requires))
  const allowed = workspacePages.filter(canAccess)
  const links = [...allowed, ...tools.filter((p) => can(p.permission))]
  const grouped = [
    { path: '/', title: 'داشبورد', icon: LayoutDashboard },
    ...links,
    { path: '/password', title: 'تغییر رمز عبور', icon: KeyRound },
    ...features.filter(item => {
      const permission = operationPermissions[item.path]
      return permission !== undefined && can(permission)
    }),
  ].map((item) => ({ ...item, group: navigationGroup(item) }))
  const items = navigationGroups.flatMap(group => grouped.filter(item => item.group === group))
  const detailTitle = workspacePages.some((page) => matchPath(page.path, pathname))
    ? undefined
    : [...creditDetails, ...crmDetails].find((page) => matchPath(page.path, pathname))?.title
  const title =
    detailTitle ??
    (matchPath(customer360Path, pathname) ? 'نمای ۳۶۰ مشتری' : undefined) ??
    (/^\/finance\/journals\/(?!new$)/.test(pathname)
      ? 'بررسی سند حسابداری'
      : pathname.startsWith('/customers/')
        ? 'پرونده مشتری'
        : pathname.startsWith('/kyc/')
          ? 'بررسی درخواست احراز هویت'
          : pathname.startsWith('/merchants/')
            ? 'پرونده پذیرنده'
            : pathname.startsWith('/organizations/')
              ? 'پرونده سازمان'
              : undefined)
  return (
    <Portal variant="admin" title="مدیریت سامانه" items={items} actions={actions} pageTitle={title}>
      <Suspense fallback={<Spinner />}>
        <Routes>
          <Route
            path="/"
            element={
              <>
                <p>
                  خوش آمدید، <bdi>{username}</bdi>
                </p>
                {can('customers.read') && <Metrics />}
                {can('merchants.read') && <MerchantMetrics />}
                {can('organizations.read') && <OrganizationMetrics />}
                {can('reconciliation.review') && <FinancialOverview />}
                <Shortcuts items={links} />
              </>
            }
          />
          <Route path="/health" element={can('system.health.read') ? <Health /> : denied} />
          {can('system.modules.read') && diagnostics}
          {[...workspacePages, ...creditDetails, ...crmDetails].map((page) => (
            <Route
              key={page.path}
              path={page.path}
              element={canAccess(page) ? page.element : denied}
            />
          ))}
          <Route
            path="/finance/journals/:id"
            element={can('finance.journals.read') ? <Finance section="detail" /> : denied}
          />
          <Route path="/customers/:id" element={can('customers.read') ? <Detail /> : denied} />
          <Route path="/kyc/:id" element={can('customers.kyc.read') ? <Detail kyc /> : denied} />
          <Route
            path="/merchants/:id"
            element={can('merchants.read') ? <RelatedDetail owner="merchants" /> : denied}
          />
          <Route
            path="/organizations/:id"
            element={can('organizations.read') ? <RelatedDetail owner="organizations" /> : denied}
          />
          <Route
            path="/branches/:id"
            element={
              can('merchants.read') ? <ScopedIndex owner="merchants" scope="branches" /> : denied
            }
          />
          <Route
            path="/terminals/:id"
            element={
              can('merchants.read') ? <ScopedIndex owner="merchants" scope="terminals" /> : denied
            }
          />
          <Route
            path="/merchant-contracts/:id"
            element={
              can('merchants.read') ? <ScopedIndex owner="merchants" scope="contracts" /> : denied
            }
          />
          <Route
            path="/employees/:id"
            element={
              can('organizations.read') ? (
                <ScopedIndex owner="organizations" scope="employees" />
              ) : (
                denied
              )
            }
          />
          <Route
            path="/organization-contracts/:id"
            element={
              can('organizations.read') ? (
                <ScopedIndex owner="organizations" scope="contracts" />
              ) : (
                denied
              )
            }
          />
          <Route
            path="/settlement"
            element={can('settlement.read') ? <SettlementOperations /> : denied}
          />
          <Route
            path="/treasury"
            element={can('treasury.read') ? <TreasuryOperations /> : denied}
          />
          <Route
            path="/reconciliation"
            element={can('reconciliation.review') ? <ReconciliationOperations /> : denied}
          />
          <Route
            path="/transactions"
            element={can('payments.read') ? <PaymentOperations /> : denied}
          />
          <Route path="/transactions/:id" element={can('payments.read') ? <PaymentOperations /> : denied} />
          <Route path="/orders" element={can('orders.read') ? <OrderOperations /> : denied} />
          <Route path="/orders/:id" element={can('orders.read') ? <OrderDetail /> : denied} />
          <Route path="/credit/reservations/:id" element={can('credit.reservations.read') ? <ReservationDetail /> : denied} />
          <Route path="/settlement/payables/:orderId" element={can('settlement.read') ? <OrderPayableDetail /> : denied} />
          <Route path="/settlement/batches/:id" element={can('settlement.read') ? <SettlementBatchDetail /> : denied} />
          <Route path="/treasury/allocations/:orderId" element={can('treasury.read') ? <OrderAllocationsDetail /> : denied} />
          <Route path="/contracts" element={can('lending.read') ? <LoanOperations /> : denied} />
          <Route path="/contracts/:id" element={can('lending.read') ? <LoanOperations /> : denied} />
          <Route path="/installments" element={can('lending.read') ? <InstallmentRegister /> : denied} />
          <Route path="/refunds" element={can('payments.read') ? <RefundOperations /> : denied} />
          <Route path="/refunds/:id" element={can('payments.read') ? <RefundDetail /> : denied} />
          <Route
            path="/collections"
            element={can('collections.read') ? <CollectionOperations /> : denied}
          />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </Suspense>
    </Portal>
  )
}
mount(<Auth>{(actions) => <Backoffice actions={actions} />}</Auth>)
