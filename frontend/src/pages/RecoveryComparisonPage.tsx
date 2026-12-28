import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api, post } from '../api/client'
import type { Recommendation, Scenario } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Badge, Button, Card, EmptyState, ErrorState, Field, Loading, Notice, PageHeader, TextArea } from '../components/ui'
import { dateTime, hours, label, money, money2, tons } from '../lib/format'

/** Works for /recovery/:recommendationId and for /shipments/:id/recovery (latest plan of that shipment). */
export default function RecoveryComparisonPage() {
  const params = useParams()
  const shipmentRecs = useQuery({
    queryKey: ['shipment', params.id], enabled: !params.recommendationId && !!params.id,
    queryFn: () => api<{ recommendations: { id: string; status: string }[] }>(`/api/shipments/${params.id}`),
  })
  const recId = params.recommendationId
    ?? shipmentRecs.data?.recommendations.find(r => r.status !== 'Superseded')?.id
  if (!params.recommendationId && shipmentRecs.isLoading) return <Loading />
  if (!recId) return <EmptyState title="No recovery recommendation for this shipment yet." />
  return <Comparison id={recId} />
}

function Comparison({ id }: { id: string }) {
  const qc = useQueryClient()
  const { can } = useAuth()
  const q = useQuery({ queryKey: ['recommendation', id], queryFn: () => api<Recommendation>(`/api/recovery/${id}`) })
  const [selected, setSelected] = useState<string | null>(null)
  const [comment, setComment] = useState('')
  const [confirming, setConfirming] = useState<'approve' | 'reject' | null>(null)

  const decide = useMutation({
    mutationFn: (approve: boolean) => post(`/api/recovery/${id}/${approve ? 'approve' : 'reject'}`,
      { scenarioId: approve ? (selected ?? q.data?.recommendedScenarioId) : null, comment: comment || null }),
    onSuccess: () => { setConfirming(null); qc.invalidateQueries() },
  })

  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />
  const r = q.data!
  const s = r.shipment
  const chosenId = selected ?? r.recommendedScenarioId
  const chosen = r.scenarios.find(x => x.id === chosenId)
  const feasible = r.scenarios.filter(x => x.isFeasible)
  const chart = feasible.map(x => ({
    name: x.name.length > 28 ? x.name.slice(0, 26) + '…' : x.name,
    Transport: x.transportCost, Transshipment: x.transshipmentCost, Handling: x.handlingCost, Storage: x.storageCost, 'Delay penalty': x.delayPenalty,
  }))
  const pending = r.status === 'PendingReview'

  return (
    <>
      <PageHeader title="Recovery Scenario Comparison"
        subtitle={<>Shipment <Link className="text-emerald-800 underline" to={`/shipments/${s.id}`}>{s.referenceNumber}</Link> · {tons(s.quantityTons)} {s.commodity} ·
          deadline {dateTime(s.deliveryDeadline)} ({s.commitment}) · original cost {money(s.transportationCost)}</>}
        actions={<Badge value={r.status} />} />

      {r.status === 'NoFeasibleOption' && <div className="mb-4"><Notice tone="warn"><strong>No feasible recovery option.</strong> No recorded option can move the full quantity within the rules. See the reasons below; add capacity offers or relax constraints in Settings, then run the analysis again.</Notice></div>}
      {r.decidedAt && <div className="mb-4"><Notice>{label(r.status)} by {r.decidedBy} on {dateTime(r.decidedAt)}{r.decisionComment ? ` - "${r.decisionComment}"` : ''}. Carrier bookings must be confirmed by the dispatcher; nothing is executed automatically.</Notice></div>}

      <Card title="Optimizer explanation">
        <ul className="list-disc space-y-1 pl-5 text-sm text-slate-700">{r.explanation.map((e, i) => <li key={i}>{e}</li>)}</ul>
        <p className="mt-2 text-xs text-slate-400">Solver status: {r.solverStatus} · generated {dateTime(r.generatedAt)} · costs use your organization's rate and penalty settings (stored with this plan for reproducibility).</p>
      </Card>

      <div className="mt-4 grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        {r.scenarios.map(x => <ScenarioCard key={x.id} x={x} selected={x.id === chosenId} onSelect={pending && x.isFeasible ? () => setSelected(x.id) : undefined} deadline={s.deliveryDeadline} />)}
      </div>

      {feasible.length > 0 && (
        <Card title="Cost breakdown of feasible scenarios" className="mt-4">
          <ResponsiveContainer width="100%" height={300}>
            <BarChart data={chart} margin={{ left: 20 }}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} />
              <XAxis dataKey="name" tick={{ fontSize: 11 }} />
              <YAxis tickFormatter={v => `$${Math.round(Number(v) / 1000)}k`} tick={{ fontSize: 11 }} />
              <Tooltip formatter={v => money(Number(v))} />
              <Legend />
              <Bar dataKey="Transport" stackId="a" fill="#166534" />
              <Bar dataKey="Transshipment" stackId="a" fill="#0f766e" />
              <Bar dataKey="Handling" stackId="a" fill="#65a30d" />
              <Bar dataKey="Storage" stackId="a" fill="#ca8a04" />
              <Bar dataKey="Delay penalty" stackId="a" fill="#dc2626" />
            </BarChart>
          </ResponsiveContainer>
        </Card>
      )}

      {pending && can('approveRecovery') && (
        <Card title="Decision" className="mt-4">
          <div className="grid gap-4 md:grid-cols-2">
            <div className="text-sm text-slate-700">
              <p>Selected: <strong>{chosen?.name ?? '-'}</strong></p>
              {chosen && <p className="mt-1">Total {money2(chosen.totalCost)} ({chosen.additionalCostVsOriginal >= 0 ? '+' : ''}{money(chosen.additionalCostVsOriginal)} vs original), delivery {dateTime(chosen.expectedDeliveryAt)}.</p>}
              {chosen && !chosen.capacityConfirmed && <p className="mt-2 text-amber-700">Some capacity in this plan is NOT confirmed. Confirm with the carrier before booking.</p>}
              <p className="mt-2 text-xs text-slate-500">Approving updates the shipment plan in GrainRoute and records your decision. It does not book carriers.</p>
            </div>
            <div className="space-y-3">
              <Field label="Comment (optional)"><TextArea rows={2} value={comment} onChange={e => setComment(e.target.value)} /></Field>
              {confirming ? (
                <div className="flex items-center gap-2">
                  <span className="text-sm">Confirm {confirming}?</span>
                  <Button variant={confirming === 'approve' ? 'primary' : 'danger'} disabled={decide.isPending} onClick={() => decide.mutate(confirming === 'approve')}>Yes, {confirming}</Button>
                  <Button variant="secondary" onClick={() => setConfirming(null)}>Cancel</Button>
                </div>
              ) : (
                <div className="flex gap-2">
                  <Button disabled={!chosen?.isFeasible} onClick={() => setConfirming('approve')}>Approve selected plan</Button>
                  <Button variant="secondary" onClick={() => setConfirming('reject')}>Reject recommendation</Button>
                </div>
              )}
              {decide.error && <ErrorState error={decide.error} />}
            </div>
          </div>
        </Card>
      )}
    </>
  )
}

