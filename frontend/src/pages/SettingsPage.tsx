import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState, type FormEvent } from 'react'
import { api, post, put } from '../api/client'
import type { User, UserRole } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Badge, Button, Card, ErrorState, Field, Input, Loading, PageHeader, Select, SimulatedTag, Table, Td } from '../components/ui'
import { dateTime, label, money2 } from '../lib/format'

type Settings = Record<string, number | boolean | string>
const roles: UserRole[] = ['OrganizationAdmin', 'LogisticsManager', 'Dispatcher', 'Analyst', 'ReadOnly']

const settingFields: [string, string][] = [
  ['delayPenaltyPerTonPerDay', 'Delay penalty ($/t/day)'], ['storageCostPerTonPerDay', 'Storage cost ($/t/day)'],
  ['transshipmentCostPerTon', 'Transshipment ($/t)'], ['handlingCostPerTon', 'Handling ($/t)'],
  ['bargeMilesPerDay', 'Barge speed (mi/day)'], ['railMilesPerDay', 'Rail speed (mi/day)'], ['railTerminalDwellDays', 'Rail dwell (days)'],
  ['truckMilesPerDay', 'Truck speed (mi/day)'], ['truckRoadCircuityFactor', 'Road circuity factor'], ['transloadDays', 'Transload time (days)'],
  ['riskMediumThreshold', 'Risk: Medium from'], ['riskHighThreshold', 'Risk: High from'], ['riskCriticalThreshold', 'Risk: Critical from'],
]

export default function SettingsPage() {
  const { user, can } = useAuth()
  return (
    <>
      <PageHeader title="User and Organization Settings" subtitle={`${user?.organizationName} · signed in as ${user?.email}`} />
      <div className="grid gap-4 xl:grid-cols-2">
        <ProfileCard />
        <BusinessRulesCard editable={can('manageOrganization')} />
        {can('manageOrganization') && <UsersCard />}
        <RatesCard />
        {can('manageOrganization') && <AuditCard />}
      </div>
    </>
  )
}

function ProfileCard() {
  const { user } = useAuth()
  const [fullName, setFullName] = useState(user?.fullName ?? '')
  const [currentPassword, setCurrent] = useState('')
  const [newPassword, setNew] = useState('')
  const [msg, setMsg] = useState<string | null>(null)
  const save = useMutation({
    mutationFn: () => put('/api/users/me', { fullName, currentPassword: currentPassword || null, newPassword: newPassword || null }),
    onSuccess: () => { setMsg('Profile saved.'); setCurrent(''); setNew('') },
  })
  return (
    <Card title="My profile">
      <form className="grid gap-3 md:grid-cols-2" onSubmit={e => { e.preventDefault(); setMsg(null); save.mutate() }}>
        <Field label="Full name"><Input required value={fullName} onChange={e => setFullName(e.target.value)} /></Field>
        <Field label="Role"><Input disabled value={label(user?.role)} /></Field>
        <Field label="Current password"><Input type="password" autoComplete="current-password" value={currentPassword} onChange={e => setCurrent(e.target.value)} /></Field>
        <Field label="New password" hint="10+ characters with upper, lower case and a number"><Input type="password" autoComplete="new-password" value={newPassword} onChange={e => setNew(e.target.value)} /></Field>
        <div className="flex items-center gap-3 md:col-span-2">
          <Button type="submit" disabled={save.isPending}>Save profile</Button>
          {msg && <span className="text-sm text-emerald-700">{msg}</span>}
          {save.error && <span className="text-sm text-red-600">{(save.error as Error).message}</span>}
        </div>
      </form>
    </Card>
  )
}

function BusinessRulesCard({ editable }: { editable: boolean }) {
  const qc = useQueryClient()
  const q = useQuery({ queryKey: ['org-settings'], queryFn: () => api<Settings>('/api/organization/settings') })
  const [f, setF] = useState<Settings | null>(null)
  useEffect(() => { if (q.data) setF(q.data) }, [q.data])
  const save = useMutation({ mutationFn: () => put('/api/organization/settings', f), onSuccess: () => qc.invalidateQueries({ queryKey: ['org-settings'] }) })
  if (q.isLoading || !f) return <Card title="Business rules"><Loading /></Card>
  if (q.error) return <ErrorState error={q.error} />
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }
  return (
    <Card title="Business rules (recovery and risk)">
      <form onSubmit={submit} className="grid gap-3 md:grid-cols-3">
        {settingFields.map(([k, l]) => (
          <Field key={k} label={l}><Input type="number" step="0.01" disabled={!editable} value={String(f[k])} onChange={e => setF({ ...f, [k]: Number(e.target.value) })} /></Field>
        ))}
        <label className="flex items-center gap-2 text-sm md:col-span-3">
          <input type="checkbox" disabled={!editable} checked={Boolean(f.allowUnconfirmedCapacity)} onChange={e => setF({ ...f, allowUnconfirmedCapacity: e.target.checked })} />
          Allow the optimizer to use capacity that is not yet confirmed (always flagged)
        </label>
        {editable && <div className="flex items-center gap-3 md:col-span-3">
          <Button type="submit" disabled={save.isPending}>Save rules</Button>
          {save.isSuccess && <span className="text-sm text-emerald-700">Saved. New analyses use these values.</span>}
          {save.error && <span className="text-sm text-red-600">{(save.error as Error).message}</span>}
        </div>}
      </form>
    </Card>
  )
}

