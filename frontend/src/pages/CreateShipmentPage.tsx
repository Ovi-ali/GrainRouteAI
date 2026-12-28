import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { ApiError, api, post } from '../api/client'
import type { Terminal } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Button, Card, Field, Input, Notice, PageHeader, Select, TextArea } from '../components/ui'

interface Customer { id: string; name: string }

const toLocalInput = (d: Date) => d.toISOString().slice(0, 16)
const addDays = (n: number) => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); d.setUTCHours(8, 0, 0, 0); return d }

export interface ShipmentForm {
  customerId: string; commodityId: string; quantityTons: string; originTerminalId: string; destinationTerminalId: string
  mode: string; plannedDepartureAt: string; expectedArrivalAt: string; deliveryDeadline: string; commitment: string
  commitmentNotes: string; transportationCost: string; equipmentReference: string; status: string
}

/** Client-side checks (the API repeats them). Returns field -> message. */
// eslint-disable-next-line react-refresh/only-export-components
export function validateShipment(f: ShipmentForm): Record<string, string> {
  const e: Record<string, string> = {}
  if (!f.customerId) e.customerId = 'Choose a customer.'
  if (!f.commodityId) e.commodityId = 'Choose a commodity.'
  const q = Number(f.quantityTons)
  if (!f.quantityTons || Number.isNaN(q) || q <= 0) e.quantityTons = 'Quantity must be greater than zero.'
  if (!f.originTerminalId) e.originTerminalId = 'Choose an origin.'
  if (!f.destinationTerminalId) e.destinationTerminalId = 'Choose a destination.'
  if (f.originTerminalId && f.originTerminalId === f.destinationTerminalId) e.destinationTerminalId = 'Destination must differ from origin.'
  if (f.expectedArrivalAt <= f.plannedDepartureAt) e.expectedArrivalAt = 'Arrival must be after departure.'
  if (f.deliveryDeadline <= f.plannedDepartureAt) e.deliveryDeadline = 'Deadline must be after departure.'
  const c = Number(f.transportationCost)
  if (f.transportationCost === '' || Number.isNaN(c) || c < 0) e.transportationCost = 'Enter the planned cost (0 or more).'
  return e
}

