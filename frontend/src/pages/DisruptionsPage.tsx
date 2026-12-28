import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api, post } from '../api/client'
import type { DisruptionListItem, Terminal, Waterway } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Badge, Button, Card, EmptyState, ErrorState, Field, Input, Loading, Notice, PageHeader, Select, SimulatedTag, Table, Td } from '../components/ui'
import { dateTime, hours, label, tons } from '../lib/format'

interface DataSource { id: string; providerName: string; dataType: string; status: string; lastAttemptAt: string | null; lastSuccessAt: string | null; recordsReceived: number; message: string | null; isSimulated: boolean }
interface SimResult { message: string; affectedShipments: number; recoveryPlansGenerated: number; explanation: string | null; disruptionId: string | null }

export default function DisruptionsPage() {
  const { can } = useAuth()
  const [status, setStatus] = useState('Active')
  const [type, setType] = useState('')
  const params = new URLSearchParams()
  if (status) params.set('status', status)
  if (type) params.set('type', type)
  const list = useQuery({ queryKey: ['disruptions', status, type], queryFn: () => api<DisruptionListItem[]>(`/api/disruptions?${params}`) })
  const sources = useQuery({ queryKey: ['data-sources'], queryFn: () => api<DataSource[]>('/api/data-sources') })

  return (
    <>
      <PageHeader title="Disruption Monitoring" subtitle="Inland waterway, lock and terminal disruptions detected by transparent business rules." />
      <div className="grid gap-4 xl:grid-cols-3">
        <Card title="Disruptions" className="xl:col-span-2" actions={
          <div className="flex gap-2">
            <Select aria-label="Status filter" value={status} onChange={e => setStatus(e.target.value)} className="!w-auto">
              <option value="">All</option><option value="Active">Active</option><option value="Resolved">Resolved</option>
            </Select>
            <Select aria-label="Type filter" value={type} onChange={e => setType(e.target.value)} className="!w-auto">
              <option value="">All types</option>
              {['LowWater', 'HighWater', 'LockClosure', 'LockCongestion', 'TerminalCongestion'].map(t => <option key={t} value={t}>{label(t)}</option>)}
            </Select>
          </div>}>
          {list.isLoading ? <Loading /> : list.error ? <ErrorState error={list.error} /> : list.data!.length === 0 ? (
            <EmptyState title="No disruptions for this filter." >Use the simulation panel to test the disruption engine.</EmptyState>
          ) : (
            <Table head={['Disruption', 'Type', 'Severity', 'Status', 'Location', 'Delay', 'Affected', 'Source', 'Started']}>
              {list.data!.map(d => (
                <tr key={d.id} className="hover:bg-slate-50">
                  <Td className="max-w-[280px] truncate"><Link to={`/disruptions/${d.id}`} className="font-medium text-emerald-800 hover:underline">{d.title}</Link></Td>
                  <Td>{label(d.type)}</Td>
                  <Td><Badge kind="severity" value={d.severity} /></Td>
                  <Td><Badge value={d.status} /></Td>
                  <Td>{d.lockName ?? d.terminal ?? d.segment ?? '-'}</Td>
                  <Td>{hours(d.estimatedDelayHours)}</Td>
                  <Td>{d.affectedShipments} · {tons(d.affectedTons)}</Td>
                  <Td>{d.isSimulated ? <SimulatedTag /> : d.source}</Td>
                  <Td>{dateTime(d.startedAt)}</Td>
                </tr>
              ))}
            </Table>
          )}
        </Card>
        <div className="space-y-4">
          {can('simulate') && <SimulationPanel />}
          <Card title="Data sources">
            {sources.data?.map(s => (
              <div key={s.id} className="mb-2 rounded border border-slate-200 p-2 text-sm">
                <div className="flex items-center justify-between"><span className="font-medium">{s.providerName}</span><Badge value={s.status === 'Success' ? 'Operational' : s.status === 'Failed' ? 'Closed' : 'Limited'} /></div>
                <div className="text-xs text-slate-500">{s.dataType} · last success {dateTime(s.lastSuccessAt)}</div>
                {s.message && <div className="text-xs text-slate-500">{s.message}</div>}
              </div>
            ))}
          </Card>
        </div>
      </div>
    </>
  )
}

