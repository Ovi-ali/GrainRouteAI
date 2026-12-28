import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../api/client'
import type { Terminal } from '../api/types'
import { Card, EmptyState, ErrorState, Field, Input, Kpi, Loading, PageHeader, Select, Table, Td } from '../components/ui'
import { dateTime, label, money, money2, number, tons } from '../lib/format'

interface Summary {
  totalShipments: number; totalDisruptedShipments: number; delayedGrainTons: number; averageDeliveredDelayHours: number | null
  additionalTransportationExpenditure: number; approvedRecoveryCost: number; transportationCostPerTon: number
  onTimeDeliveryPct: number | null; disruptionFrequency: { type: string; count: number }[]; recommendationAcceptancePct: number | null
  recommendationsDecided: number; actualVsPredicted: { referenceNumber: string; actualArrivalAt: string; predictedArrivalAt: string; errorHours: number }[]
  byCommodity: { commodity: string; tons: number; shipments: number }[]; byMode: { mode: string; tons: number; costPerTon: number }[]
}

const iso = (d: Date) => d.toISOString().slice(0, 10)

export default function AnalyticsPage() {
  const [from, setFrom] = useState(iso(new Date(Date.now() - 90 * 864e5)))
  const [to, setTo] = useState(iso(new Date(Date.now() + 60 * 864e5)))
  const [customerId, setCustomerId] = useState('')
  const [commodityId, setCommodityId] = useState('')
  const [mode, setMode] = useState('')
  const [destination, setDestination] = useState('')
  const params = new URLSearchParams({ from, to })
  if (customerId) params.set('customerId', customerId)
  if (commodityId) params.set('commodityId', commodityId)
  if (mode) params.set('mode', mode)
  if (destination) params.set('destinationTerminalId', destination)

  const q = useQuery({ queryKey: ['analytics', params.toString()], queryFn: () => api<Summary>(`/api/analytics/summary?${params}`) })
  const customers = useQuery({ queryKey: ['customers'], queryFn: () => api<{ id: string; name: string }[]>('/api/customers') })
  const commodities = useQuery({ queryKey: ['commodities'], queryFn: () => api<{ id: number; name: string }[]>('/api/commodities') })
  const terminals = useQuery({ queryKey: ['terminals'], queryFn: () => api<Terminal[]>('/api/network/terminals') })

  return (
    <>
      <PageHeader title="Analytics and Reports" subtitle="Performance, disruption and recovery metrics computed from your recorded data." />
      <Card className="mb-4">
        <div className="grid gap-3 md:grid-cols-6">
          <Field label="From"><Input type="date" value={from} onChange={e => setFrom(e.target.value)} /></Field>
          <Field label="To"><Input type="date" value={to} onChange={e => setTo(e.target.value)} /></Field>
          <Field label="Customer"><Select value={customerId} onChange={e => setCustomerId(e.target.value)}><option value="">All</option>{customers.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</Select></Field>
          <Field label="Commodity"><Select value={commodityId} onChange={e => setCommodityId(e.target.value)}><option value="">All</option>{commodities.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</Select></Field>
          <Field label="Mode"><Select value={mode} onChange={e => setMode(e.target.value)}><option value="">All</option>{['Barge', 'Rail', 'Truck', 'Multimodal'].map(m => <option key={m}>{m}</option>)}</Select></Field>
          <Field label="Route (destination)"><Select value={destination} onChange={e => setDestination(e.target.value)}><option value="">All</option>{terminals.data?.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}</Select></Field>
        </div>
      </Card>
      {q.isLoading ? <Loading /> : q.error ? <ErrorState error={q.error} /> : <Report s={q.data!} />}
    </>
  )
}

function Report({ s }: { s: Summary }) {
  return (
    <>
      <div className="grid grid-cols-2 gap-3 md:grid-cols-5">
        <Kpi label="Shipments" value={number(s.totalShipments)} />
        <Kpi label="Disrupted shipments" value={number(s.totalDisruptedShipments)} tone={s.totalDisruptedShipments ? 'warn' : 'default'} />
        <Kpi label="Delayed grain volume" value={tons(s.delayedGrainTons)} />
        <Kpi label="Avg delivered delay" value={s.averageDeliveredDelayHours == null ? '-' : `${s.averageDeliveredDelayHours} h`} />
        <Kpi label="On-time delivery" value={s.onTimeDeliveryPct == null ? '-' : `${s.onTimeDeliveryPct}%`} />
        <Kpi label="Cost per ton" value={money2(s.transportationCostPerTon)} />
        <Kpi label="Additional expenditure" value={money(s.additionalTransportationExpenditure)} hint="Approved plans vs original" />
        <Kpi label="Approved recovery cost" value={money(s.approvedRecoveryCost)} />
        <Kpi label="Recommendation acceptance" value={s.recommendationAcceptancePct == null ? '-' : `${s.recommendationAcceptancePct}%`} hint={`${s.recommendationsDecided} decided`} />
        <Kpi label="Disruptions" value={number(s.disruptionFrequency.reduce((a, d) => a + d.count, 0))} />
      </div>
      <div className="mt-4 grid gap-4 xl:grid-cols-3">
        <Card title="Disruption frequency by type">
          {s.disruptionFrequency.length ? (
            <ResponsiveContainer width="100%" height={240}>
              <BarChart data={s.disruptionFrequency.map(d => ({ name: label(d.type), count: d.count }))}>
                <CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" tick={{ fontSize: 11 }} /><YAxis allowDecimals={false} />
                <Tooltip /><Bar dataKey="count" name="Disruptions" fill="#b45309" radius={[3, 3, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          ) : <EmptyState title="No disruptions in this period" />}
        </Card>
        <Card title="Volume by commodity">
          <ResponsiveContainer width="100%" height={240}>
            <BarChart data={s.byCommodity}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="commodity" /><YAxis tickFormatter={v => `${Math.round(Number(v) / 1000)}k`} />
              <Tooltip formatter={v => tons(Number(v))} /><Bar dataKey="tons" name="Tons" fill="#166534" radius={[3, 3, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </Card>
        <Card title="Cost per ton by mode">
          <Table head={['Mode', 'Tons', 'Cost / t']}>
            {s.byMode.map(m => <tr key={m.mode}><Td>{m.mode}</Td><Td>{tons(m.tons)}</Td><Td>{money2(m.costPerTon)}</Td></tr>)}
          </Table>
        </Card>
      </div>
      <Card title="Actual versus predicted arrival (delivered shipments)" className="mt-4">
        {s.actualVsPredicted.length ? (
          <Table head={['Shipment', 'Predicted arrival', 'Actual arrival', 'Error']}>
            {s.actualVsPredicted.map(a => (
              <tr key={a.referenceNumber}><Td>{a.referenceNumber}</Td><Td>{dateTime(a.predictedArrivalAt)}</Td><Td>{dateTime(a.actualArrivalAt)}</Td>
                <Td className={Math.abs(a.errorHours) > 24 ? 'text-red-700' : ''}>{a.errorHours > 0 ? '+' : ''}{a.errorHours} h</Td></tr>
            ))}
          </Table>
        ) : <EmptyState title="No delivered shipments in this period" />}
        <p className="mt-2 text-xs text-slate-500">This comparison is how the risk model will be validated before any accuracy is claimed.</p>
      </Card>
    </>
  )
}