export default function CreateShipmentPage() {
  const navigate = useNavigate()
  const qc = useQueryClient()
  const { can } = useAuth()
  const customers = useQuery({ queryKey: ['customers'], queryFn: () => api<Customer[]>('/api/customers') })
  const terminals = useQuery({ queryKey: ['terminals'], queryFn: () => api<Terminal[]>('/api/network/terminals') })
  const commodities = useQuery({ queryKey: ['commodities'], queryFn: () => api<{ id: number; name: string }[]>('/api/commodities') })

  const [f, setF] = useState<ShipmentForm>({
    customerId: '', commodityId: '1', quantityTons: '', originTerminalId: '', destinationTerminalId: '', mode: 'Barge',
    plannedDepartureAt: toLocalInput(addDays(3)), expectedArrivalAt: toLocalInput(addDays(16)), deliveryDeadline: toLocalInput(addDays(17)),
    commitment: 'Flexible', commitmentNotes: '', transportationCost: '', equipmentReference: '', status: 'Scheduled',
  })
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [serverError, setServerError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [newCustomer, setNewCustomer] = useState('')

  const set = (k: keyof ShipmentForm) => (e: { target: { value: string } }) => setF(prev => ({ ...prev, [k]: e.target.value }))

  const addCustomer = async () => {
    if (!newCustomer.trim()) return
    try {
      const c = await post<Customer>('/api/customers', { name: newCustomer.trim() })
      await qc.invalidateQueries({ queryKey: ['customers'] })
      setF(prev => ({ ...prev, customerId: c.id }))
      setNewCustomer('')
    } catch (e) {
      setServerError(e instanceof Error ? e.message : 'Could not create customer.')
    }
  }

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setServerError(null)
    const v = validateShipment(f)
    setErrors(v)
    if (Object.keys(v).length) return
    setBusy(true)
    try {
      const res = await post<{ id: string }>('/api/shipments', {
        ...f, commodityId: Number(f.commodityId), quantityTons: Number(f.quantityTons), transportationCost: Number(f.transportationCost),
        plannedDepartureAt: f.plannedDepartureAt + ':00Z', expectedArrivalAt: f.expectedArrivalAt + ':00Z', deliveryDeadline: f.deliveryDeadline + ':00Z',
        equipmentReference: f.equipmentReference || null, commitmentNotes: f.commitmentNotes || null,
      })
      await qc.invalidateQueries()
      navigate(`/shipments/${res.id}`)
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length) {
        setErrors(Object.fromEntries(Object.entries(err.fieldErrors).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v.join(' ')])))
      }
      setServerError(err instanceof Error ? err.message : 'Could not create shipment.')
    } finally {
      setBusy(false)
    }
  }

  if (!can('manageShipments')) return <Notice tone="warn">Your role cannot create shipments.</Notice>
  const bargeTerminals = terminals.data ?? []

  return (
    <>
      <PageHeader title="Create Shipment" subtitle="Times are in UTC. Barge shipments get a river route automatically." />
      <form onSubmit={submit} noValidate className="grid gap-4 xl:grid-cols-3">
        <Card title="Shipment" className="xl:col-span-2">
          <div className="grid gap-4 md:grid-cols-2">
            <Field label="Customer" error={errors.customerId}>
              <Select value={f.customerId} onChange={set('customerId')}>
                <option value="">Select customer...</option>
                {customers.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
              </Select>
            </Field>
            <Field label="Or add a new customer">
              <div className="flex gap-2">
                <Input value={newCustomer} onChange={e => setNewCustomer(e.target.value)} placeholder="Customer name" />
                <Button type="button" variant="secondary" onClick={addCustomer}>Add</Button>
              </div>
            </Field>
            <Field label="Commodity" error={errors.commodityId}>
              <Select value={f.commodityId} onChange={set('commodityId')}>
                {commodities.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
              </Select>
            </Field>
            <Field label="Quantity (metric tons)" error={errors.quantityTons}>
              <Input type="number" min="0" step="0.001" value={f.quantityTons} onChange={set('quantityTons')} />
            </Field>
            <Field label="Origin terminal" error={errors.originTerminalId}>
              <Select value={f.originTerminalId} onChange={set('originTerminalId')}>
                <option value="">Select origin...</option>
                {bargeTerminals.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
              </Select>
            </Field>
            <Field label="Destination terminal" error={errors.destinationTerminalId}>
              <Select value={f.destinationTerminalId} onChange={set('destinationTerminalId')}>
                <option value="">Select destination...</option>
                {bargeTerminals.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
              </Select>
            </Field>
            <Field label="Transportation mode">
              <Select value={f.mode} onChange={set('mode')}>
                {['Barge', 'Rail', 'Truck', 'Multimodal'].map(m => <option key={m}>{m}</option>)}
              </Select>
            </Field>
            <Field label="Initial status">
              <Select value={f.status} onChange={set('status')}>
                <option value="Planned">Planned</option><option value="Scheduled">Scheduled</option><option value="InTransit">In Transit</option>
              </Select>
            </Field>
            <Field label="Planned departure (UTC)"><Input type="datetime-local" value={f.plannedDepartureAt} onChange={set('plannedDepartureAt')} /></Field>
            <Field label="Expected arrival (UTC)" error={errors.expectedArrivalAt}><Input type="datetime-local" value={f.expectedArrivalAt} onChange={set('expectedArrivalAt')} /></Field>
            <Field label="Equipment reference" hint="Vessel, barge tow, railcar or truck reference"><Input value={f.equipmentReference} onChange={set('equipmentReference')} /></Field>
            <Field label="Planned transportation cost (USD, total)" error={errors.transportationCost}>
              <Input type="number" min="0" step="0.01" value={f.transportationCost} onChange={set('transportationCost')} />
            </Field>
          </div>
        </Card>
        <Card title="Customer delivery commitment">
          <div className="space-y-4">
            <Field label="Delivery deadline (UTC)" error={errors.deliveryDeadline}><Input type="datetime-local" value={f.deliveryDeadline} onChange={set('deliveryDeadline')} /></Field>
            <Field label="Commitment type" hint="Hard = contractual; late recovery options are not allowed.">
              <Select value={f.commitment} onChange={set('commitment')}>
                <option value="Flexible">Flexible (late delivery costs a penalty)</option>
                <option value="Hard">Hard (contractual deadline)</option>
              </Select>
            </Field>
            <Field label="Commitment notes"><TextArea rows={3} value={f.commitmentNotes} onChange={set('commitmentNotes')} /></Field>
            {serverError && <p role="alert" className="text-sm text-red-600">{serverError}</p>}
            <div className="flex gap-2">
              <Button type="submit" disabled={busy}>{busy ? 'Saving...' : 'Create shipment'}</Button>
              <Button type="button" variant="secondary" onClick={() => navigate('/shipments')}>Cancel</Button>
            </div>
          </div>
        </Card>
      </form>
    </>
  )
}
