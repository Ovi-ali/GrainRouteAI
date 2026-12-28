import { useQuery } from '@tanstack/react-query'
import { api } from '../api/client'
import NetworkMap, { MapLegend, type MapData } from '../components/NetworkMap'
import { Card, ErrorState, Loading, PageHeader } from '../components/ui'

export default function MapPage() {
  const map = useQuery({ queryKey: ['map'], queryFn: () => api<MapData>('/api/dashboard/map'), refetchInterval: 60_000 })
  return (
    <>
      <PageHeader title="Transportation Network Map" subtitle="Waterways, locks, terminals, grain facilities and active shipments." />
      <Card>
        {map.isLoading ? <Loading /> : map.error ? <ErrorState error={map.error} onRetry={() => map.refetch()} /> : (
          <>
            <NetworkMap data={map.data!} height={680} />
            <MapLegend />
          </>
        )}
      </Card>
    </>
  )
}
