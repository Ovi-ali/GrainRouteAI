import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './auth/AuthContext'
import Layout from './components/Layout'
import { Loading } from './components/ui'
import AnalyticsPage from './pages/AnalyticsPage'
import CreateShipmentPage from './pages/CreateShipmentPage'
import DashboardPage from './pages/DashboardPage'
import DisruptionDetailsPage from './pages/DisruptionDetailsPage'
import DisruptionsPage from './pages/DisruptionsPage'
import LoginPage from './pages/LoginPage'
import MapPage from './pages/MapPage'
import { RailCorridorsPage, TerminalsPage, WaterwaysPage } from './pages/NetworkPages'
import RecoveryComparisonPage from './pages/RecoveryComparisonPage'
import RecoveryListPage from './pages/RecoveryListPage'
import RiskAnalysisPage from './pages/RiskAnalysisPage'
import SettingsPage from './pages/SettingsPage'
import ShipmentDetailsPage from './pages/ShipmentDetailsPage'
import ShipmentsPage from './pages/ShipmentsPage'

export default function App() {
  const { user, loading } = useAuth()
  if (loading) return <Loading text="Starting GrainRoute AI..." />

  return (
    <Routes>
      <Route path="/login" element={user ? <Navigate to="/" replace /> : <LoginPage />} />
      <Route element={user ? <Layout /> : <Navigate to="/login" replace />}>
        <Route index element={<DashboardPage />} />
        <Route path="map" element={<MapPage />} />
        <Route path="shipments" element={<ShipmentsPage />} />
        <Route path="shipments/new" element={<CreateShipmentPage />} />
        <Route path="shipments/:id" element={<ShipmentDetailsPage />} />
        <Route path="shipments/:id/recovery" element={<RecoveryComparisonPage />} />
        <Route path="disruptions" element={<DisruptionsPage />} />
        <Route path="disruptions/:id" element={<DisruptionDetailsPage />} />
        <Route path="risk" element={<RiskAnalysisPage />} />
        <Route path="recovery" element={<RecoveryListPage />} />
        <Route path="recovery/:recommendationId" element={<RecoveryComparisonPage />} />
        <Route path="network/terminals" element={<TerminalsPage />} />
        <Route path="network/waterways" element={<WaterwaysPage />} />
        <Route path="network/rail" element={<RailCorridorsPage />} />
        <Route path="analytics" element={<AnalyticsPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
