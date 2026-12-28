import { CircleMarker, MapContainer, Polyline, Popup, TileLayer, Tooltip } from 'react-leaflet'
import { Link } from 'react-router-dom'
import type { RiskLevel, Severity, Terminal } from '../api/types'
import { label, tons } from '../lib/format'

export interface MapData {
  segments: { id: string; code: string; name: string; currentStageFt: number | null; stageIsSimulated: boolean; coordinates: [number, number][]; worstSeverity: Severity | null; disruption: string | null }[]
  locks: { id: string; name: string; riverMile: number; status: string; location: [number, number] | null; disruption: string | null; severity: Severity | null }[]
  terminals: Terminal[]
  facilities: { id: string; name: string; location: [number, number] | null; availableCapacityTons: number; isSimulated: boolean }[]
  shipments: { id: string; referenceNumber: string; status: string; mode: string; quantityTons: number; currentRiskLevel: RiskLevel | null; origin: [number, number] | null; destination: [number, number] | null; segmentIds: string[] }[]
}

export const severityColor: Record<string, string> = { Low: '#64748b', Medium: '#d97706', High: '#ea580c', Critical: '#dc2626' }
const riskColor = (r: RiskLevel | null) => (r ? severityColor[r] : '#0369a1')

/**
 * Transportation map. Segment geometry and positions are approximate (demo network).
 * highlightShipmentId draws one shipment's route on top.
 */
export default function NetworkMap({ data, height = 520, highlightShipmentId }: { data: MapData; height?: number; highlightShipmentId?: string }) {
  const segById = new Map(data.segments.map(s => [s.id, s]))
  const shipments = highlightShipmentId ? data.shipments.filter(s => s.id === highlightShipmentId) : data.shipments

  return (
    <div style={{ height }} className="overflow-hidden rounded-lg border border-slate-200">
      <MapContainer center={[35.5, -90.2]} zoom={5} style={{ height: '100%', width: '100%' }} scrollWheelZoom>
        <TileLayer attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
          url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png" />

        {data.segments.map(s => (
          <Polyline key={s.id} positions={s.coordinates}
            pathOptions={{ color: s.worstSeverity ? severityColor[s.worstSeverity] : '#2563eb', weight: s.worstSeverity ? 7 : 5, opacity: 0.8 }}>
            <Tooltip sticky>
              <strong>{s.name}</strong><br />
              Stage: {s.currentStageFt ?? '-'} ft{s.stageIsSimulated ? ' (simulated)' : ''}
              {s.disruption && <><br />{s.disruption}</>}
            </Tooltip>
          </Polyline>
        ))}

        {shipments.map(s => {
          const route = s.segmentIds.flatMap(id => segById.get(id)?.coordinates ?? [])
          const line = route.length ? route : s.origin && s.destination ? [s.origin, s.destination] : []
          return line.length ? (
            <Polyline key={`r-${s.id}`} positions={line}
              pathOptions={{ color: riskColor(s.currentRiskLevel), weight: highlightShipmentId ? 4 : 2, dashArray: '6 6', opacity: 0.9 }} />
          ) : null
        })}

        {data.locks.filter(l => l.location).map(l => (
          <CircleMarker key={l.id} center={l.location!} radius={l.disruption ? 8 : 5}
            pathOptions={{ color: l.disruption ? severityColor[l.severity ?? 'High'] : '#1e293b', fillColor: l.status === 'Closed' ? '#dc2626' : '#f8fafc', fillOpacity: 1, weight: 2 }}>
            <Popup><strong>{l.name}</strong><br />River mile {l.riverMile}<br />Status: {label(l.status)}{l.disruption && <><br />{l.disruption}</>}</Popup>
          </CircleMarker>
        ))}

        {data.terminals.filter(t => t.latitude != null).map(t => (
          <CircleMarker key={t.id} center={[t.latitude!, t.longitude!]} radius={7}
            pathOptions={{ color: '#14532d', fillColor: t.operatingStatus === 'Operational' ? '#22c55e' : '#f97316', fillOpacity: 0.95, weight: 2 }}>
            <Popup>
              <strong>{t.name}</strong><br />{label(t.type)} - {t.city}, {t.state}<br />
              Modes: {[t.supportsBarge && 'Barge', t.supportsRail && 'Rail', t.supportsTruck && 'Truck'].filter(Boolean).join(', ')}<br />
              Available storage: {tons(t.availableStorageTons)}<br />Status: {label(t.operatingStatus)}
            </Popup>
          </CircleMarker>
        ))}

        {data.facilities.filter(f => f.location).map(f => (
          <CircleMarker key={f.id} center={f.location!} radius={5} pathOptions={{ color: '#854d0e', fillColor: '#facc15', fillOpacity: 0.95, weight: 2 }}>
            <Popup><strong>{f.name}</strong><br />Available: {tons(f.availableCapacityTons)}</Popup>
          </CircleMarker>
        ))}

        {shipments.filter(s => s.origin).map(s => (
          <CircleMarker key={`s-${s.id}`} center={s.origin!} radius={4} pathOptions={{ color: riskColor(s.currentRiskLevel), fillOpacity: 1 }}>
            <Popup>
              <Link to={`/shipments/${s.id}`}><strong>{s.referenceNumber}</strong></Link><br />
              {tons(s.quantityTons)} by {s.mode}<br />Status: {label(s.status)}<br />Risk: {s.currentRiskLevel ?? '-'}
            </Popup>
          </CircleMarker>
        ))}
      </MapContainer>
    </div>
  )
}

export function MapLegend() {
  const item = (color: string, text: string, round = false) => (
    <span className="inline-flex items-center gap-1.5">
      <span className={round ? 'h-3 w-3 rounded-full' : 'h-1.5 w-5 rounded'} style={{ background: color }} />{text}
    </span>
  )
  return (
    <div className="mt-2 flex flex-wrap gap-4 text-xs text-slate-600">
      {item('#2563eb', 'Waterway - normal')}
      {item(severityColor.Medium, 'Medium')}
      {item(severityColor.High, 'High')}
      {item(severityColor.Critical, 'Critical')}
      {item('#22c55e', 'Terminal', true)}
      {item('#facc15', 'Grain facility', true)}
      {item('#f8fafc', 'Lock (red fill = closed)', true)}
      <span>Dashed line = shipment route, coloured by risk. Positions are approximate.</span>
    </div>
  )
}
