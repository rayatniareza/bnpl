export type Responses = Record<string, unknown>

export const instant = '2026-12-27T06:00:00Z'
export const id = (suffix: number) => `00000000-0000-4000-8000-${String(suffix).padStart(12, '0')}`
const identity = { id: id(1), sessionId: id(2), expiresAt: '2026-12-27T07:00:00Z' }
const authenticated = { authenticated: true }
const healthy = { status: 'Healthy' }
export const me = '/api/v1/customers/me'
const store = 'فروشگاه آزمایشی سرو'
const purchase = { id: id(10), number: 'RY-1405-00042', merchantName: store, grossRial: '96000000',
  status: 'Confirmed', confirmedAtUtc: instant }

const creditSummary = {
  creditLimitRial: '650000000', spendableRial: '522000000',
  utilizedAmountRial: '112000000', reservedAmountRial: '16000000',
}
const customerSession: Responses = {
  '/health/live': healthy,
  '/api/v1/system/info': { ...healthy, product: 'رای', version: 'visual-fixture', environment: 'Synthetic', serverTimeUtc: instant },
  '/api/v1/auth/customer/status': authenticated,
  '/api/v1/auth/customer/me': identity,
}

export function customerDetails(approved: boolean) {
  return {
      customerNumber: 'RY-C-000042', mobile: '09000000001', firstName: 'آوا', lastName: 'آزمایشی',
      nationalId: null, birthDate: null, email: null, province: null, city: null, address: null,
      postalCode: null, version: 1, status: approved ? 'Active' : 'PendingOnboarding',
      kycStatus: approved ? 'Approved' : 'NotStarted',
      onboarding: approved ? { percentage: 100, nextAction: 'Completed', missingFields: [] }
        : { percentage: 40, nextAction: 'StartKyc', missingFields: [] },
  }
}

export function customer(approved: boolean): Responses {
  return {
    ...customerSession,
    [me]: customerDetails(approved),
  }
}

export const approvedHome: Responses = {
  ...customer(true),
  get [`${me}/credit/products`]() { return creditOffers() },
  [`${me}/credit/applications?page=1&pageSize=20`]: { items: [], total: 0, pageSize: 20 },
  get [`${me}/credit/facilities?page=1&pageSize=20`]() { return creditFacilities[`${me}/credit/facilities?page=1&pageSize=20`] },
  [`${me}/credit/summary`]: creditSummary,
  [`${me}/loans`]: [{
    id: id(11), outstandingRial: '72000000', installments: [
      { id: id(12), dueDate: '2027-01-15', remainingRial: '24000000', daysPastDue: 0, checkout: false },
    ],
  }],
  [`${me}/purchases?page=1`]: { items: [purchase] },
  [`${me}/notifications`]: [{
    id: id(13), kind: 'PurchaseConfirmed', reference: purchase.id, createdAtUtc: instant, readAtUtc: null,
  }],
  [`${me}/merchant-directory?page=1`]: {
    items: [{ id: id(14), displayName: store }, { id: id(15), displayName: 'خانه و زندگی سپید' }],
    hasNext: false,
  },
}

export const personalFacilityId = id(20)
export const corporateFacilityId = id(21)
export const creditFacilities: Responses = {
  ...customer(true),
  [`${me}/credit/facilities?page=1&pageSize=20`]: {
    items: [
      {
        id: personalFacilityId, facilityType: 'Individual', status: 'Active', expiresAtUtc: '2027-06-30T00:00:00Z',
        creditLimitRial: '400000000', spendableRial: '300000000', utilizedAmountRial: '84000000',
        reservedAmountRial: '16000000', blockedAmountRial: '0',
      },
      {
        id: corporateFacilityId, facilityType: 'Corporate', status: 'Active', expiresAtUtc: null,
        creditLimitRial: '250000000', spendableRial: '222000000', utilizedAmountRial: '28000000',
        reservedAmountRial: '0', blockedAmountRial: '0',
      },
    ],
    total: 2, pageSize: 20,
  },
}

