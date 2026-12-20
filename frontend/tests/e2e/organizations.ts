import { expect, type Page } from '@playwright/test'
import { button, customerLogin, mobileNumber } from './browser'
import {
  admin,
  assign,
  completeProfile,
  confirm,
  customer,
  documents,
  find,
  get,
  me,
  nationalId,
  profile,
  review,
  sides,
} from './onboarding'
import {
  adminPost,
  create,
  date,
  evidence,
  identifier,
  mutation,
  stamp,
  tab,
  transition,
  type Entity,
} from './phase-three'

export const organizationsApi = '/admin/organizations'
export const employeesTab = 'کارکنان'
export type Employee = {
  id: string
  version: number
  customerId: string | null
  organizationId: string
  employeeNumber: string
  membershipStatus: string
  linkingStatus: string
}
type Organization = Entity & { displayName: string; organizationNumber: string }
type Program = Entity & { programCode: string }
type OrganizationFixture = Awaited<ReturnType<typeof onboardOrganization>>

export async function onboardOrganization(office: Page, screenshots = false, byApi = false) {
  const name = `سازمان آزمایشی ${stamp()}`
  const setup = async <T>(
    id: string,
    url: string,
    values: Record<string, string>,
    data: object = values,
  ) => (byApi ? adminPost<T>(office, url, data) : create<T>(office, id, url, values))
  if (!byApi) await office.goto(`${admin}/organizations`)
  const organization = await setup<Organization>('organization-create', organizationsApi, {
    legalName: name,
    displayName: name,
    nationalIdentifier: identifier(),
    representativeName: 'نماینده آزمایشی',
    representativeMobile: mobileNumber(),
    province: 'تهران',
    city: 'تهران',
    address: 'نشانی ساختگی',
  })
  const base = `${organizationsApi}/${organization.id}`
  const detail = `${admin}/organizations/${organization.id}`
  const move = async (control: string, path: string, version: number) =>
    byApi
      ? adminPost<Entity & { concurrencyVersion?: number }>(office, path, { version })
      : transition<Entity & { concurrencyVersion?: number }>(
          office,
          office.getByTestId(control),
          path,
        )
  if (!byApi) {
    await office.goto(detail)
  }
  const submitted = await move('organization-submit', `${base}/submit`, organization.version)
  if (!byApi) await tab(office, 'قراردادها')
  const terms = {
    effectiveFrom: date(-1),
    effectiveTo: date(90),
    maximumEmployees: '20',
    aggregateExposureCeilingRial: '100000000',
    defaultEmployeeCeilingRial: '5000000',
    guaranteeType: 'OrganizationGuarantee',
    repaymentResponsibility: 'Employee',
    fundingResponsibility: 'Platform',
  }
  const contract = await setup<Entity & { concurrencyVersion: number }>(
    'organization-contract-create',
    `${base}/contracts`,
    terms,
    { ...terms, maximumEmployees: 20 },
  )
  const contractPath = `${base}/contracts/${contract.id}`
  const approved = await move(
    'organization-contract-approve',
    `${contractPath}/approve`,
    contract.concurrencyVersion,
  )
  await move(
    'organization-contract-activate',
    `${contractPath}/activate`,
    approved.concurrencyVersion!,
  )
  if (!byApi) await office.goto(detail)
  const active = await move('organization-activate', `${base}/activate`, submitted.version)
  expect(active.status).toBe('Active')
  if (screenshots) await evidence(office, 'backoffice-organization-detail')

  if (!byApi) await tab(office, 'طرح‌های اعتباری')
  const program = await setup<Program>('organization-plan-create', `${base}/programs`, {
    organizationContractId: contract.id,
    programCode: `P${stamp()}`,
    programName: 'طرح آزمایشی کارکنان',
    defaultEmployeeCeilingRial: '5000000',
    maximumEmployeeCeilingRial: '7000000',
    aggregateProgramCeilingRial: '50000000',
    effectiveFrom: date(0),
    effectiveTo: date(80),
  })
  const activeProgram = await move(
    'organization-plan-activate',
    `${base}/programs/${program.id}/activate`,
    program.version,
  )
  expect(activeProgram.status).toBe('Active')
  return { organization, detail, program, base }
}

export const employeeIdentity = () => ({ mobile: mobileNumber(), nationalId: nationalId() })
type EmployeeIdentity = ReturnType<typeof employeeIdentity>

export async function addEmployee(
  office: Page,
  org: OrganizationFixture,
  identity: EmployeeIdentity,
) {
  await office.goto(org.detail)
  await tab(office, employeesTab)
  const employee = await create<Employee>(
    office,
    'organization-employee-create',
    `${org.base}/employees`,
    {
      ...identity,
      employeeNumber: `00${stamp().toUpperCase()}`,
      firstName: 'نگار',
      lastName: 'آزمایشی',
      department: 'آزمون',
      position: 'کارشناس',
      programId: org.program.id,
      employmentStartDate: date(-1),
      configuredCeilingRial: '4000000',
    },
  )
  await expect(office.getByText(employee.employeeNumber, { exact: true })).toBeVisible()
  return employee
}

export async function approveCustomer(page: Page, office: Page, identity: EmployeeIdentity) {
  await customerLogin(page, identity.mobile)
  const user = await profile(page)
  expect(await (await get(page, `${me}/organization-invitations`)).json()).toEqual([])
  await completeProfile(page, false, identity.nationalId)
  const kyc = await documents(page)
  await find(office, user, kyc.id)
  await assign(office)
  for (const side of sides) await review(office, side)
  await button(office, 'تأیید درخواست').click()
  await confirm(office, `/${kyc.id}/approve`)
  await page.reload()
  await expect(page.getByTestId('kyc-status')).toHaveAttribute('data-status', 'Approved')
  const verified = await profile(page)
  expect(verified.id).toBe(user.id)
  return verified
}

export async function confirmMembership(page: Page, org: OrganizationFixture, employee: Employee) {
  await page.goto(`${customer}/profile`)
  await page.getByTestId('customer-organizations').click()
  const invitation = page.getByRole('region', { name: 'دعوت‌نامه‌ها' })
  await invitation.getByTestId(`organization-membership-${employee.id}`).click()
  await expect(page.getByRole('heading', { name: org.organization.displayName })).toBeVisible()
  await page.getByTestId('organization-confirm').click()
  const result = await mutation<Employee>(
    page,
    `${me}/organization-invitations/${employee.id}/confirm`,
    () => page.getByTestId('organization-submit').click(),
  )
  expect(result).toMatchObject({
    organizationId: org.organization.id,
    linkingStatus: 'Linked',
    membershipStatus: 'Active',
  })
  await expect(page).toHaveURL(`${customer}/organizations`)
  await expect(
    page
      .getByRole('region', { name: 'عضویت‌ها' })
      .getByTestId(`organization-membership-${employee.id}`),
  ).toBeVisible()
  const memberships: Employee[] = await (await get(page, `${me}/organizations`)).json()
  expect(memberships).toEqual([
    expect.objectContaining({ id: employee.id, linkingStatus: 'Linked' }),
  ])
  expect(memberships[0]).not.toHaveProperty('configuredCeilingRial')
}
