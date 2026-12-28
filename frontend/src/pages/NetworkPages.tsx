import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { api, post, put } from '../api/client'
import type { Severity, Terminal, Waterway } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Badge, Button, Card, EmptyState, ErrorState, Field, Input, Loading, PageHeader, Select, SimulatedTag, Table, Td } from '../components/ui'
import { dateTime, label, number, tons } from '../lib/format'

// ---------------- Terminals ----------------
const emptyTerminal = {
  name: '', code: '', type: 'RiverTerminal', city: '', state: '', latitude: '', longitude: '', supportsBarge: true, supportsRail: false,
  supportsTruck: true, waterwaySegmentId: '', riverMile: '', loadingCapacityTonsPerDay: '0', unloadingCapacityTonsPerDay: '0',
  storageCapacityTons: '0', availableStorageTons: '0', operatingStatus: 'Operational',
}

export function TerminalsPage() {
  const { can } = useAuth()
  const qc = useQueryClient()
  const terminals = useQuery({ queryKey: ['terminals'], queryFn: () => api<Terminal[]>('/api/network/terminals') })
  const waterways = useQuery({ queryKey: ['waterways'], queryFn: () => api<Waterway[]>('/api/network/waterways') })
  const [editing, setEditing] = useState<string | null>(null)
  const [f, setF] = useState<typeof emptyTerminal>(emptyTerminal)
  const segments = waterways.data?.flatMap(w => w.segments) ?? []

  const save = useMutation({
    mutationFn: () => {
      const body = {
        ...f, latitude: Number(f.latitude), longitude: Number(f.longitude), riverMile: f.riverMile === '' ? null : Number(f.riverMile),
        waterwaySegmentId: f.waterwaySegmentId || null, loadingCapacityTonsPerDay: Number(f.loadingCapacityTonsPerDay),
        unloadingCapacityTonsPerDay: Number(f.unloadingCapacityTonsPerDay), storageCapacityTons: Number(f.storageCapacityTons),
        availableStorageTons: Number(f.availableStorageTons),
      }
      return editing === 'new' ? post('/api/network/terminals', body) : put(`/api/network/terminals/${editing}`, body)
    },
    onSuccess: () => { setEditing(null); qc.invalidateQueries() },
  })

  const edit = (t?: Terminal) => {
    setEditing(t?.id ?? 'new')
    setF(t ? {
      name: t.name, code: t.code, type: t.type, city: t.city, state: t.state, latitude: String(t.latitude ?? ''), longitude: String(t.longitude ?? ''),
      supportsBarge: t.supportsBarge, supportsRail: t.supportsRail, supportsTruck: t.supportsTruck, waterwaySegmentId: t.waterwaySegmentId ?? '',
      riverMile: t.riverMile == null ? '' : String(t.riverMile), loadingCapacityTonsPerDay: String(t.loadingCapacityTonsPerDay),
      unloadingCapacityTonsPerDay: String(t.unloadingCapacityTonsPerDay), storageCapacityTons: String(t.storageCapacityTons),
      availableStorageTons: String(t.availableStorageTons), operatingStatus: t.operatingStatus,
    } : emptyTerminal)
  }
  const set = (k: keyof typeof emptyTerminal) => (e: { target: { value: string } }) => setF(p => ({ ...p, [k]: e.target.value }))
  const toggle = (k: 'supportsBarge' | 'supportsRail' | 'supportsTruck') => setF(p => ({ ...p, [k]: !p[k] }))
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }

  return (
    <>
      <PageHeader title="Terminal Management" subtitle="Terminals your organization uses: modes, capacity and operating status."
        actions={can('manageNetwork') && <Button onClick={() => edit()}>Add terminal</Button>} />
      {editing && (
        <Card title={editing === 'new' ? 'New terminal' : 'Edit terminal'} className="mb-4">
          <form onSubmit={submit} className="grid gap-3 md:grid-cols-4">
            <Field label="Name"><Input required value={f.name} onChange={set('name')} /></Field>
            <Field label="Code"><Input required value={f.code} onChange={set('code')} /></Field>
            <Field label="Type"><Select value={f.type} onChange={set('type')}>{['CountryElevator', 'RiverTerminal', 'RailTerminal', 'ExportTerminal', 'Transload'].map(t => <option key={t} value={t}>{label(t)}</option>)}</Select></Field>
            <Field label="Status"><Select value={f.operatingStatus} onChange={set('operatingStatus')}>{['Operational', 'Limited', 'Congested', 'Closed'].map(t => <option key={t}>{t}</option>)}</Select></Field>
            <Field label="City"><Input value={f.city} onChange={set('city')} /></Field>
            <Field label="State"><Input value={f.state} onChange={set('state')} /></Field>
            <Field label="Latitude"><Input type="number" step="0.0001" value={f.latitude} onChange={set('latitude')} /></Field>
            <Field label="Longitude"><Input type="number" step="0.0001" value={f.longitude} onChange={set('longitude')} /></Field>
            <div className="flex items-end gap-4 text-sm md:col-span-2">
              {(['supportsBarge', 'supportsRail', 'supportsTruck'] as const).map(k => (
                <label key={k} className="flex items-center gap-1.5"><input type="checkbox" checked={f[k]} onChange={() => toggle(k)} />{label(k.replace('supports', ''))}</label>
              ))}
            </div>
            <Field label="Waterway segment"><Select value={f.waterwaySegmentId} onChange={set('waterwaySegmentId')}><option value="">None</option>{segments.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}</Select></Field>
            <Field label="River mile"><Input type="number" value={f.riverMile} onChange={set('riverMile')} /></Field>
            <Field label="Loading t/day"><Input type="number" value={f.loadingCapacityTonsPerDay} onChange={set('loadingCapacityTonsPerDay')} /></Field>
            <Field label="Unloading t/day"><Input type="number" value={f.unloadingCapacityTonsPerDay} onChange={set('unloadingCapacityTonsPerDay')} /></Field>
            <Field label="Storage capacity t"><Input type="number" value={f.storageCapacityTons} onChange={set('storageCapacityTons')} /></Field>
            <Field label="Available storage t"><Input type="number" value={f.availableStorageTons} onChange={set('availableStorageTons')} /></Field>
            <div className="flex items-end gap-2 md:col-span-4">
              <Button type="submit" disabled={save.isPending}>Save</Button>
              <Button type="button" variant="secondary" onClick={() => setEditing(null)}>Cancel</Button>
              {save.error && <span className="text-sm text-red-600">{(save.error as Error).message}</span>}
            </div>
          </form>
        </Card>
      )}
      <Card>
        {terminals.isLoading ? <Loading /> : terminals.error ? <ErrorState error={terminals.error} /> : terminals.data!.length === 0 ? <EmptyState title="No terminals yet" /> : (
          <Table head={['Terminal', 'Type', 'Location', 'Modes', 'Loading t/day', 'Storage (available)', 'Status', '']}>
            {terminals.data!.map(t => (
              <tr key={t.id}>
                <Td><span className="font-medium">{t.name}</span> <span className="text-xs text-slate-400">{t.code}</span> {t.isSimulated && <SimulatedTag />}</Td>
                <Td>{label(t.type)}</Td><Td>{t.city}, {t.state}{t.riverMile != null && <span className="text-xs text-slate-400"> · RM {t.riverMile}</span>}</Td>
                <Td>{[t.supportsBarge && 'Barge', t.supportsRail && 'Rail', t.supportsTruck && 'Truck'].filter(Boolean).join(', ')}</Td>
                <Td>{number(t.loadingCapacityTonsPerDay)}</Td><Td>{tons(t.storageCapacityTons)} ({tons(t.availableStorageTons)})</Td>
                <Td><Badge value={t.operatingStatus} /></Td>
                <Td>{can('manageNetwork') && <button className="text-emerald-800 hover:underline" onClick={() => edit(t)}>Edit</button>}</Td>
              </tr>
            ))}
          </Table>
        )}
      </Card>
    </>
  )
}

