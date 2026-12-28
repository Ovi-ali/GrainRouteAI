import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import type { Paged, RiskAssessment, ShipmentListItem } from '../api/types'
import { Badge, Card, EmptyState, ErrorState, Loading, Notice, PageHeader, Table, Td } from '../components/ui'
import { date, tons } from '../lib/format'
import { RiskPanel } from './ShipmentDetailsPage'

export default function RiskAnalysisPage() {
  const list = useQuery({ queryKey: ['shipments', 'risk'], queryFn: () => api<Paged<ShipmentListItem>>('/api/shipments?sort=risk&dir=desc&pageSize=50') })
  const [selected, setSelected] = useState<string | null>(null)
  const active = list.data?.items.filter(s => s.status !== 'Delivered' && s.status !== 'Cancelled') ?? []
  const current = selected ?? active[0]?.id ?? null
  const history = useQuery({
    queryKey: ['risk-history', current], enabled: !!current,
    queryFn: () => api<RiskAssessment[]>(`/api/shipments/${current}/risk-assessments`),
  })

  return (
    <>
      <PageHeader title="Shipment Risk Analysis" subtitle="Risk scores from the transparent rule model (rules-v1). Each point is explained." />
      <div className="mb-4"><Notice>Prediction confidence is <strong>Low</strong> until the model is validated against real delivery outcomes. Machine learning will be introduced when enough reliable history exists.</Notice></div>
      <div className="grid gap-4 xl:grid-cols-5">
        <Card title="Active shipments by risk" className="xl:col-span-3">
          {list.isLoading ? <Loading /> : list.error ? <ErrorState error={list.error} /> : active.length === 0 ? <EmptyState title="No active shipments" /> : (
            <Table head={['Shipment', 'Quantity', 'Status', 'Risk', 'Score', 'Deadline']}>
              {active.map(s => (
                <tr key={s.id} onClick={() => setSelected(s.id)} className={`cursor-pointer hover:bg-slate-50 ${s.id === current ? 'bg-emerald-50' : ''}`}>
                  <Td><Link onClick={e => e.stopPropagation()} className="font-medium text-emerald-800 hover:underline" to={`/shipments/${s.id}`}>{s.referenceNumber}</Link></Td>
                  <Td>{tons(s.quantityTons)}</Td><Td><Badge value={s.status} /></Td><Td><Badge kind="severity" value={s.riskLevel} /></Td>
                  <Td>{s.riskScore ?? '-'}</Td><Td>{date(s.deliveryDeadline)}</Td>
                </tr>
              ))}
            </Table>
          )}
        </Card>
        <Card title="Latest assessment" className="xl:col-span-2">
          {history.isLoading ? <Loading /> : history.data?.length ? <RiskPanel a={history.data[0]} /> : <EmptyState title="Select a shipment" />}
          {history.data && history.data.length > 1 && (
            <p className="mt-3 text-xs text-slate-500">{history.data.length} assessments on record; scores over time: {history.data.slice(0, 8).map(h => h.score).reverse().join(' → ')}</p>
          )}
        </Card>
      </div>
    </>
  )
}
