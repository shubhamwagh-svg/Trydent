export interface SiteLookup {
  id: string;
  tenantId: string;
  tenantName: string;
  name: string;
  code: string;
  city: string;
  state: string;
  isActive: boolean;
}

export interface UserProfile {
  id: string;
  email: string;
  fullName: string;
  isSuperAdmin: boolean;
  isTenantAdmin: boolean;
  tenantId: string | null;
  tenantName: string | null;
  roleId: string;
  roleName: string;
  activeSiteId: string | null;
  activeSiteName: string | null;
  authorizedSites: SiteLookup[];
  permissions: string[];
}

export interface LoginResponse {
  token: string;
  user: UserProfile;
}

export interface Tenant {
  id: string;
  name: string;
  code: string;
  contactEmail?: string;
  contactPhone?: string;
  isActive: boolean;
  siteCount: number;
  userCount: number;
  adminEmail?: string;
  adminFullName?: string;
  createdAt: string;
}

export interface Site {
  id: string;
  tenantId: string;
  tenantName: string;
  name: string;
  code: string;
  address: string;
  city: string;
  state: string;
  isActive: boolean;
  vehicleCount: number;
  driverCount: number;
  activeShipmentsCount: number;
  createdAt: string;
}

export interface Role {
  id: string;
  tenantId: string | null;
  tenantName: string;
  name: string;
  description: string;
  isSystemRole: boolean;
  userCount: number;
  permissions: string[];
}

export interface Permission {
  id: string;
  module: string;
  action: string;
  description: string;
}

export interface User {
  id: string;
  tenantId: string | null;
  tenantName: string;
  email: string;
  fullName: string;
  phoneNumber?: string;
  roleId: string;
  roleName: string;
  isActive: boolean;
  assignedSites: SiteLookup[];
  createdAt: string;
}

export interface Vehicle {
  id: string;
  tenantId: string;
  tenantName: string;
  siteId: string;
  siteName: string;
  vin: string;
  plateNumber: string;
  make: string;
  model: string;
  year: number;
  status: string;
  mileage: number;
  capacityKg: number;
  capacityTons?: number;
  transporterName?: string;
  fuelType?: string;
  createdAt: string;
}

export interface Shipment {
  id: string;
  tenantId: string;
  tenantName: string;
  siteId: string;
  siteName: string;
  trackingNumber: string;
  origin: string;
  destination: string;
  status: string;
  estimatedArrival: string;
  vehicleId?: string;
  vehiclePlate?: string;
  trailerId?: string;
  trailerNumber?: string;
  driverId?: string;
  driverName?: string;
  commodityType?: string;
  targetTempC?: number;
  liveTempC?: number;
  createdAt: string;
}

export interface Driver {
  id: string;
  tenantId: string;
  tenantName: string;
  siteId: string;
  siteName: string;
  fullName: string;
  licenseNumber: string;
  phone: string;
  status: string;
  createdAt: string;
  userId?: string;
  userEmail?: string;
  hasLogin?: boolean;
  assignedVehicleId?: string | null;
  assignedVehiclePlate?: string | null;
  assignedVehicle?: string | null;
}

export interface DashboardStats {
  totalVehicles: number;
  activeVehicles: number;
  vehiclesInMaintenance: number;
  totalShipments: number;
  activeShipments: number;
  deliveredShipments: number;
  delayedShipments: number;
  totalDrivers: number;
  availableDrivers: number;
  onTripDrivers: number;
  totalSites: number;
  totalTenants: number;
  totalUsers?: number;
  totalTrips?: number;
  activeTrips?: number;
  completedTrips?: number;
  totalInvoicedAmount?: number;
  scopeDescription: string;
  recentShipments: Shipment[];
  fleetOverview: Vehicle[];
}

export interface SuperAdminDashboard {
  totalTenants: number;
  tenantsGrowth: string;
  activeSitesAndHubs: number;
  sitesGrowth: string;
  totalUsers: number;
  usersGrowth: string;
  transportersCount: number;
  transportersGrowth: string;
  activeTripsToday: number;
  tripsGrowth: string;
  platformHealth: string;

  tenantGrowthTrend: TenantGrowthPoint[];

