import { expect, type Page } from '@playwright/test'
import { account, adminLogin, mobileNumber } from './browser'
import { admin, endpoint, get } from './onboarding'
import {
  adminPost,
  create,
  date,
  evidence,
  fillForm,
  identifier,
  merchant,
  merchantLogin,
  mutation,
  stamp,
  syntheticImage,
  tab,
  transition,
  type Account,
  type Entity,
} from './phase-three'

export const merchantApi = '/admin/merchants'
export const developmentReason = 'آزمایش گردش کار پذیرنده'
export const merchantDocuments = [
  'RegistrationDocument',
  'RepresentativeIdentityDocument',
  'MerchantAgreement',
]
export type Merchant = Entity & { merchantNumber: string; displayName: string }

export function merchantProfile(businessCategoryId: string) {
  const name = `فروشگاه آزمایشی ${stamp()}`
  return {
    legalName: name,
    displayName: name,
    merchantType: 'LegalEntity',
    businessChannel: 'Hybrid',
    nationalIdentifier: identifier(),
    registrationNumber: stamp().replace(/[a-f]/g, '1'),
    businessCategoryId,
    representativeName: 'نماینده آزمایشی',
    representativeMobile: mobileNumber(),
    province: 'تهران',
    city: 'تهران',
    address: 'نشانی ساختگی برای آزمون',
  }
}

export async function category(office: Page) {
  return adminPost<Entity>(office, '/admin/merchant-categories', {
    code: `TEST-${stamp()}`,
    name: 'فروشگاه آزمایشی',
    active: true,
    sortOrder: 0,
  })
}

export function branchData(isMainBranch: boolean) {
  return {
    branchCode: stamp(),
    branchName: `شعبه آزمایشی ${stamp()}`,
    branchType: 'Physical',
    province: 'تهران',
    city: 'تهران',
    address: 'نشانی ساختگی',
    isMainBranch,
  }
}

function accountData() {
  const body = `00000000${identifier().slice(0, 10)}0000`
  // Iran's IBAN check digits over a synthetic 22-digit BBAN, not a bank fixture.
  const check = (98n - (BigInt(`${body}182700`) % 97n)).toString().padStart(2, '0')
  return {
    accountHolderName: 'دارنده آزمایشی',
    bankName: 'بانک آزمایشی',
    iban: `IR${check}${body}`,
    isPrimary: true,
  }
}

export async function provision(
  office: Page,
  base: string,
  user: Account,
  role = 'MerchantOwner',
  branchId?: string,
) {
  return adminPost<Entity>(office, `${base}/users`, {
    ...user,
    displayName: 'کاربر آزمایشی',
    role,
    branchId,
  })
}

// The original responsive smoke tests only need a scoped session, not an operational terminal.
let smokeAccount: Account | undefined
export async function openMerchantSmoke(page: Page, authenticatedOffice?: Page) {
  if (!smokeAccount) {
    const office = authenticatedOffice ?? (await page.context().newPage())
    try {
      if (!authenticatedOffice) await adminLogin(office)
      const businessCategory = await category(office)
      const profile = await adminPost<Merchant>(
        office,
        merchantApi,
        merchantProfile(businessCategory.id),
      )
      const user = account()
      await provision(office, `${merchantApi}/${profile.id}`, user)
      await merchantLogin(page, user, true)
      smokeAccount = user
    } finally {
      if (!authenticatedOffice) await office.close()
    }
  } else {
    await merchantLogin(page, smokeAccount)
  }
}