function SimulationPanel() {
  const qc = useQueryClient()
  const waterways = useQuery({ queryKey: ['waterways'], queryFn: () => api<Waterway[]>('/api/network/waterways') })
  const terminals = useQuery({ queryKey: ['terminals'], queryFn: () => api<Terminal[]>('/api/network/terminals') })
  const segments = waterways.data?.flatMap(w => w.segments) ?? []
  const locks = segments.flatMap(s => s.locks)

  const [kind, setKind] = useState('lock-closure')
  const [targetId, setTargetId] = useState('')
  const [value, setValue] = useState('120')
  const [result, setResult] = useState<SimResult | null>(null)

  const run = useMutation({
    mutationFn: () => {
      const v = Number(value)
      const body =
        kind === 'water-level' ? { segmentId: targetId, stageFt: v }
          : kind === 'lock-closure' ? { lockId: targetId, closureHours: v, reason: 'Simulated closure' }
            : kind === 'lock-congestion' ? { lockId: targetId, queueDelayHours: v, vesselsInQueue: Math.round(v / 2) }
              : { terminalId: targetId, utilizationPct: v, availableLoadingTonsPerDay: 500, queueLength: 12 }
      return post<SimResult>(`/api/simulation/${kind}`, body)
    },
    onSuccess: r => { setResult(r); qc.invalidateQueries() },
  })

  const targets = kind === 'water-level' ? segments.map(s => ({ id: s.id, name: `${s.code} - ${s.name}` }))
    : kind === 'terminal-capacity' ? (terminals.data ?? []).map(t => ({ id: t.id, name: t.name }))
      : locks.map(l => ({ id: l.id, name: l.name }))
  const valueLabel = { 'water-level': 'Gauge stage (ft)', 'lock-closure': 'Closure duration (hours)', 'lock-congestion': 'Queue delay (hours)', 'terminal-capacity': 'Utilization (%)' }[kind] ?? ''

  return (
    <Card title="Simulate a disruption">
      <div className="space-y-3">
        <Notice tone="sim">Simulated events are stored as <strong>simulated</strong>, stay private to your organization, and run through the real detection, risk and recovery engines.</Notice>
        <Field label="Event type">
          <Select value={kind} onChange={e => { setKind(e.target.value); setTargetId(''); setValue({ 'water-level': '-6', 'lock-closure': '120', 'lock-congestion': '30', 'terminal-capacity': '96' }[e.target.value]!) }}>
            <option value="lock-closure">Lock closure</option>
            <option value="water-level">River water level (low / high water)</option>
            <option value="lock-congestion">Lock congestion</option>
            <option value="terminal-capacity">Terminal congestion</option>
          </Select>
        </Field>
        <Field label="Location">
          <Select value={targetId} onChange={e => setTargetId(e.target.value)}>
            <option value="">Select...</option>
            {targets.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
          </Select>
        </Field>
        <Field label={valueLabel}><Input type="number" value={value} onChange={e => setValue(e.target.value)} /></Field>
        <Button disabled={!targetId || run.isPending} onClick={() => run.mutate()}>{run.isPending ? 'Running engines...' : 'Run simulation'}</Button>
        {run.error && <ErrorState error={run.error} />}
        {result && (
          <div className="rounded border border-emerald-200 bg-emerald-50 p-3 text-sm text-emerald-900">
            <p className="font-medium">{result.message}</p>
            {result.explanation && <p className="mt-1 text-xs">{result.explanation}</p>}
            {result.disruptionId && <Link className="mt-1 inline-block text-xs underline" to={`/disruptions/${result.disruptionId}`}>Open disruption</Link>}
          </div>
        )}
      </div>
    </Card>
  )
}