  totalEntities: number;
  cfsCount: number;
  cfsPercentage: number;
  chaCount: number;
  chaPercentage: number;
  transportersEntityCount: number;
  transportersEntityPercentage: number;
  sitesEntityCount: number;
  sitesEntityPercentage: number;

  topTenants: TopTenantActivity[];
  recentActivity: PlatformActivityItem[];

  pendingTenantRequests: number;
  pendingUserAccessRequests: number;
  pendingIntegrationApprovals: number;

  apiUptime: string;
  syncStatus: string;
  activeIntegrations: number;
  alertsCount: number;

  activeUsers: number;
  pendingInvites: number;
  roleAssignments: number;
}

export interface TenantGrowthPoint {
  month: string;
  count: number;
  growthPct: number;
  isLatest: boolean;
}

export interface TopTenantActivity {
  name: string;
  activityCount: number;
  percentage: number;
}

export interface PlatformActivityItem {
  title: string;
  description: string;
  timestampFormatted: string;
  iconType: 'user' | 'role' | 'sync' | 'tenant';
}

export interface AuditLog {
  id: string;
  tenantId: string | null;
  siteId: string | null;
  userId: string | null;
  userEmail: string;
  action: string;
  module: string;
  details: string;
  timestamp: string;
}

export interface Trip {
  id: string;
  tenantId: string;
  tenantName: string;
  siteId: string;
  siteName: string;
  tripNumber: string;
  origin: string;
  destination: string;
  originLatitude?: number;
  originLongitude?: number;
  destinationLatitude?: number;
  destinationLongitude?: number;
  vehicleId?: string;
  vehiclePlate?: string;
  trailerId?: string;
  trailerNumber?: string;
  driverId?: string;
  driverName?: string;
  commodityType?: string;
  targetTempC?: number;
  liveTempC?: number;
  milestone: string;
  departureTime: string;
  estimatedArrival: string;
  status: string;
  acceptanceStatus?: string;
  acceptedAt?: string;
  rejectedAt?: string;
  rejectionReason?: string;
  containerSize?: string;
  containerNumber?: string;
  sealNumber?: string;
  container2Number?: string;
  seal2Number?: string;
  transporterCompany?: string;
  tripType?: string;
  remarks?: string;
  startedAt?: string;
  completedAt?: string;
  sealPhotoUri?: string;
  seal2PhotoUri?: string;
  currentLatitude?: number;
  currentLongitude?: number;
  currentSpeed?: number;
  currentHeading?: number;
  currentLocationName?: string;
  distanceCoveredKm?: number;
  remainingDistanceKm?: number;
  distanceKm?: number;
  createdAt: string;
}

export interface RouteWaypoint {
  lat: number;
  lng: number;
  label: string;
  isPassed: boolean;
}

export interface TripStoppage {
  latitude: number;
  longitude: number;
  locationName: string;
  address?: string;
  startTime: string;
  endTime: string;
  durationMinutes: number;
  durationFormatted: string;
  isCurrentStoppage?: boolean;
  haltNumber?: number;
}

export interface VehicleTelemetry {
  fuelPercent: number;
  engineStatus: string;
  ignition: string;
  batteryVoltage: number;
  coolantTemp: number;
  odometerKm: number;
  engineTemperature?: number;
  tirePressurePsi?: number;
}

export interface TripLiveLocation {
  tripId: string;
  tripNumber: string;
  origin: string;
  destination: string;
  originLatitude?: number;
  originLongitude?: number;
  destinationLatitude?: number;
  destinationLongitude?: number;
  status: string;
  milestone: string;
  startedAt?: string | null;
  completedAt?: string | null;
  eta: string;
  vehiclePlate: string;
  vehicleModel: string;
  driverName: string;
  driverPhone: string;
  latitude: number;
  longitude: number;
  currentLatitude?: number;
  currentLongitude?: number;
  speed: number;
  heading: number;
  locationName: string;
  distanceRemaining: string;
  distanceCoveredKm?: number;
  remainingDistanceKm?: number;
  completedPercent: number;
  lastUpdated: string;
  routeWaypoints: RouteWaypoint[];
  routeCoordinates?: [number, number][];
  roadCoordinates?: [number, number][];
  remainingRoadCoordinates?: [number, number][];
  stoppages?: TripStoppage[];
  totalHaltsCount?: number;
  totalHaltDurationMinutes?: number;
  isCurrentlyStopped?: boolean;
  currentStopDurationFormatted?: string;
  isLongHalt20Min?: boolean;
  currentHaltMinutes?: number;
  isRouteDeviated?: boolean;
  deviationDistanceMeters?: number;
  containerNumber?: string;
  sealNumber?: string;
  trailerId?: string;
  trailerNumber?: string;
  commodityType?: string;
  targetTempC?: number;
  liveTempC?: number;
  currentLocationName?: string;
  locationTrail?: any[];
  telemetry: VehicleTelemetry;
}

