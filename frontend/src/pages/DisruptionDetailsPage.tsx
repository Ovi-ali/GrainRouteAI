import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { api, post } from '../api/client'
import type { Severity } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Badge, Button, Card, EmptyState, ErrorState, Loading, Notice, PageHeader, SimulatedTag, Table, Td } from '../components/ui'
import { dateTime, hours, label, tons } from '../lib/format'

interface Details {
  id: string; title: string; type: string; severity: Severity; status: string; startedAt: string; expectedEndAt: string | null
  resolvedAt: string | null; estimatedDelayHours: number; capacityReductionPct: number; source: string; isSimulated: boolean
  sourceTimestamp: string; sourceReference: string | null; ruleCode: string; explanation: string; isPublic: boolean
  segment: { name: string } | null; lockInfo: { name: string; riverMile: number } | null; terminal: { name: string } | null
  affectedShipments: { shipmentId: string; referenceNumber: string; status: string; quantityTons: number; currentRiskLevel: Severity | null;
    currentRiskScore: number | null; commodity: string; affectedTons: number; estimatedDelayHours: number; explanation: string }[]
}

export default function DisruptionDetailsPage() {
  const { id } = useParams()
  const qc = useQueryClient()
  const { can } = useAuth()
  const q = useQuery({ queryKey: ['disruption', id], queryFn: () => api<Details>(`/api/disruptions/${id}`) })
  const resolve = useMutation({ mutationFn: () => post(`/api/disruptions/${id}/resolve`, { reason: 'Resolved by user' }), onSuccess: () => qc.invalidateQueries() })

  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />
  const d = q.data!
  const totalTons = d.affectedShipments.reduce((a, s) => a + s.affectedTons, 0)

  return (
    <>
      <PageHeader title={d.title} subtitle={<span className="inline-flex items-center gap-2"><Badge kind="severity" value={d.severity} /><Badge value={d.status} />{d.isSimulated && <SimulatedTag />}{label(d.type)}</span>}
        actions={can('simulate') && d.status === 'Active' && !d.isPublic && <Button variant="secondary" disabled={resolve.isPending} onClick={() => resolve.mutate()}>Mark resolved</Button>} />
      {resolve.error && <div className="mb-4"><ErrorState error={resolve.error} /></div>}
      <div className="grid gap-4 xl:grid-cols-3">
        <Card title="Why this alert was generated" className="xl:col-span-2">
          <p className="whitespace-pre-line text-sm text-slate-700">{d.explanation}</p>
          <p className="mt-3 text-xs text-slate-500">Rule: <code>{d.ruleCode}</code></p>
        </Card>
        <Card title="Facts and source">
          <dl className="grid grid-cols-2 gap-2 text-sm">
            <dt className="text-slate-500">Location</dt><dd>{d.lockInfo ? `${d.lockInfo.name} (RM ${d.lockInfo.riverMile})` : d.terminal?.name ?? d.segment?.name ?? '-'}</dd>
            <dt className="text-slate-500">Started</dt><dd>{dateTime(d.startedAt)}</dd>
            <dt className="text-slate-500">Expected end</dt><dd>{d.expectedEndAt ? dateTime(d.expectedEndAt) : 'Unknown'}</dd>
            <dt className="text-slate-500">Resolved</dt><dd>{dateTime(d.resolvedAt)}</dd>
            <dt className="text-slate-500">Est. delay</dt><dd>{hours(d.estimatedDelayHours)}</dd>
            <dt className="text-slate-500">Load reduction</dt><dd>{d.capacityReductionPct}%</dd>
            <dt className="text-slate-500">Source</dt><dd>{d.source}</dd>
            <dt className="text-slate-500">Source time</dt><dd>{dateTime(d.sourceTimestamp)}</dd>
          </dl>
          {d.sourceReference && <p className="mt-2 break-all text-xs text-slate-400">Original: {d.sourceReference}</p>}
          {d.isSimulated && <div className="mt-3"><Notice tone="sim">Simulated event - not live waterway information.</Notice></div>}
        </Card>
      </div>
      <Card title={`Affected shipments (${d.affectedShipments.length}, ${tons(totalTons)})`} className="mt-4">
        {d.affectedShipments.length ? (
          <Table head={['Shipment', 'Commodity', 'Tons', 'Status', 'Risk', 'Delay', 'Why affected']}>
            {d.affectedShipments.map(s => (
              <tr key={s.shipmentId}>
                <Td><Link className="font-medium text-emerald-800 hover:underline" to={`/shipments/${s.shipmentId}`}>{s.referenceNumber}</Link></Td>
                <Td>{s.commodity}</Td><Td>{tons(s.affectedTons)}</Td><Td><Badge value={s.status} /></Td>
                <Td><Badge kind="severity" value={s.currentRiskLevel} /> {s.currentRiskScore}</Td><Td>{hours(s.estimatedDelayHours)}</Td>
                <Td className="whitespace-normal text-xs">{s.explanation}</Td>
              </tr>
            ))}
          </Table>
        ) : <EmptyState title="No shipments use this location." />}
      </Card>
    </>
  )
}
