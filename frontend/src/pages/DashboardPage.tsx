import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../api/client'
import type { DisruptionListItem, Kpis, Paged, ShipmentListItem } from '../api/types'
import NetworkMap, { MapLegend, severityColor, type MapData } from '../components/NetworkMap'
import { Badge, Card, EmptyState, ErrorState, Kpi, Loading, Notice, PageHeader, SimulatedTag, Table, Td } from '../components/ui'
import { date, hours, label, money, number, tons } from '../lib/format'

export default function DashboardPage() {
  const kpis = useQuery({ queryKey: ['kpis'], queryFn: () => api<Kpis>('/api/dashboard/kpis'), refetchInterval: 60_000 })
  const map = useQuery({ queryKey: ['map'], queryFn: () => api<MapData>('/api/dashboard/map') })
  const disruptions = useQuery({ queryKey: ['disruptions', 'Active'], queryFn: () => api<DisruptionListItem[]>('/api/disruptions?status=Active') })
  const shipments = useQuery({
    queryKey: ['shipments', 'dashboard'],
    queryFn: () => api<Paged<ShipmentListItem>>('/api/shipments?sort=risk&dir=desc&pageSize=8'),
  })

  if (kpis.isLoading) return <Loading />
  if (kpis.error) return <ErrorState error={kpis.error} onRetry={() => kpis.refetch()} />
  const k = kpis.data!

  const statusData = Object.entries(k.shipmentsByStatus).map(([name, value]) => ({ name: label(name), value }))
  const riskData = ['Low', 'Medium', 'High', 'Critical'].map(l => ({ name: l, value: k.riskDistribution[l] ?? 0 })).filter(d => d.value > 0)

  return (
    <>
      <PageHeader title="Logistics Dashboard" subtitle="Live view of your shipments, disruptions and recovery work." />
      {k.containsSimulatedData && (
        <div className="mb-4"><Notice tone="sim"><strong>Simulated data.</strong> This organization uses demonstration data and simulated disruptions. Nothing here is live operational information.</Notice></div>
      )}

      <div className="grid grid-cols-2 gap-3 md:grid-cols-4 xl:grid-cols-8">
        <Kpi label="Active shipments" value={number(k.activeShipments)} />
        <Kpi label="Shipments at risk" value={number(k.shipmentsAtRisk)} tone={k.shipmentsAtRisk ? 'danger' : 'good'} />
        <Kpi label="Barge disruptions" value={number(k.activeBargeDisruptions)} tone={k.activeBargeDisruptions ? 'warn' : 'default'} />
        <Kpi label="Rail disruptions" value={number(k.activeRailDisruptions)} hint="Rail monitoring: Phase 8" />
        <Kpi label="Delayed grain" value={tons(k.delayedGrainTons)} tone={k.delayedGrainTons ? 'warn' : 'default'} />
        <Kpi label="Financial exposure" value={money(k.estimatedFinancialExposure)} hint="Estimate" tone={k.estimatedFinancialExposure ? 'danger' : 'default'} />
        <Kpi label="Plans to review" value={number(k.pendingRecoveryRecommendations)} tone={k.pendingRecoveryRecommendations ? 'warn' : 'default'} />
        <Kpi label="On-time delivery" value={k.onTimeDeliveryPct == null ? '-' : `${k.onTimeDeliveryPct}%`} hint={`${k.deliveredShipments} delivered`} />
      </div>

      <div className="mt-4 grid gap-4 xl:grid-cols-3">
        <Card title="Transportation map" className="xl:col-span-2" actions={<Link to="/map" className="text-xs text-emerald-800 hover:underline">Open full map</Link>}>
          {map.isLoading ? <Loading /> : map.error ? <ErrorState error={map.error} /> : <><NetworkMap data={map.data!} height={420} /><MapLegend /></>}
        </Card>
        <Card title="Disruption alerts" actions={<Link to="/disruptions" className="text-xs text-emerald-800 hover:underline">All disruptions</Link>}>
          {disruptions.isLoading ? <Loading /> : disruptions.data?.length ? (
            <ul className="space-y-2">
              {disruptions.data.slice(0, 6).map(d => (
                <li key={d.id} className="rounded-md border border-slate-200 p-3" style={{ borderLeft: `4px solid ${severityColor[d.severity]}` }}>
                  <div className="flex items-start justify-between gap-2">
                    <Link to={`/disruptions/${d.id}`} className="text-sm font-medium text-slate-800 hover:underline">{d.title}</Link>
                    <Badge kind="severity" value={d.severity} />
                  </div>
                  <div className="mt-1 flex flex-wrap items-center gap-2 text-xs text-slate-500">
                    {d.isSimulated && <SimulatedTag />}
                    <span>{d.affectedShipments} shipment(s), {tons(d.affectedTons)}</span>
                    <span>delay {hours(d.estimatedDelayHours)}</span>
                  </div>
                </li>
              ))}
            </ul>
          ) : <EmptyState title="No active disruptions">Waterways and terminals are operating normally.</EmptyState>}
        </Card>
      </div>

      <div className="mt-4 grid gap-4 xl:grid-cols-3">
        <Card title="Shipments by risk" className="xl:col-span-2" actions={<Link to="/shipments" className="text-xs text-emerald-800 hover:underline">All shipments</Link>}>
          {shipments.isLoading ? <Loading /> : shipments.data?.items.length ? (
            <Table head={['Shipment', 'Commodity', 'Quantity', 'Route', 'Status', 'Risk', 'Deadline']}>
              {shipments.data.items.map(s => (
                <tr key={s.id} className="hover:bg-slate-50">
                  <Td><Link to={`/shipments/${s.id}`} className="font-medium text-emerald-800 hover:underline">{s.referenceNumber}</Link></Td>
                  <Td>{s.commodity}</Td>
                  <Td>{tons(s.quantityTons)}</Td>
                  <Td className="max-w-[260px] truncate">{s.origin} → {s.destination}</Td>
                  <Td><Badge value={s.status} /></Td>
                  <Td><Badge kind="severity" value={s.riskLevel} /> <span className="text-xs text-slate-400">{s.riskScore ?? ''}</span></Td>
                  <Td>{date(s.deliveryDeadline)}</Td>
                </tr>
              ))}
            </Table>
          ) : <EmptyState title="No shipments yet"><Link to="/shipments/new" className="text-emerald-800 underline">Create a shipment</Link></EmptyState>}
        </Card>
        <div className="space-y-4">
          <Card title="Risk indicators">
            {riskData.length ? (
              <ResponsiveContainer width="100%" height={180}>
                <PieChart>
                  <Pie data={riskData} dataKey="value" nameKey="name" innerRadius={45} outerRadius={75} paddingAngle={2}>
                    {riskData.map(d => <Cell key={d.name} fill={severityColor[d.name]} />)}
                  </Pie>
                  <Tooltip />
                </PieChart>
              </ResponsiveContainer>
            ) : <EmptyState title="No active shipments" />}
            <div className="flex flex-wrap justify-center gap-3 text-xs">{riskData.map(d => <span key={d.name}><Badge kind="severity" value={d.name} /> {d.value}</span>)}</div>
          </Card>
          <Card title="Transportation performance">
            <ResponsiveContainer width="100%" height={180}>
              <BarChart data={statusData} margin={{ left: -20 }}>
                <CartesianGrid strokeDasharray="3 3" vertical={false} />
                <XAxis dataKey="name" tick={{ fontSize: 10 }} interval={0} angle={-25} textAnchor="end" height={50} />
                <YAxis allowDecimals={false} tick={{ fontSize: 11 }} />
                <Tooltip />
                <Bar dataKey="value" name="Shipments" fill="#166534" radius={[3, 3, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </Card>
        </div>
      </div>
      <p className="mt-3 text-xs text-slate-400">Financial exposure method: {k.exposureMethod}</p>
    </>
  )
}
