import { formatToman } from '@ry/localization'

export function toman(amountRial: string) {
  return formatToman({ amountRial, currency: 'IRR' })
}
