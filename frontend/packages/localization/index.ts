import { parseRial, type Money } from '@ry/utilities'
export type { Money }
export const latinDigits = (s: string) =>
  s.replace(/[۰-۹٠-٩]/g, (d) => String(d.charCodeAt(0) & 15))
export const persianDigits = (s: string) =>
  latinDigits(s).replace(/\d/g, (d) => String.fromCharCode(1776 + Number(d)))
export const normalizePersian = (s: string) =>
  persianDigits(s.normalize('NFC').replace(/[يى]/g, 'ی').replace(/ك/g, 'ک'))
export function normalizeMobile(value: string) {
  const phone = latinDigits(value)
    .replace(/[\s()-]/g, '')
    .replace(/^(?:0|0098|98)(?=9\d{9}$)/, '+98')
  if (!/^\+989\d{9}$/.test(phone)) throw new TypeError('Invalid Iranian mobile')
  return phone
}
export const isolate = (value: string) => `\u2068${value}\u2069`
export const thousands = (n: bigint) => n.toLocaleString('fa-IR')
export function formatToman(value: Money) {
  const rial = parseRial(value),
    amount = rial < 0n ? -rial : rial
  const fraction = amount % 10n
  return `${rial < 0n ? '−' : ''}${thousands(amount / 10n)}${fraction ? '٫' + persianDigits(String(fraction)) : ''} تومان`
}
const formatter = new Intl.DateTimeFormat('fa-IR-u-ca-persian', {
  timeZone: 'Asia/Tehran',
  year: 'numeric',
  month: 'long',
  day: 'numeric',
})
export const jalali = (timestamp: Date) => formatter.format(timestamp)
