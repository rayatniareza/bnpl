import { formatToman, latinDigits } from '@ry/localization'

export function requestedRial(value: string) {
  const text = latinDigits(value.trim()).replaceAll('٬', ',')
  if (!/^(?:\d{1,19}|\d{1,3}(?:,\d{3}){1,6})$/.test(text)) return null
  const amount = BigInt(text.replaceAll(',', ''))
  return amount > 0n && amount <= 9223372036854775807n ? amount.toString() : null
}

export function toman(amountRial: string) {
  return formatToman({ amountRial, currency: 'IRR' })
}