function UsersCard() {
  const qc = useQueryClient()
  const users = useQuery({ queryKey: ['users'], queryFn: () => api<User[]>('/api/users') })
  const [f, setF] = useState({ email: '', fullName: '', role: 'Dispatcher', password: '' })
  const create = useMutation({ mutationFn: () => post('/api/users', f), onSuccess: () => { setF({ email: '', fullName: '', role: 'Dispatcher', password: '' }); qc.invalidateQueries({ queryKey: ['users'] }) } })
  const update = useMutation({ mutationFn: (u: User) => put(`/api/users/${u.id}`, { role: u.role, isActive: !u.isActive, fullName: u.fullName }), onSuccess: () => qc.invalidateQueries({ queryKey: ['users'] }) })
  return (
    <Card title="Users">
      {users.isLoading ? <Loading /> : (
        <Table head={['Name', 'Email', 'Role', 'Status', 'Last login', '']}>
          {users.data?.map(u => (
            <tr key={u.id}><Td>{u.fullName}</Td><Td>{u.email}</Td><Td>{label(u.role)}</Td><Td><Badge value={u.isActive ? 'Operational' : 'Closed'} /></Td><Td>{dateTime(u.lastLoginAt)}</Td>
              <Td><button className="text-xs text-emerald-800 hover:underline" onClick={() => update.mutate(u)}>{u.isActive ? 'Deactivate' : 'Activate'}</button></Td></tr>
          ))}
        </Table>
      )}
      {update.error && <p className="mt-2 text-sm text-red-600">{(update.error as Error).message}</p>}
      <form className="mt-4 grid gap-2 border-t pt-4 md:grid-cols-5" onSubmit={e => { e.preventDefault(); create.mutate() }}>
        <Input placeholder="Full name" required value={f.fullName} onChange={e => setF({ ...f, fullName: e.target.value })} />
        <Input placeholder="Email" type="email" required value={f.email} onChange={e => setF({ ...f, email: e.target.value })} />
        <Select aria-label="Role" value={f.role} onChange={e => setF({ ...f, role: e.target.value })}>{roles.map(r => <option key={r} value={r}>{label(r)}</option>)}</Select>
        <Input placeholder="Temporary password" type="password" required value={f.password} onChange={e => setF({ ...f, password: e.target.value })} />
        <Button type="submit" disabled={create.isPending}>Add user</Button>
        {create.error && <span className="text-sm text-red-600 md:col-span-5">{(create.error as Error).message}</span>}
      </form>
    </Card>
  )
}

interface Rate { id: string; mode: string; description: string; ratePerTonMile: number; fixedCostPerTon: number; source: string; isSimulated: boolean; validFrom: string; validTo: string | null }

function RatesCard() {
  const q = useQuery({ queryKey: ['rates'], queryFn: () => api<Rate[]>('/api/rates') })
  return (
    <Card title="Transportation rates">
      <p className="mb-3 text-xs text-slate-500">Rates drive every cost in the recovery engine. Demo rates are simulated values, <strong>not market rates</strong>. Replace them with your contracted rates.</p>
      {q.isLoading ? <Loading /> : (
        <Table head={['Mode', 'Description', '$/ton-mile', 'Fixed $/t', 'Valid from', 'Source']}>
          {q.data?.map(r => (
            <tr key={r.id}><Td>{r.mode}</Td><Td>{r.description}</Td><Td>{money2(r.ratePerTonMile).replace('.00', '')}{r.ratePerTonMile < 0.1 ? ` (${r.ratePerTonMile})` : ''}</Td>
              <Td>{money2(r.fixedCostPerTon)}</Td><Td>{r.validFrom.slice(0, 10)}</Td><Td>{r.isSimulated ? <SimulatedTag /> : r.source}</Td></tr>
          ))}
        </Table>
      )}
    </Card>
  )
}

interface Audit { id: string; action: string; entityType: string; entityId: string | null; createdAt: string; ipAddress: string | null }

function AuditCard() {
  const q = useQuery({ queryKey: ['audit'], queryFn: () => api<Audit[]>('/api/organization/audit-log?take=50') })
  return (
    <Card title="Audit log (latest 50)">
      {q.isLoading ? <Loading /> : (
        <div className="max-h-80 overflow-y-auto">
          <Table head={['Time', 'Action', 'Entity']}>
            {q.data?.map(a => <tr key={a.id}><Td>{dateTime(a.createdAt)}</Td><Td>{label(a.action)}</Td><Td>{a.entityType}</Td></tr>)}
          </Table>
        </div>
      )}
    </Card>
  )
}