export const selectedPlanId = id(30)
export const eligibleAmount = '275000000'
export const draftId = id(36)
const personalOffer = {
  productId: id(31), productVersionId: selectedPlanId, displayName: 'طرح خرید چهار قسطه',
  description: 'خرید روزمره با پرداخت بخشی از مبلغ در زمان خرید و ادامه در سه قسط ماهانه.',
  applicationType: 'Individual', eligible: true, reasonCodes: [], installmentCount: 4,
  initialPaymentBasisPoints: 2500, minimumCreditLimitRial: '50000000', maximumCreditLimitRial: '400000000',
  maximumEligibleAmountRial: eligibleAmount,
}
export const creditApplication: Responses = {
  ...creditFacilities,
  [`${me}/credit/products`]: creditOffers(),
  [`${me}/credit/applications/${draftId}`]: {
    id: draftId, applicationNumber: 'RY-CR-000036', applicationType: 'Individual', status: 'Draft',
    submittedAtUtc: null, requestedAmountRial: eligibleAmount, approvedAmountRial: null,
    customerVisibleMessage: null, version: 1, productId: personalOffer.productId, productVersionId: selectedPlanId,
  },
  [`${me}/credit/applications/${draftId}/offer`]: personalOffer,
}

export function creditOffers() {
  return [personalOffer, {
    ...personalOffer, productId: id(32), productVersionId: id(33), displayName: 'طرح خرید شش قسطه',
    description: 'سقف بالاتر برای خریدهای برنامه‌ریزی‌شده با شش قسط.',
    installmentCount: 6, initialPaymentBasisPoints: 2000, maximumCreditLimitRial: '600000000', maximumEligibleAmountRial: '450000000',
  }, {
    ...personalOffer, productId: id(34), productVersionId: id(35), displayName: 'طرح آزمایشی غیرفعال',
    eligible: false, reasonCodes: ['CUSTOMER_SEGMENT_INELIGIBLE'], maximumEligibleAmountRial: null,
  }]
}

export const backoffice: Responses = {
  '/health/live': healthy,
  '/api/v1/auth/admin/status': authenticated,
  '/api/v1/auth/admin/me': {
    ...identity, username: 'visual.operator', mustChangePassword: false, roles: ['Operator'],
    permissions: [
      'customers.read', 'customers.kyc.read', 'credit.applications.read', 'credit.facilities.read',
      'orders.read', 'payments.read', 'settlement.read', 'finance.journals.read',
    ],
  },
  '/api/v1/admin/customers/metrics': {
    totalCustomers: 342, registeredToday: 18, pendingKyc: 24, approvedKyc: 286, suspendedCustomers: 2,
  },
}

export const backofficeLogin: Responses = {
  '/health/live': healthy,
  '/api/v1/auth/admin/status': { authenticated: false },
}

const merchantId = id(14)
const merchantNumber = 'RY-M-000014'
export const merchant: Responses = {
  '/health/live': healthy,
  '/api/v1/auth/merchant/status': authenticated,
  '/api/v1/auth/merchant/me': { ...identity, username: 'visual.representative', mustChangePassword: false },
  '/api/v1/merchant/memberships': [{
    merchantId, merchantNumber, displayName: store, role: 'MerchantManager', branchId: null,
    status: 'Active', merchantStatus: 'Active', permissions: ['merchant.profile.read', 'merchant.branches.read'],
  }],
  [`/api/v1/merchant/me?merchantId=${merchantId}`]: { status: 'Active', verificationStatus: 'Approved' },
  [`/api/v1/merchant/branches?merchantId=${merchantId}`]: [{ id: id(16) }, { id: id(17) }],
  [`/api/v1/merchant/orders/overview?days=30&merchantId=${merchantId}`]: {
    from: '2026-11-28', through: '2026-12-27', confirmedCount: 12, pendingCount: 3,
    grossRial: '980000000', originalCommissionRial: '39200000', originalNetRial: '940800000',
    recent: [{ ...purchase, reference: 'VISUAL-42' }],
  },
}

export const checkoutToken = 'A1'.repeat(32)
export const checkoutPath = `${me}/checkout`
export const checkoutCsrf = 'visual-checkout-inspection'
export const gateway: Responses = {
  '/api/v1/auth/customer/status': authenticated,
  '/api/v1/auth/customer/csrf': { token: checkoutCsrf },
}
export const checkoutView = {
  ...purchase, status: 'AwaitingCustomer', initialRial: null, principalRial: null,
  options: [{
    facilityId: personalFacilityId, productVersionId: selectedPlanId,
    productName: 'طرح خرید چهار قسطه', availableRial: '300000000', initialRial: '24000000',
    principalRial: '72000000', futureRial: ['24000000', '24000000', '24000000'],
    dueDates: ['2027-01-15', '2027-02-15', '2027-03-15'],
  }],
}
