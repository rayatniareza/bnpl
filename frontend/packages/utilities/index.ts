export interface Money {
  amountRial: string
  currency: 'IRR'
}
export function parseRial(value: Money) {
  if (
    value.currency !== 'IRR' ||
    typeof value.amountRial !== 'string' ||
    !/^-?\d+$/.test(value.amountRial)
  )
    throw new TypeError('Expected integer IRR string')
  const amount = BigInt(value.amountRial)
  if (BigInt.asIntN(64, amount) !== amount) throw new RangeError('Outside Int64')
  return amount
}
