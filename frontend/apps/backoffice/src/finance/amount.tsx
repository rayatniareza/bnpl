import { latinDigits, persianDigits, thousands } from '@ry/localization'
import { Select } from '@ry/ui'

export type Unit = 'IRR' | 'Toman'
export const labels = { IRR: 'ریال', Toman: 'تومان' }

export function parseAmount(text: string, unit: Unit) {
  if (!text.trim()) return 0n
  const normalized = latinDigits(text.trim()).replaceAll('٬', ',').replace('٫', '.')
  if (!/^(?:\d+|\d{1,3}(?:,\d{3})+)(?:\.\d)?$/.test(normalized)) return null
  const [whole, fraction] = normalized.replaceAll(',', '').split('.')
  if (unit === 'IRR' && fraction !== undefined) return null
  const amount = BigInt(unit === 'IRR' ? whole! : whole + (fraction ?? '0'))
  return amount > 9223372036854775807n ? null : amount
}

// Aggregate balances may exceed the signed 64-bit limit on an individual line.
export function amountText(value: string | bigint, unit: Unit) {
  const rial = BigInt(value)
  if (unit === 'IRR') return thousands(rial)
  const magnitude = rial < 0n ? -rial : rial
  const remainder = magnitude % 10n
  return (
    (rial < 0n ? '−' : '') +
    thousands(magnitude / 10n) +
    (remainder ? '٫' + persianDigits(String(remainder)) : '')
  )
}

export function Units({
  unit,
  change,
  disabled,
}: {
  unit: Unit
  change: (unit: Unit) => void
  disabled?: boolean
}) {
  return (
    <Select
      name="unit"
      label="واحد مبلغ"
      value={unit}
      disabled={disabled}
      onChange={(e) => change(e.target.value as Unit)}
    >
      <option value="IRR">ریال</option>
      <option value="Toman">تومان</option>
    </Select>
  )
}
export function Amount({ value, unit }: { value: string | bigint; unit: Unit }) {
  return (
    <bdi className="fin-amount">
      <bdi dir="ltr">{amountText(value, unit)}</bdi> {labels[unit]}
    </bdi>
  )
}
export function Totals({
  debit,
  credit,
  unit,
  editor = false,
}: {
  debit: string | bigint
  credit: string | bigint
  unit: Unit
  editor?: boolean
}) {
  const diff = BigInt(debit) - BigInt(credit)
  return (
    <div
      className="fin-totals"
      aria-live="polite"
      data-testid={editor ? 'journal-totals' : 'report-totals'}
      data-debit={String(debit)}
      data-credit={String(credit)}
      data-difference={String(diff)}
    >
      <span>
        جمع بدهکار <Amount value={debit} unit={unit} />
      </span>
      <span>
        جمع بستانکار <Amount value={credit} unit={unit} />
      </span>
      <strong>
        اختلاف <Amount value={diff} unit={unit} />
      </strong>
    </div>
  )
}