export interface Container {
  id: string;
  tenantId: string;
  tenantName: string;
  siteId: string;
  siteName: string;
  containerNumber: string;
  typeSize: string;
  yardSlot: string;
  sealNumber: string;
  shippingLine: string;
  status: string;
  dwellDays: number;
  createdAt: string;
}

export interface Transporter {
  id: string;
  tenantId: string;
  tenantName: string;
  name: string;
  code: string;
  contactPerson: string;
  phone: string;
  email: string;
  fleetSize: number;
  status: string;
  rating: number;
  createdAt: string;
}

export interface TripRequest {
  id: string;
  tenantId: string;
  tenantName?: string;
  siteId?: string;
  siteName?: string;
  transporterId?: string;
  transporterName?: string;
  requestNumber: string;
  origin: string;
  destination: string;
  cargoType: string;
  containerNumber?: string;
  weight: string;
  pickupDate: string;
  deliveryDate: string;
  offeredRate: number;
  status: string;
  notes?: string;
  createdAt: string;
}

export interface DocumentEpod {
  id: string;
  tenantId: string;
  tenantName?: string;
  siteId?: string;
  siteName?: string;
  documentNumber: string;
  tripNumber: string;
  documentType: string;
  location?: string;
  signeeName?: string;
  status: string;
  fileUrl?: string;
  createdAt: string;
}

export interface FreightInvoice {
  id: string;
  tenantId: string;
  tenantName?: string;
  transporterId?: string;
  transporterName?: string;
  invoiceNumber: string;
  tripReference?: string;
  period?: string;
  baseFreight: number;
  fuelAdvance: number;
  tollCharges: number;
  penalties: number;
  netPayable: number;
  status: string;
  dueDate: string;
  createdAt: string;
}

export interface GpsDevice {
  id: string;
  tenantId: string;
  tenantName: string;
  siteId?: string;
  siteName?: string;
  vehicleId?: string;
  vehiclePlate?: string;
  imeiNumber: string;
  deviceModel: string;
  simNumber: string;
  protocol: string;
  status: string;
  batteryPercent: number;
  lastPing?: string;
  createdAt: string;
}

export interface Trailer {
  id: string;
  tenantId: string;
  siteId: string;
  trailerNumber: string;
  trailerType: string;
  axleConfig: string;
  capacityKg: number;
  attachedVehicleId?: string;
  attachedVehiclePlate?: string;
  status: string;
  fitnessExpiry?: string;
  createdAt?: string;
}

export interface PlaceSuggestion {
  name: string;
  description: string;
  latitude: number;
  longitude: number;
}

export interface ConfiguredTripRate {
  id: string;
  origin: string;
  destination: string;
  movementType?: string;
  vehicleType: string;
  containerSize: string;
  distanceKm: number;
  baseRate: number;
  status: string;
  createdAt?: string;
}

export interface TransporterReportSummary {
  totalFreightBilled: number;
  outstandingPayments: number;
  unpaidCount: number;
  tripsCompleted: number;
  completedTrend: string;
  activeVehicles: number;
  totalVehicles: number;
  fleetUtilization: number;
  recentRegister: BillingRegisterItem[];
  movementDistribution: MovementDistribution;
}

export interface BillingRegisterItem {
  id: string;
  tripId: string;
  invoiceNumber?: string;
  route: string;
  containerSize: string;
  distanceKm: number;
  baseFreight: number;
  paymentStatus: 'Paid' | 'Pending' | 'Partial' | 'Unbilled' | string;
  date: string;
}

export interface MovementDistribution {
  cfsPortPct: number;
  portCfsPct: number;
  othersPct: number;
  cfsPortAmount: number;
  portCfsAmount: number;
  othersAmount: number;
}



