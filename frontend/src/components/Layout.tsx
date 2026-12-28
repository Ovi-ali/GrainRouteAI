import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { api, post } from '../api/client'
import type { Notification } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { dateTime, label } from '../lib/format'
import { Badge } from './ui'

const nav = [
  { section: 'Operations', items: [
    { to: '/', label: 'Dashboard', end: true },
    { to: '/map', label: 'Network Map' },
    { to: '/shipments', label: 'Shipments' },
    { to: '/disruptions', label: 'Disruptions' },
    { to: '/risk', label: 'Risk Analysis' },
    { to: '/recovery', label: 'Recovery' },
  ] },
  { section: 'Network', items: [
    { to: '/network/terminals', label: 'Terminals' },
    { to: '/network/waterways', label: 'Waterways' },
    { to: '/network/rail', label: 'Rail Corridors' },
  ] },
  { section: 'Insights', items: [{ to: '/analytics', label: 'Analytics & Reports' }] },
  { section: 'Admin', items: [{ to: '/settings', label: 'Settings' }] },
]

export default function Layout() {
  const { user, logout } = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)

  return (
    <div className="flex min-h-screen bg-slate-50">
      <aside className={`${menuOpen ? 'block' : 'hidden'} fixed inset-y-0 z-[1100] w-60 shrink-0 bg-emerald-950 text-emerald-50 md:static md:block`}>
        <div className="flex items-center gap-2 px-5 py-5">
          <img src="/favicon.svg" alt="" className="h-8 w-8" />
          <div>
            <div className="text-base font-semibold leading-tight">GrainRoute AI</div>
            <div className="text-[11px] text-emerald-300">Logistics control tower</div>
          </div>
        </div>
        <nav aria-label="Main" className="px-3 pb-6">
          {nav.map(group => (
            <div key={group.section} className="mt-4">
              <div className="px-2 pb-1 text-[11px] font-semibold uppercase tracking-wider text-emerald-400">{group.section}</div>
              {group.items.map(item => (
                <NavLink key={item.to} to={item.to} end={'end' in item ? item.end : false} onClick={() => setMenuOpen(false)}
                  className={({ isActive }) => `block rounded-md px-2 py-1.5 text-sm ${isActive ? 'bg-emerald-800 font-medium text-white' : 'text-emerald-100 hover:bg-emerald-900'}`}>
                  {item.label}
                </NavLink>
              ))}
            </div>
          ))}
        </nav>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-[1000] flex items-center justify-between gap-3 border-b border-slate-200 bg-white px-4 py-2.5">
          <div className="flex items-center gap-3">
            <button className="rounded p-1 text-slate-600 md:hidden" aria-label="Open menu" onClick={() => setMenuOpen(o => !o)}>☰</button>
            <span className="text-sm text-slate-600">{user?.organizationName}</span>
            {user?.organizationIsDemo && (
              <span className="rounded bg-violet-100 px-2 py-0.5 text-xs font-semibold text-violet-800">DEMO ORGANIZATION - simulated data</span>
            )}
          </div>
          <div className="flex items-center gap-3">
            <NotificationBell />
            <div className="hidden text-right sm:block">
              <div className="text-sm font-medium text-slate-800">{user?.fullName}</div>
              <div className="text-xs text-slate-500">{label(user?.role)}</div>
            </div>
            <button className="rounded-md border border-slate-300 px-2.5 py-1.5 text-sm text-slate-700 hover:bg-slate-50"
              onClick={async () => { await logout(); navigate('/login') }}>
              Log out
            </button>
          </div>
        </header>
        <main className="mx-auto w-full max-w-[1500px] flex-1 p-4 md:p-6">
          <Outlet />
        </main>
      </div>
    </div>
  )
}

function NotificationBell() {
  const [open, setOpen] = useState(false)
  const qc = useQueryClient()
  const { data } = useQuery({
    queryKey: ['notifications'],
    queryFn: () => api<{ unread: number; items: Notification[] }>('/api/notifications'),
    refetchInterval: 30_000,
  })
  const markAll = async () => {
    await post('/api/notifications/read-all')
    qc.invalidateQueries({ queryKey: ['notifications'] })
  }
  return (
    <div className="relative">
      <button aria-label={`Notifications, ${data?.unread ?? 0} unread`} onClick={() => setOpen(o => !o)}
        className="relative rounded-md border border-slate-300 px-2.5 py-1.5 text-sm text-slate-700 hover:bg-slate-50">
        Alerts
        {!!data?.unread && <span className="ml-1.5 rounded-full bg-red-600 px-1.5 text-xs font-semibold text-white">{data.unread}</span>}
      </button>
      {open && (
        <div className="absolute right-0 mt-2 w-96 max-w-[90vw] rounded-lg border border-slate-200 bg-white shadow-lg">
          <div className="flex items-center justify-between border-b px-3 py-2">
            <span className="text-sm font-semibold">Notifications</span>
            <button className="text-xs text-emerald-800 hover:underline" onClick={markAll}>Mark all read</button>
          </div>
          <ul className="max-h-96 overflow-y-auto">
            {data?.items.length ? data.items.map(n => (
              <li key={n.id} className={`border-b px-3 py-2 text-sm last:border-0 ${n.isRead ? '' : 'bg-amber-50/50'}`}>
                <div className="flex items-center justify-between gap-2">
                  {n.link ? <Link to={n.link} onClick={() => setOpen(false)} className="font-medium text-slate-800 hover:underline">{n.title}</Link>
                    : <span className="font-medium text-slate-800">{n.title}</span>}
                  <Badge kind="severity" value={n.severity} />
                </div>
                <p className="mt-0.5 line-clamp-2 text-xs text-slate-500">{n.message}</p>
                <p className="mt-0.5 text-[11px] text-slate-400">{dateTime(n.createdAt)}</p>
              </li>
            )) : <li className="px-3 py-6 text-center text-sm text-slate-500">No notifications.</li>}
          </ul>
        </div>
      )}
    </div>
  )
}