// ---------------- Waterways ----------------
export function WaterwaysPage() {
  const q = useQuery({ queryKey: ['waterways'], queryFn: () => api<Waterway[]>('/api/network/waterways') })
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />
  return (
    <>
      <PageHeader title="Waterway Management" subtitle="Public reference network: river segments, gauges, thresholds and locks. Positions and river miles are approximate." />
      <div className="space-y-4">
        {q.data!.map(w => (
          <Card key={w.id} title={`${w.name} (${w.code})`}>
            <Table head={['Segment', 'River miles', 'Navigation', 'Gauge', 'Stage', 'Low / critical / flood (ft)', 'Locks', 'Active disruptions']}>
              {w.segments.map(s => (
                <tr key={s.id}>
                  <Td><span className="font-medium">{s.code}</span><div className="text-xs text-slate-500">{s.name}</div></Td>
                  <Td>{s.startRiverMile} → {s.endRiverMile} ({s.lengthMiles} mi)</Td>
                  <Td><Badge value={s.navigationStatus} />{s.navigationRestrictions && <div className="text-xs">{s.navigationRestrictions}</div>}</Td>
                  <Td>{s.referenceGauge ?? '-'}</Td>
                  <Td>{s.currentStageFt ?? '-'} ft {s.stageIsSimulated && <SimulatedTag />}<div className="text-xs text-slate-400">{dateTime(s.stageObservedAt)}</div></Td>
                  <Td>{s.lowWaterStageFt ?? '-'} / {s.criticalLowStageFt ?? '-'} / {s.floodStageFt ?? '-'}</Td>
                  <Td className="whitespace-normal">{s.locks.map(l => <div key={l.id} className="text-xs">{l.name} (RM {l.riverMile}) {l.activeDisruptions.length > 0 && <Badge kind="severity" value={l.activeDisruptions[0].severity} />}</div>)}</Td>
                  <Td className="whitespace-normal">{s.activeDisruptions.length ? s.activeDisruptions.map(d => <div key={d.id}><Badge kind="severity" value={d.severity as Severity} /> <span className="text-xs">{d.title}</span></div>) : <span className="text-xs text-slate-400">None</span>}</Td>
                </tr>
              ))}
            </Table>
          </Card>
        ))}
      </div>
    </>
  )
}

