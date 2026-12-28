const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD', maximumFractionDigits: 0 })
const usd2 = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD', minimumFractionDigits: 2, maximumFractionDigits: 2 })
const num = new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 })

export const money = (v: number | null | undefined) => (v == null ? '-' : usd.format(v))
export const money2 = (v: number | null | undefined) => (v == null ? '-' : usd2.format(v))
export const tons = (v: number | null | undefined) => (v == null ? '-' : `${num.format(v)} t`)
export const number = (v: number | null | undefined) => (v == null ? '-' : num.format(v))

/** All times are stored in UTC; we show them in UTC so every user sees the same value. */
export function dateTime(v: string | null | undefined) {
  if (!v) return '-'
  const d = new Date(v)
  return `${d.toISOString().slice(0, 10)} ${d.toISOString().slice(11, 16)} UTC`
}

export function date(v: string | null | undefined) {
  return v ? new Date(v).toISOString().slice(0, 10) : '-'
}

export function hours(v: number | null | undefined) {
  if (v == null) return '-'
  if (Math.abs(v) >= 48) return `${(v / 24).toFixed(1)} days`
  return `${Math.round(v)} h`
}

/** Splits PascalCase enum values into words: "RecoveryRequired" -> "Recovery Required". */
export const label = (v: string | null | undefined) => (v ? v.replace(/([a-z])([A-Z])/g, '$1 $2') : '-')