function ScenarioCard({ x, selected, onSelect, deadline }: { x: Scenario; selected: boolean; onSelect?: () => void; deadline: string }) {
  return (
    <div onClick={onSelect} role={onSelect ? 'button' : undefined} tabIndex={onSelect ? 0 : undefined}
      onKeyDown={e => { if (onSelect && (e.key === 'Enter' || e.key === ' ')) onSelect() }}
      className={`rounded-lg border bg-white p-4 shadow-sm ${selected ? 'border-emerald-600 ring-2 ring-emerald-600' : 'border-slate-200'} ${onSelect ? 'cursor-pointer hover:border-emerald-400' : ''} ${x.isFeasible ? '' : 'opacity-75'}`}>
      <div className="flex items-start justify-between gap-2">
        <div>
          <div className="text-xs text-slate-400">#{x.rank} · {label(x.kind)}</div>
          <h3 className="text-sm font-semibold text-slate-900">{x.name}</h3>
        </div>
        <div className="flex flex-col items-end gap-1">
          {x.isRecommended && <span className="rounded bg-emerald-800 px-2 py-0.5 text-[11px] font-semibold text-white">RECOMMENDED</span>}
          <span className={`rounded px-2 py-0.5 text-[11px] font-semibold ${x.isFeasible ? 'bg-emerald-50 text-emerald-800' : 'bg-red-50 text-red-700'}`}>{x.isFeasible ? 'Feasible' : 'Not feasible alone'}</span>
        </div>
      </div>
      {x.isFeasible ? (
        <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
          <dt className="text-slate-500">Total cost</dt><dd className="font-semibold">{money(x.totalCost)}</dd>
          <dt className="text-slate-500">Vs original</dt><dd className={x.additionalCostVsOriginal > 0 ? 'text-red-700' : 'text-emerald-700'}>{x.additionalCostVsOriginal >= 0 ? '+' : ''}{money(x.additionalCostVsOriginal)}</dd>
          <dt className="text-slate-500">Delivery</dt><dd>{dateTime(x.expectedDeliveryAt)}</dd>
          <dt className="text-slate-500">Delay</dt><dd>{hours(x.estimatedDelayHours)}</dd>
          <dt className="text-slate-500">Deadline</dt><dd className={x.meetsDeadline ? 'text-emerald-700' : 'text-red-700'}>{x.meetsDeadline ? 'Met' : `Missed (${dateTime(deadline).slice(0, 10)})`}</dd>
          <dt className="text-slate-500">Capacity</dt><dd>{x.capacityConfirmed ? 'Confirmed' : <span className="text-amber-700">Not confirmed</span>}</dd>
          <dt className="text-slate-500">Transport</dt><dd>{money(x.transportCost)}</dd>
          <dt className="text-slate-500">Transship / handling</dt><dd>{money(x.transshipmentCost + x.handlingCost)}</dd>
          <dt className="text-slate-500">Storage</dt><dd>{money(x.storageCost)}</dd>
          <dt className="text-slate-500">Delay penalty</dt><dd>{money(x.delayPenalty)}</dd>
        </dl>
      ) : <p className="mt-3 text-sm text-red-700">{x.feasibilityNotes}</p>}
      {x.allocations.filter(a => a.tons > 0).length > 1 && (
        <div className="mt-3 border-t pt-2">
          <div className="text-xs font-semibold uppercase text-slate-500">Quantity split</div>
          {x.allocations.filter(a => a.tons > 0).map(a => (
            <div key={a.optionId} className="flex justify-between text-xs"><span className="truncate pr-2">{a.name}</span><span className="shrink-0">{tons(a.tons)}{a.capacityConfirmed ? '' : ' *'}</span></div>
          ))}
        </div>
      )}
      <p className="mt-3 whitespace-pre-line text-xs text-slate-500">{x.explanation}</p>
      {x.isFeasible && x.feasibilityNotes && x.feasibilityNotes !== 'Feasible on its own.' && <p className="mt-1 text-xs text-amber-700">{x.feasibilityNotes}</p>}
    </div>
  )
}