export async function onboardMerchant(
  office: Page,
  screenshots = false,
  immediateSettlement = false,
) {
  const businessCategory = await category(office)
  await office.goto(`${admin}/merchants`)
  const values = merchantProfile(businessCategory.id)
  const created = await create<Merchant>(office, 'merchant-create', merchantApi, values)
  const base = `${merchantApi}/${created.id}`
  await office.goto(`${admin}/merchants/${created.id}`)
  await expect(office.getByText(created.displayName, { exact: true }).first()).toBeVisible()
  await tab(office, 'اطلاعات کسب‌وکار')
  const editable = Object.fromEntries(
    Object.entries(values).filter(
      ([name]) =>
        ![
          'nationalIdentifier',
          'registrationNumber',
          'economicCode',
          'representativeMobile',
        ].includes(name),
    ),
  )
  const completed = await create<Merchant>(
    office,
    'merchant-edit',
    base,
    {
      ...editable,
      email: 'merchant@example.invalid',
      website: 'https://merchant.example.invalid',
      reason: developmentReason,
    },
    { method: 'PUT' },
  )
  expect(completed).toMatchObject({ id: created.id, email: 'merchant@example.invalid' })
  if (screenshots) await evidence(office, 'backoffice-merchant-detail')

  await tab(office, 'شعب')
  const branch = await create<Entity>(
    office,
    'merchant-branch-create',
    `${base}/branches`,
    branchData(true),
  )
  await transition<Entity>(
    office,
    office.getByTestId('merchant-branch-activate'),
    `${base}/branches/${branch.id}/activate`,
  )
  if (screenshots) await evidence(office, 'backoffice-branches')

  await tab(office, 'ترمینال‌ها')
  const terminal = await create<Entity>(office, 'merchant-terminal-create', `${base}/terminals`, {
    branchId: branch.id,
    terminalName: `درگاه آزمایشی ${stamp()}`,
    terminalType: 'OnlineGateway',
    allowedOrigins: 'https://test.example.invalid',
  })
  if (screenshots) await evidence(office, 'backoffice-terminals')

  await tab(office, 'مدارک')
  const documentIds: string[] = []
  for (const kind of merchantDocuments) {
    await office.getByTestId('merchant-document-create').click()
    const form = office.locator('form:has([name=documentType])')
    await fillForm(form, { documentType: kind })
    await form.locator('input[type=file]').setInputFiles(await syntheticImage(office, kind))
    const document = await mutation<Entity>(office, `${base}/documents`, () =>
      form.locator('button[type=submit]').click(),
    )
    documentIds.push(document.id)
    await transition<Entity>(
      office,
      office.getByTestId('merchant-document-approve'),
      `${base}/documents/${document.id}/approve`,
    )
  }
  const documentPath = `${base}/documents/${documentIds[2]}`

  await tab(office, 'حساب‌های بانکی')
  const bank = await create<Entity>(
    office,
    'merchant-bank-account-create',
    `${base}/bank-accounts`,
    accountData(),
  )
  await transition<Entity>(
    office,
    office.getByTestId('merchant-bank-account-approve'),
    `${base}/bank-accounts/${bank.id}/approve`,
  )

  await tab(office, 'نمای کلی')
  for (const action of ['submit', 'verify']) {
    await transition<Entity>(office, office.getByTestId(`merchant-${action}`), `${base}/${action}`)
  }

  await tab(office, 'قراردادها')
  const commission = immediateSettlement
    ? { percentageBasisPoints: '500', fixedAmountRial: '0' }
    : { percentageBasisPoints: '250', fixedAmountRial: '1000' }
  const contract = await create<Entity>(office, 'merchant-contract-create', `${base}/contracts`, {
    effectiveFrom: date(-1),
    effectiveTo: date(90),
    signedDocumentId: documentIds[2]!,
    ...commission,
    settlementFrequency: immediateSettlement ? 'Daily' : 'CustomDelay',
    ...(immediateSettlement ? {} : { settlementDelayDays: '1' }),
    minimumSettlementAmountRial: '500000',
    settlementAccountId: bank.id,
  })
  const contractPath = `${base}/contracts/${contract.id}`
  for (const action of ['submit', 'approve', 'activate']) {
    await transition<Entity>(
      office,
      office.getByTestId(`merchant-contract-${action}`),
      `${contractPath}/${action}`,
    )
  }
  if (screenshots) {
    await office.getByRole('button', { name: 'جزئیات قرارداد', exact: true }).click()
    await expect(office.getByRole('dialog')).toBeVisible()
    await evidence(office, 'backoffice-merchant-contract')
    await office.keyboard.press('Escape')
  }
  const preview = await create<{
    commissionRial: string
    merchantNetRial: string
    currency: string
  }>(
    office,
    'merchant-fee-preview',
    `${merchantApi}/commission-preview`,
    { amountRial: '100000', ...commission },
    { keepOpen: true },
  )
  expect(preview).toMatchObject({
    commissionRial: immediateSettlement ? '5000' : '3500',
    merchantNetRial: immediateSettlement ? '95000' : '96500',
    currency: 'IRR',
  })
  await expect(office.getByTestId('merchant-fee-result')).toBeVisible()
  if (screenshots) await evidence(office, 'backoffice-commission-preview')
  await office.goto(`${admin}/merchants/${created.id}`)

  const profile = await transition<Merchant>(
    office,
    office.getByTestId('merchant-activate'),
    `${base}/activate`,
  )
  expect(profile.status).toBe('Active')
  await tab(office, 'ترمینال‌ها')
  await transition<Entity>(
    office,
    office.getByTestId('merchant-terminal-activate'),
    `${base}/terminals/${terminal.id}/activate`,
  )
  await tab(office, 'کاربران')
  const owner = account()
  await create<Entity>(office, 'merchant-user-create', `${base}/users`, {
    ...owner,
    displayName: 'مالک آزمایشی',
    role: 'MerchantOwner',
  })
  return { profile, owner, base, branch, terminal, documentPath }
}

export async function assertMerchant(page: Page, record: Merchant) {
  await expect(page.getByText(record.displayName).first()).toBeVisible()
  const current = await (await get(page, `/merchant/me?merchantId=${record.id}`)).json()
  expect(current).toMatchObject({
    id: record.id,
    merchantNumber: record.merchantNumber,
    status: 'Active',
  })
}

export async function merchantContactChange(
  page: Page,
  merchantId: string,
  data: unknown,
  status: number,
) {
  const { token } = await (await get(page, '/auth/merchant/csrf')).json()
  const response = await page.request.put(endpoint(`/merchant/me?merchantId=${merchantId}`), {
    headers: { Origin: new URL(merchant).origin, 'X-CSRF-TOKEN': token },
    data,
  })
  expect(response.status(), 'Merchant profile contact update status').toBe(status)
}
