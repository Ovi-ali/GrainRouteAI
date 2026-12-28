import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import type { Paged, ShipmentListItem } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Badge, Button, Card, EmptyState, ErrorState, Input, Loading, PageHeader, Select, Table, Td } from '../components/ui'
import { date, label, money, tons } from '../lib/format'

const statuses = ['Planned', 'Scheduled', 'InTransit', 'AtRisk', 'Delayed', 'RecoveryRequired', 'Delivered', 'Cancelled']
const modes = ['Barge', 'Rail', 'Truck', 'Multimodal']

export default function ShipmentsPage() {
  const { can } = useAuth()
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [mode, setMode] = useState('')
  const [commodityId, setCommodityId] = useState('')
  const [sort, setSort] = useState('deadline')
  const [dir, setDir] = useState<'asc' | 'desc'>('asc')
  const [page, setPage] = useState(1)
  const pageSize = 15

  const params = new URLSearchParams({ sort, dir, page: String(page), pageSize: String(pageSize) })
  if (search) params.set('search', search)
  if (status) params.set('status', status)
  if (mode) params.set('mode', mode)
  if (commodityId) params.set('commodityId', commodityId)

  const q = useQuery({
    queryKey: ['shipments', params.toString()],
    queryFn: () => api<Paged<ShipmentListItem>>(`/api/shipments?${params}`),
    placeholderData: keepPreviousData,
  })
  const commodities = useQuery({ queryKey: ['commodities'], queryFn: () => api<{ id: number; name: string }[]>('/api/commodities') })

  const sortBy = (key: string) => {
    if (sort === key) setDir(d => (d === 'asc' ? 'desc' : 'asc'))
    else { setSort(key); setDir('asc') }
    setPage(1)
  }
  const SortHead = ({ k, children }: { k: string; children: string }) => (
    <button className="inline-flex items-center gap-1 uppercase" onClick={() => sortBy(k)}>
      {children}{sort === k ? (dir === 'asc' ? ' ▲' : ' ▼') : ''}
    </button>
  )
  const totalPages = q.data ? Math.max(1, Math.ceil(q.data.totalCount / pageSize)) : 1

  return (
    <>
      <PageHeader title="Shipments" subtitle="Search, filter and open any shipment."
        actions={can('manageShipments') && <Link to="/shipments/new"><Button>New shipment</Button></Link>} />
      <Card>
        <div className="mb-4 grid gap-2 md:grid-cols-5">
          <Input placeholder="Search reference, customer, terminal..." aria-label="Search" value={search}
            onChange={e => { setSearch(e.target.value); setPage(1) }} className="md:col-span-2" />
          <Select aria-label="Status" value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
            <option value="">All statuses</option>
            {statuses.map(s => <option key={s} value={s}>{label(s)}</option>)}
          </Select>
          <Select aria-label="Mode" value={mode} onChange={e => { setMode(e.target.value); setPage(1) }}>
            <option value="">All modes</option>
            {modes.map(m => <option key={m}>{m}</option>)}
          </Select>
          <Select aria-label="Commodity" value={commodityId} onChange={e => { setCommodityId(e.target.value); setPage(1) }}>
            <option value="">All commodities</option>
            {commodities.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
          </Select>
        </div>

        {q.isLoading ? <Loading /> : q.error ? <ErrorState error={q.error} onRetry={() => q.refetch()} /> : q.data!.items.length === 0 ? (
          <EmptyState title="No shipments match these filters." />
        ) : (
          <>
            <Table head={[<SortHead k="reference">Reference</SortHead>, 'Customer', 'Commodity', <SortHead k="quantity">Quantity</SortHead>,
              'Origin → Destination', 'Mode', <SortHead k="status">Status</SortHead>, <SortHead k="risk">Risk</SortHead>,
              <SortHead k="departure">Departure</SortHead>, <SortHead k="deadline">Deadline</SortHead>, 'Cost']}>
              {q.data!.items.map(s => (
                <tr key={s.id} className="hover:bg-slate-50">
                  <Td><Link className="font-medium text-emerald-800 hover:underline" to={`/shipments/${s.id}`}>{s.referenceNumber}</Link></Td>
                  <Td>{s.customer}</Td>
                  <Td>{s.commodity}</Td>
                  <Td>{tons(s.quantityTons)}</Td>
                  <Td className="max-w-[280px] truncate">{s.origin} → {s.destination}</Td>
                  <Td>{s.mode}</Td>
                  <Td><Badge value={s.status} /></Td>
                  <Td><Badge kind="severity" value={s.riskLevel} /></Td>
                  <Td>{date(s.plannedDepartureAt)}</Td>
                  <Td>{date(s.deliveryDeadline)}{s.commitment === 'Hard' && <span className="ml-1 text-xs font-semibold text-red-700">HARD</span>}</Td>
                  <Td>{money(s.transportationCost)}</Td>
                </tr>
              ))}
            </Table>
            <div className="mt-3 flex items-center justify-between text-sm text-slate-600">
              <span>{q.data!.totalCount} shipment(s)</span>
              <div className="flex items-center gap-2">
                <Button variant="secondary" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Previous</Button>
                <span>Page {page} of {totalPages}</span>
                <Button variant="secondary" disabled={page >= totalPages} onClick={() => setPage(p => p + 1)}>Next</Button>
              </div>
            </div>
          </>
        )}
      </Card>
    </>
  )
}
