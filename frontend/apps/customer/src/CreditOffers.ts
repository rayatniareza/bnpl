import { me } from './api'

export const creditOffersPath = `${me}/credit/products`

export type Offer = {
  productId: string; productVersionId: string; displayName: string; description?: string;
  installmentCount: number; initialPaymentBasisPoints: number;
  minimumCreditLimitRial: string; maximumCreditLimitRial: string;
  maximumEligibleAmountRial?: string | null;
  applicationType: 'Individual' | 'Corporate'; eligible: boolean; reasonCodes: string[];
  organizationId?: string; organizationName?: string; employeeMembershipId?: string; organizationProgramId?: string;
}

export function offerKey(offer: Offer) {
  return offer.applicationType === 'Corporate'
    ? [offer.productVersionId, offer.organizationId, offer.employeeMembershipId, offer.organizationProgramId].join('~')
    : offer.productVersionId
}

export function offerHref(offer: Offer) {
  return `/credit/products/${encodeURIComponent(offerKey(offer))}`
}
