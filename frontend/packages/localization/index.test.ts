import { expect, it } from 'vitest'
import {
  formatToman,
  jalali,
  latinDigits,
  normalizeMobile,
  normalizePersian,
  persianDigits,
} from './index'
const toman = (amountRial: string) => formatToman({ amountRial, currency: 'IRR' })
it('retains decimal precision and signs', () => {
  expect(toman('40000000')).toBe('۴٬۰۰۰٬۰۰۰ تومان')
  expect(toman('-1')).toBe('−۰٫۱ تومان')
})
it('formats Int64 beyond Number precision without rounding', () => {
  expect(toman('9223372036854775807')).toBe('۹۲۲٬۳۳۷٬۲۰۳٬۶۸۵٬۴۷۷٬۵۸۰٫۷ تومان')
  expect(() => toman('9223372036854775808')).toThrow()
  expect(() => toman('1.5')).toThrow()
})
it('normalizes Arabic and Persian characters and numbers', () => {
  expect(latinDigits('۴۵٦')).toBe('456')
  expect(persianDigits('١2')).toBe('۱۲')
  expect(normalizePersian('كي')).toBe('کی')
})
it('canonicalizes mobile identifiers', () => {
  expect(normalizeMobile('۰۹۱۲ ۳۴۵ ۶۷۸۹')).toBe('+989123456789')
  expect(() => normalizeMobile('۱۲۳')).toThrow()
})
it('uses Jalali New Year and the Tehran day boundary', () => {
  expect(jalali(new Date('2024-03-19T20:30:00Z'))).toBe('۱ فروردین ۱۴۰۳')
  expect(jalali(new Date('2024-03-19T20:29:59Z'))).toContain('اسفند')
})
