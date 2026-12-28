import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode, SelectHTMLAttributes, TextareaHTMLAttributes } from 'react'
import { label } from '../lib/format'

// Small, consistent component set (Tailwind only - one styling system, no extra UI library).

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: ReactNode; actions?: ReactNode }) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-2xl font-semibold text-slate-900">{title}</h1>
        {subtitle && <p className="mt-1 text-sm text-slate-500">{subtitle}</p>}
      </div>
      {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
    </div>
  )
}

export function Card({ title, children, actions, className = '' }: { title?: ReactNode; children: ReactNode; actions?: ReactNode; className?: string }) {
  return (
    <section className={`rounded-lg border border-slate-200 bg-white shadow-sm ${className}`}>
      {(title || actions) && (
        <div className="flex items-center justify-between border-b border-slate-100 px-4 py-3">
          <h2 className="text-sm font-semibold text-slate-800">{title}</h2>
          {actions}
        </div>
      )}
      <div className="p-4">{children}</div>
    </section>
  )
}

export function Kpi({ label: l, value, hint, tone = 'default' }: { label: string; value: ReactNode; hint?: string; tone?: 'default' | 'warn' | 'danger' | 'good' }) {
  const toneClass = { default: 'text-slate-900', warn: 'text-amber-600', danger: 'text-red-600', good: 'text-emerald-700' }[tone]
  return (
    <div className="rounded-lg border border-slate-200 bg-white p-4 shadow-sm">
      <div className="text-xs font-medium uppercase tracking-wide text-slate-500">{l}</div>
      <div className={`mt-2 text-2xl font-semibold ${toneClass}`}>{value}</div>
      {hint && <div className="mt-1 text-xs text-slate-400">{hint}</div>}
    </div>
  )
}

const severityStyle: Record<string, string> = {
  Low: 'bg-slate-100 text-slate-700 ring-slate-200',
  Medium: 'bg-amber-50 text-amber-800 ring-amber-200',
  High: 'bg-orange-100 text-orange-800 ring-orange-200',
  Critical: 'bg-red-100 text-red-800 ring-red-200',
}

const statusStyle: Record<string, string> = {
  Planned: 'bg-slate-100 text-slate-700 ring-slate-200',
  Scheduled: 'bg-sky-50 text-sky-800 ring-sky-200',
  InTransit: 'bg-indigo-50 text-indigo-800 ring-indigo-200',
  AtRisk: 'bg-amber-50 text-amber-800 ring-amber-200',
  Delayed: 'bg-orange-100 text-orange-800 ring-orange-200',
  RecoveryRequired: 'bg-red-100 text-red-800 ring-red-200',
  Delivered: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  Cancelled: 'bg-slate-100 text-slate-500 ring-slate-200',
  Active: 'bg-red-50 text-red-700 ring-red-200',
  Resolved: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  PendingReview: 'bg-amber-50 text-amber-800 ring-amber-200',
  Approved: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  Rejected: 'bg-slate-100 text-slate-600 ring-slate-200',
  NoFeasibleOption: 'bg-red-100 text-red-800 ring-red-200',
  Superseded: 'bg-slate-100 text-slate-500 ring-slate-200',
  Operational: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  Open: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  Congested: 'bg-orange-100 text-orange-800 ring-orange-200',
  Limited: 'bg-amber-50 text-amber-800 ring-amber-200',
  Restricted: 'bg-amber-50 text-amber-800 ring-amber-200',
  Closed: 'bg-red-100 text-red-800 ring-red-200',
}

export function Badge({ value, kind = 'status' }: { value: string | null | undefined; kind?: 'status' | 'severity' }) {
  if (!value) return <span className="text-slate-400">-</span>
  const style = (kind === 'severity' ? severityStyle[value] : statusStyle[value]) ?? 'bg-slate-100 text-slate-700 ring-slate-200'
  return <span className={`inline-flex items-center rounded-full px-2 py-0.5 text-xs font-medium ring-1 ring-inset ${style}`}>{label(value)}</span>
}

/** Marks simulated data. Simulated data must never look like live operational data. */
export function SimulatedTag() {
  return (
    <span title="Simulated data - not live operational information"
      className="inline-flex items-center rounded bg-violet-100 px-1.5 py-0.5 text-[10px] font-bold uppercase tracking-wide text-violet-800 ring-1 ring-inset ring-violet-200">
      Simulated
    </span>
  )
}

