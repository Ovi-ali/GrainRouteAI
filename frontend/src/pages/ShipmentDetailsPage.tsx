import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, post, put } from '../api/client'
import type { RiskAssessment, Severity, ShipmentStatus } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import NetworkMap, { type MapData } from '../components/NetworkMap'
import { Badge, Button, Card, EmptyState, ErrorState, Field, Input, Loading, Notice, PageHeader, Select, SimulatedTag, Table, Td } from '../components/ui'
import { dateTime, hours, label, money, number, tons } from '../lib/format'

interface ShipmentDetails {
  id: string; referenceNumber: string; customer: { id: string; name: string }; commodity: { id: number; name: string }
  quantityTons: number; origin: { name: string }; destination: { name: string }; mode: string; status: ShipmentStatus
  plannedDepartureAt: string; expectedArrivalAt: string; actualArrivalAt: string | null; deliveryDeadline: string; commitment: string
  commitmentNotes: string | null; transportationCost: number; equipmentReference: string | null; routeDistanceMiles: number
  riskScore: number | null; riskLevel: Severity | null
  route: { sequence: number; id: string; code: string; name: string; lengthMiles: number }[]
  latestRiskAssessment: RiskAssessment | null
  disruptions: { id: string; title: string; type: string; severity: Severity; status: string; isSimulated: boolean; estimatedDelayHours: number; explanation: string }[]
  recommendations: { id: string; status: string; generatedAt: string; decidedAt: string | null; solverStatus: string }[]
  events: { id: string; eventType: string; description: string; occurredAt: string }[]
}

export function RiskPanel({ a }: { a: RiskAssessment }) {
  return (
    <div className="space-y-3">
      <div className="flex items-center gap-4">
        <div className="text-4xl font-bold text-slate-900">{a.score}</div>
        <div>
          <Badge kind="severity" value={a.level} />
          <div className="mt-1 text-xs text-slate-500">Risk score 0-100 · model {a.modelVersion}</div>
        </div>
      </div>
      <dl className="grid grid-cols-2 gap-2 text-sm">
        <dt className="text-slate-500">Predicted arrival</dt><dd>{dateTime(a.predictedArrivalAt)}</dd>
        <dt className="text-slate-500">Estimated delay</dt><dd>{hours(a.estimatedDelayHours)}</dd>
        <dt className="text-slate-500">Affected segment</dt><dd>{a.affectedSegment ?? '-'}</dd>
        <dt className="text-slate-500">Confidence</dt><dd>{a.confidence.level}</dd>
      </dl>
      <p className="text-xs text-slate-500">{a.confidence.note}</p>
      <div>
        <div className="mb-1 text-xs font-semibold uppercase text-slate-500">Why this score</div>
        <ul className="space-y-1">
          {a.factors.map((f, i) => (
            <li key={i} className="flex items-start justify-between gap-3 rounded bg-slate-50 px-2 py-1.5 text-sm">
              <span><span className="font-medium">{f.name}:</span> {f.detail}</span>
              <span className="shrink-0 font-mono text-xs text-slate-600">{f.points > 0 ? `+${f.points}` : '0'}</span>
            </li>
          ))}
        </ul>
      </div>
    </div>
  )
}

