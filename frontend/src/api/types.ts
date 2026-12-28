export type UserRole = 'SuperAdmin' | 'OrganizationAdmin' | 'LogisticsManager' | 'Dispatcher' | 'Analyst' | 'ReadOnly'
export type TransportMode = 'Barge' | 'Rail' | 'Truck' | 'Multimodal'
export type ShipmentStatus =
  | 'Planned' | 'Scheduled' | 'InTransit' | 'AtRisk' | 'Delayed' | 'RecoveryRequired' | 'Delivered' | 'Cancelled'
export type Severity = 'Low' | 'Medium' | 'High' | 'Critical'
export type RiskLevel = Severity
export type DisruptionType = 'LowWater' | 'HighWater' | 'LockClosure' | 'LockCongestion' | 'TerminalCongestion' | 'WeatherRisk'

export interface User {
  id: string
  email: string
  fullName: string
  role: UserRole
  organizationId: string
  organizationName: string
  isActive: boolean
  organizationIsDemo: boolean
  lastLoginAt: string | null
}

export interface AuthResponse {
  token: string
  expiresAt: string
  user: User
}

export interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

export interface ShipmentListItem {
  id: string
  referenceNumber: string
  customer: string
  commodity: string
  quantityTons: number
  origin: string
  destination: string
  mode: TransportMode
  status: ShipmentStatus
  plannedDepartureAt: string
  expectedArrivalAt: string
  deliveryDeadline: string
  commitment: 'Hard' | 'Flexible'
  transportationCost: number
  riskScore: number | null
  riskLevel: RiskLevel | null
}

export interface Terminal {
  id: string
  name: string
  code: string
  type: string
  city: string
  state: string
  latitude: number | null
  longitude: number | null
  supportsBarge: boolean
  supportsRail: boolean
  supportsTruck: boolean
  waterwaySegmentId: string | null
  riverMile: number | null
  loadingCapacityTonsPerDay: number
  unloadingCapacityTonsPerDay: number
  storageCapacityTons: number
  availableStorageTons: number
  operatingStatus: 'Operational' | 'Limited' | 'Congested' | 'Closed'
  isSimulated: boolean
}

export interface RiskFactor {
  name: string
  points: number
  detail: string
}

export interface RiskAssessment {
  id: string
  score: number
  level: RiskLevel
  predictedArrivalAt: string
  estimatedDelayHours: number
  affectedSegment: string | null
  confidence: { level: string; note: string }
  factors: RiskFactor[]
  modelVersion: string
  assessedAt: string
}

export interface Kpis {
  activeShipments: number
  shipmentsAtRisk: number
  activeBargeDisruptions: number
  activeRailDisruptions: number
  activeTerminalDisruptions: number
  delayedGrainTons: number
  estimatedFinancialExposure: number
  pendingRecoveryRecommendations: number
  onTimeDeliveryPct: number | null
  deliveredShipments: number
  shipmentsByStatus: Record<string, number>
  tonsByMode: Record<string, number>
  riskDistribution: Record<string, number>
  containsSimulatedData: boolean
  exposureMethod: string
}

export interface DisruptionListItem {
  id: string
  title: string
  type: DisruptionType
  severity: Severity
  status: 'Active' | 'Resolved'
  startedAt: string
  expectedEndAt: string | null
  resolvedAt: string | null
  estimatedDelayHours: number
  capacityReductionPct: number
  source: string
  isSimulated: boolean
  sourceTimestamp: string
  ruleCode: string
  segment: string | null
  lockName: string | null
  terminal: string | null
  affectedShipments: number
  affectedTons: number
}

export interface Allocation {
  optionId: string
  name: string
  modes: string[]
  tons: number
  costPerTon?: number
  capacityConfirmed: boolean
  daysLate?: number
}

export interface Scenario {
  id: string
  rank: number
  name: string
  kind: string
  isFeasible: boolean
  feasibilityNotes: string
  transportCost: number
  transshipmentCost: number
  handlingCost: number
  storageCost: number
  delayPenalty: number
  totalCost: number
  additionalCostVsOriginal: number
  expectedDeliveryAt: string | null
  estimatedDelayHours: number
  meetsDeadline: boolean
  capacityConfirmed: boolean
  availableCapacityTons: number
  allocations: Allocation[]
  explanation: string
  isRecommended: boolean
}

export interface Recommendation {
  id: string
  status: 'PendingReview' | 'Approved' | 'Rejected' | 'NoFeasibleOption' | 'Superseded'
  generatedAt: string
  solverStatus: string
  recommendedScenarioId: string | null
  triggerDisruptionId: string | null
  explanation: string[]
  inputs: unknown
  decidedAt: string | null
  decidedBy: string | null
  decisionComment: string | null
  shipment: {
    id: string
    referenceNumber: string
    quantityTons: number
    commodity: string
    mode: TransportMode
    status: ShipmentStatus
    expectedArrivalAt: string
    deliveryDeadline: string
    commitment: string
    transportationCost: number
  }
  scenarios: Scenario[]
}

export interface Notification {
  id: string
  type: string
  severity: Severity
  title: string
  message: string
  link: string | null
  isRead: boolean
  createdAt: string
}

export interface Lock {
  id: string
  name: string
  riverMile: number
  status: string
  location: [number, number] | null
  activeDisruptions: { id: string; title: string; severity: Severity; isSimulated: boolean }[]
}

export interface Segment {
  id: string
  code: string
  name: string
  upstreamNode: string
  downstreamNode: string
  startRiverMile: number
  endRiverMile: number
  lengthMiles: number
  navigationStatus: string
  navigationRestrictions: string | null
  referenceGauge: string | null
  currentStageFt: number | null
  stageObservedAt: string | null
  stageIsSimulated: boolean
  lowWaterStageFt: number | null
  criticalLowStageFt: number | null
  floodStageFt: number | null
  coordinates: [number, number][]
  activeDisruptions: { id: string; title: string; severity: Severity; isSimulated: boolean }[]
  locks: Lock[]
}

export interface Waterway {
  id: string
  name: string
  code: string
  segments: Segment[]
}