// ---------------- Rail corridors ----------------
interface Corridor { id: string; name: string; railroadOperator: string; originTerminalId: string; origin: string; destinationTerminalId: string; destination: string; distanceMiles: number; serviceStatus: string; knownRestrictions: string | null; isSimulated: boolean }
interface Offer { id: string; mode: string; description: string; railCorridor: string | null; toTerminal: string | null; availableTons: number; availableFrom: string; availableTo: string; isConfirmed: boolean; minimumLotTons: number; source: string; isSimulated: boolean }

export function RailCorridorsPage() {
  const { can } = useAuth()
  const qc = useQueryClient()
  const corridors = useQuery({ queryKey: ['rail'], queryFn: () => api<Corridor[]>('/api/network/rail-corridors') })
  const offers = useQuery({ queryKey: ['offers'], queryFn: () => api<Offer[]>('/api/capacity-offers') })
  const terminals = useQuery({ queryKey: ['terminals'], queryFn: () => api<Terminal[]>('/api/network/terminals') })
  const [f, setF] = useState({ name: '', railroadOperator: '', originTerminalId: '', destinationTerminalId: '', distanceMiles: '', serviceStatus: 'Operational' })
  const create = useMutation({
    mutationFn: () => post('/api/network/rail-corridors', { ...f, distanceMiles: Number(f.distanceMiles), knownRestrictions: null }),
    onSuccess: () => { setF({ name: '', railroadOperator: '', originTerminalId: '', destinationTerminalId: '', distanceMiles: '', serviceStatus: 'Operational' }); qc.invalidateQueries() },
  })
  const railTerminals = terminals.data?.filter(t => t.supportsRail) ?? []
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF(p => ({ ...p, [k]: e.target.value }))

  return (
    <>
      <PageHeader title="Rail Corridor Management" subtitle="Rail corridors and the recorded rail/truck capacity the recovery engine may use. Rail disruption monitoring arrives in Phase 8." />
      <Card title="Rail corridors">
        {corridors.isLoading ? <Loading /> : corridors.data?.length ? (
          <Table head={['Corridor', 'Operator', 'Origin → Destination', 'Distance', 'Service status', 'Restrictions']}>
            {corridors.data.map(c => (
              <tr key={c.id}><Td><span className="font-medium">{c.name}</span> {c.isSimulated && <SimulatedTag />}</Td><Td>{c.railroadOperator}</Td>
                <Td>{c.origin} → {c.destination}</Td><Td>{number(c.distanceMiles)} mi</Td><Td><Badge value={c.serviceStatus} /></Td><Td>{c.knownRestrictions ?? '-'}</Td></tr>
            ))}
          </Table>
        ) : <EmptyState title="No rail corridors" />}
        {can('manageNetwork') && (
          <form onSubmit={e => { e.preventDefault(); create.mutate() }} className="mt-4 grid gap-2 border-t pt-4 md:grid-cols-6">
            <Input placeholder="Corridor name" required value={f.name} onChange={set('name')} />
            <Input placeholder="Railroad operator" required value={f.railroadOperator} onChange={set('railroadOperator')} />
            <Select aria-label="Origin" value={f.originTerminalId} onChange={set('originTerminalId')}><option value="">Origin...</option>{railTerminals.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}</Select>
            <Select aria-label="Destination" value={f.destinationTerminalId} onChange={set('destinationTerminalId')}><option value="">Destination...</option>{railTerminals.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}</Select>
            <Input placeholder="Distance (mi)" type="number" value={f.distanceMiles} onChange={set('distanceMiles')} />
            <Button type="submit" disabled={create.isPending}>Add corridor</Button>
            {create.error && <span className="text-sm text-red-600 md:col-span-6">{(create.error as Error).message}</span>}
          </form>
        )}
      </Card>
      <Card title="Recorded alternative capacity (rail and truck)" className="mt-4">
        <p className="mb-3 text-xs text-slate-500">The recovery engine only uses capacity recorded here. Unconfirmed capacity is always flagged.</p>
        {offers.data?.length ? (
          <Table head={['Mode', 'Description', 'Corridor / destination', 'Tons', 'Min lot', 'Window', 'Confirmed', 'Source']}>
            {offers.data.map(o => (
              <tr key={o.id}><Td>{o.mode}</Td><Td>{o.description}</Td><Td>{o.railCorridor ?? o.toTerminal ?? '-'}</Td><Td>{tons(o.availableTons)}</Td><Td>{tons(o.minimumLotTons)}</Td>
                <Td>{o.availableFrom.slice(0, 10)} → {o.availableTo.slice(0, 10)}</Td><Td>{o.isConfirmed ? 'Yes' : <span className="text-amber-700">No</span>}</Td>
                <Td>{o.isSimulated ? <SimulatedTag /> : o.source}</Td></tr>
            ))}
          </Table>
        ) : <EmptyState title="No capacity recorded" />}
      </Card>
    </>
  )
}