export default function ShipmentDetailsPage() {
  const { id } = useParams()
  const qc = useQueryClient()
  const { can } = useAuth()
  const q = useQuery({ queryKey: ['shipment', id], queryFn: () => api<ShipmentDetails>(`/api/shipments/${id}`) })
  const map = useQuery({ queryKey: ['map'], queryFn: () => api<MapData>('/api/dashboard/map') })
  const refresh = () => qc.invalidateQueries()

  const assess = useMutation({ mutationFn: () => post(`/api/shipments/${id}/risk-assessment`), onSuccess: refresh })
  const recover = useMutation({ mutationFn: () => post(`/api/shipments/${id}/recovery`), onSuccess: refresh })
  const [newStatus, setNewStatus] = useState('')
  const [arrival, setArrival] = useState('')
  const status = useMutation({
    mutationFn: () => put(`/api/shipments/${id}/status`, { status: newStatus, actualArrivalAt: arrival ? arrival + ':00Z' : null }),
    onSuccess: () => { setNewStatus(''); refresh() },
  })

  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />
  const s = q.data!
  const pending = s.recommendations.find(r => r.status === 'PendingReview' || r.status === 'NoFeasibleOption')
  const closed = s.status === 'Delivered' || s.status === 'Cancelled'

  return (
    <>
      <PageHeader title={`Shipment ${s.referenceNumber}`}
        subtitle={<>{tons(s.quantityTons)} {s.commodity.name} · {s.origin.name} → {s.destination.name} · {s.mode}</>}
        actions={<>
          {pending && <Link to={`/recovery/${pending.id}`}><Button>Review recovery plan</Button></Link>}
          {can('manageShipments') && !closed && <Button variant="secondary" disabled={assess.isPending} onClick={() => assess.mutate()}>Re-assess risk</Button>}
          {can('manageShipments') && !closed && <Button variant="secondary" disabled={recover.isPending} onClick={() => recover.mutate()}>{recover.isPending ? 'Optimizing...' : 'Run recovery analysis'}</Button>}
        </>} />
      {(assess.error || recover.error || status.error) && <div className="mb-4"><ErrorState error={assess.error ?? recover.error ?? status.error} /></div>}
      {s.status === 'RecoveryRequired' && <div className="mb-4"><Notice tone="warn">This shipment is predicted to miss its delivery deadline. Review the recovery options.</Notice></div>}

      <div className="grid gap-4 xl:grid-cols-3">
        <Card title="Details" className="xl:col-span-2">
          <dl className="grid grid-cols-2 gap-x-6 gap-y-2 text-sm md:grid-cols-4">
            <dt className="text-slate-500">Status</dt><dd><Badge value={s.status} /></dd>
            <dt className="text-slate-500">Risk</dt><dd><Badge kind="severity" value={s.riskLevel} /> <span className="text-xs">{s.riskScore ?? ''}</span></dd>
            <dt className="text-slate-500">Customer</dt><dd>{s.customer.name}</dd>
            <dt className="text-slate-500">Commitment</dt><dd>{s.commitment}{s.commitmentNotes ? ` - ${s.commitmentNotes}` : ''}</dd>
            <dt className="text-slate-500">Planned departure</dt><dd>{dateTime(s.plannedDepartureAt)}</dd>
            <dt className="text-slate-500">Expected arrival</dt><dd>{dateTime(s.expectedArrivalAt)}</dd>
            <dt className="text-slate-500">Delivery deadline</dt><dd className="font-medium">{dateTime(s.deliveryDeadline)}</dd>
            <dt className="text-slate-500">Actual arrival</dt><dd>{dateTime(s.actualArrivalAt)}</dd>
            <dt className="text-slate-500">Transport cost</dt><dd>{money(s.transportationCost)} ({money(s.transportationCost / s.quantityTons)}/t)</dd>
            <dt className="text-slate-500">Equipment</dt><dd>{s.equipmentReference ?? '-'}</dd>
            <dt className="text-slate-500">Route distance</dt><dd>~{number(s.routeDistanceMiles)} miles</dd>
            <dt className="text-slate-500">Route</dt><dd className="col-span-1 md:col-span-1">{s.route.length ? s.route.map(r => r.code).join(' → ') : '-'}</dd>
          </dl>
          {can('manageShipments') && !closed && (
            <div className="mt-4 flex flex-wrap items-end gap-2 border-t pt-4">
              <Field label="Change status">
                <Select value={newStatus} onChange={e => setNewStatus(e.target.value)}>
                  <option value="">Choose...</option>
                  {['Scheduled', 'InTransit', 'Delayed', 'Delivered', 'Cancelled'].map(x => <option key={x} value={x}>{label(x)}</option>)}
                </Select>
              </Field>
              {newStatus === 'Delivered' && <Field label="Actual arrival (UTC)"><Input type="datetime-local" value={arrival} onChange={e => setArrival(e.target.value)} /></Field>}
              <Button variant="secondary" disabled={!newStatus || status.isPending} onClick={() => status.mutate()}>Update</Button>
            </div>
          )}
        </Card>
        <Card title="Shipment risk analysis">
          {s.latestRiskAssessment ? <RiskPanel a={s.latestRiskAssessment} /> : <EmptyState title="Not assessed yet" />}
        </Card>
      </div>

      <div className="mt-4 grid gap-4 xl:grid-cols-3">
        <Card title="Route map" className="xl:col-span-2">
          {map.data ? <NetworkMap data={map.data} height={360} highlightShipmentId={s.id} /> : <Loading />}
        </Card>
        <Card title="Disruptions affecting this shipment">
          {s.disruptions.length ? (
            <ul className="space-y-2">
              {s.disruptions.map(d => (
                <li key={d.id} className="rounded border border-slate-200 p-2 text-sm">
                  <div className="flex items-center justify-between gap-2">
                    <Link className="font-medium hover:underline" to={`/disruptions/${d.id}`}>{d.title}</Link>
                    <Badge kind="severity" value={d.severity} />
                  </div>
                  <div className="mt-1 flex items-center gap-2 text-xs text-slate-500">
                    <Badge value={d.status} />{d.isSimulated && <SimulatedTag />}<span>delay {hours(d.estimatedDelayHours)}</span>
                  </div>
                </li>
              ))}
            </ul>
          ) : <EmptyState title="No disruptions on this route" />}
        </Card>
      </div>

      <div className="mt-4 grid gap-4 xl:grid-cols-2">
        <Card title="Recovery recommendations">
          {s.recommendations.length ? (
            <Table head={['Generated', 'Status', 'Solver', '']}>
              {s.recommendations.map(r => (
                <tr key={r.id}><Td>{dateTime(r.generatedAt)}</Td><Td><Badge value={r.status} /></Td><Td>{r.solverStatus}</Td>
                  <Td><Link className="text-emerald-800 hover:underline" to={`/recovery/${r.id}`}>Open</Link></Td></tr>
              ))}
            </Table>
          ) : <EmptyState title="No recovery analysis yet" />}
        </Card>
        <Card title="Shipment timeline">
          <ol className="max-h-80 space-y-2 overflow-y-auto">
            {s.events.map(e => (
              <li key={e.id} className="border-l-2 border-emerald-700 pl-3 text-sm">
                <div className="text-xs text-slate-400">{dateTime(e.occurredAt)} · {label(e.eventType)}</div>
                <div className="text-slate-700">{e.description}</div>
              </li>
            ))}
          </ol>
        </Card>
      </div>
    </>
  )
}