export function Button({ variant = 'primary', className = '', ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: 'primary' | 'secondary' | 'danger' | 'ghost' }) {
  const v = {
    primary: 'bg-emerald-800 text-white hover:bg-emerald-900 disabled:bg-emerald-800/50',
    secondary: 'border border-slate-300 bg-white text-slate-700 hover:bg-slate-50 disabled:opacity-50',
    danger: 'bg-red-700 text-white hover:bg-red-800 disabled:bg-red-700/50',
    ghost: 'text-slate-600 hover:bg-slate-100',
  }[variant]
  return <button className={`inline-flex items-center justify-center gap-1.5 rounded-md px-3 py-2 text-sm font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-600 focus-visible:ring-offset-1 disabled:cursor-not-allowed ${v} ${className}`} {...props} />
}

export function Field({ label: l, error, children, hint }: { label: string; error?: string; children: ReactNode; hint?: string }) {
  return (
    <label className="block text-sm">
      <span className="mb-1 block font-medium text-slate-700">{l}</span>
      {children}
      {hint && !error && <span className="mt-1 block text-xs text-slate-400">{hint}</span>}
      {error && <span role="alert" className="mt-1 block text-xs text-red-600">{error}</span>}
    </label>
  )
}

const inputClass = 'w-full rounded-md border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 shadow-sm focus:border-emerald-600 focus:outline-none focus:ring-1 focus:ring-emerald-600 disabled:bg-slate-50'
export const Input = (p: InputHTMLAttributes<HTMLInputElement>) => <input {...p} className={`${inputClass} ${p.className ?? ''}`} />
export const Select = (p: SelectHTMLAttributes<HTMLSelectElement>) => <select {...p} className={`${inputClass} ${p.className ?? ''}`} />
export const TextArea = (p: TextareaHTMLAttributes<HTMLTextAreaElement>) => <textarea {...p} className={`${inputClass} ${p.className ?? ''}`} />

export function Loading({ text = 'Loading...' }: { text?: string }) {
  return (
    <div role="status" className="flex items-center gap-2 p-6 text-sm text-slate-500">
      <span className="h-4 w-4 animate-spin rounded-full border-2 border-slate-300 border-t-emerald-700" />
      {text}
    </div>
  )
}

export function ErrorState({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const message = error instanceof Error ? error.message : 'Something went wrong.'
  return (
    <div role="alert" className="flex items-center justify-between rounded-md border border-red-200 bg-red-50 p-4 text-sm text-red-800">
      <span>{message}</span>
      {onRetry && <Button variant="secondary" onClick={onRetry}>Try again</Button>}
    </div>
  )
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="rounded-md border border-dashed border-slate-300 p-8 text-center">
      <p className="text-sm font-medium text-slate-700">{title}</p>
      {children && <div className="mt-1 text-sm text-slate-500">{children}</div>}
    </div>
  )
}

export function Table({ head, children }: { head: ReactNode[]; children: ReactNode }) {
  return (
    <div className="overflow-x-auto">
      <table className="min-w-full divide-y divide-slate-200 text-sm">
        <thead className="bg-slate-50">
          <tr>{head.map((h, i) => <th key={i} scope="col" className="whitespace-nowrap px-3 py-2 text-left text-xs font-semibold uppercase tracking-wide text-slate-500">{h}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-slate-100 bg-white">{children}</tbody>
      </table>
    </div>
  )
}

export const Td = ({ children, className = '' }: { children: ReactNode; className?: string }) =>
  <td className={`whitespace-nowrap px-3 py-2 text-slate-700 ${className}`}>{children}</td>

export function Notice({ tone = 'info', children }: { tone?: 'info' | 'warn' | 'sim'; children: ReactNode }) {
  const style = { info: 'border-sky-200 bg-sky-50 text-sky-900', warn: 'border-amber-200 bg-amber-50 text-amber-900', sim: 'border-violet-200 bg-violet-50 text-violet-900' }[tone]
  return <div className={`rounded-md border px-4 py-3 text-sm ${style}`}>{children}</div>
}
