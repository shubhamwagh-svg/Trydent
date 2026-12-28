import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject, Observable, catchError, of } from 'rxjs';
import { environment } from '../../environments/environment';

export interface LiveShipmentTracking {
  id: string;
  shipmentNumber: string;
  lrNumber: string;
  vehicleNo: string;
  driverName: string;
  driverPhone: string;
  transporterName: string;
  origin: string;
  destination: string;
  currentLocation: string;
  lastTollPlaza: string;
  lastTollTime: string;
  speedKmH: number;
  etaHours: number;
  progressPercent: number;
  temperatureCelsius?: number;
  cargoWeightKg: number;
  status: 'IN_TRANSIT' | 'ARRIVED_GATE' | 'DELIVERED' | 'DELAYED_TOLL';
  lat: number;
  lng: number;
}

export interface IndianBilty {
  id: string;
  biltyNumber: string; // e.g. BLT-MINE-2026-9041
  lrNumber: string; // e.g. LR-OD-2026-9041
  ewayBillNo: string; // e.g. EWAY-2901-8841-9012
  eravannaPassNo: string; // e.g. MTP-OR-2026-77341 (Mineral Transit Pass)
  issueDate: string;
  consignorName: string;
  consignorGstin: string;
  originLocation: string;
  consigneeName: string;
  consigneeGstin: string;
  destinationLocation: string;
  transporterName: string;
  transporterGstin: string;
  commodityType: string;
  hsnCode: string;
  mineralGrade: string;
  grossWeightMt: number;
  tareWeightMt: number;
  netWeightMt: number;
  weighbridgeSlipNo: string;
  vehicleNumber: string;
  vehicleType: string;
  driverName: string;
  driverPhone: string;
  driverDl: string;
  freightRatePerMt: number;
  baseFreightAmount: number;
  hamaliLoadingCharges: number;
  biltyCharges: number;
  tollSurcharge: number;
  advancePaid: number;
  balanceToPay: number;
  paymentMode: 'To Pay (5% GST RCM)' | 'Paid' | 'To Be Billed (TBB)';
  gstRcmApplicable: boolean;
  status: 'DRAFT' | 'WEIGHED' | 'DISPATCHED' | 'GEOFENCE_EXIT' | 'IN_TRANSIT' | 'CHECKPOINT_CLEARED' | 'ARRIVED_DESTINATION' | 'UNLOADED_POD' | 'SETTLED';
  podImageUrl?: string;
  createdAt: string;
  gpsSpeed?: number;
  gpsLocation?: string;
}

export interface MiningStockpile {
  id: string;
  stockpileCode: string;
  mineralName: string;
  mineralGrade: string;
  stockpileZone: string;
  currentQuantityMt: number;
  capacityMaxMt: number;
  moisturePercent: number;
  dailyExtractionRateMt: number;
  dailyDispatchRateMt: number;
  lastSurveyedAt: string;
}

export interface MiningMachinery {
  id: string;
  assetTag: string;
  registrationNo: string;
  assetType: 'DUMPER' | 'EXCAVATOR' | 'TIPPER' | 'WHEEL_LOADER' | 'MOBILE_CRUSHER' | 'WATER_TANKER';
  makeModel: string;
  assignedSite: string;
  operatorDriverName: string;
  engineHoursTotal: number;
  fuelLevelPercent: number;
  fuelConsumptionRate: number; // L/Hr or KMPL
  payloadCapacityMt: number;
  fitnessValidUntil: string;
  insuranceValidUntil: string;
  pucValidUntil: string;
  lastServiceDate: string;
  nextServiceDueHours: number;
  operationalStatus: 'ACTIVE_HAULING' | 'LOADING_AT_PIT' | 'AT_WEIGHBRIDGE' | 'MAINTENANCE' | 'IDLE';
  currentLat: number;
  currentLng: number;
}

export interface MiningDriver {
  id: string;
  driverCode: string;
  fullName: string;
  phoneNumber: string;
  licenseNumber: string;
  licenseValidUntil: string;
  aadhaarMasked: string;
  miningSafetyPassNo: string;
  medicalFitnessExpiry: string;
  assignedVehicleNo: string;
  dutyStatus: 'ON_DUTY_HAULING' | 'PIT_LOADING' | 'REST_PERIOD' | 'OFF_DUTY';
  safetyScoreRating: number;
  speedViolationsCount: number;
  totalTripsCompleted: number;
}

export interface MiningSiteGeofence {
  id: string;
  siteCode: string;
  siteName: string;
  leaseNumber: string;
  zoneType: 'PIT' | 'CRUSHER' | 'STOCKPILE' | 'WEIGHBRIDGE_IN' | 'WEIGHBRIDGE_OUT' | 'RAIL_SIDING';
  centerLat: number;
  centerLng: number;
  geofenceRadiusMeters: number;
  activeVehiclesInside: number;
  alertOnBreach: boolean;
  status: string;
}

export interface LiveMiningVehicle {
  vehicleNumber: string;
  biltyNumber: string;
  driverName: string;
  cargoType: string;
  currentLat: number;
  currentLng: number;
  speedKmh: number;
  fuelPercent: number;
  currentGeofence: string;
  geofenceStatus: 'INSIDE_MINE_GEOFENCE' | 'OUTSIDE_MINE_GEOFENCE' | 'INSIDE_DESTINATION';
  etaDestinationHours: number;
  routeOrigin: string;
  routeDestination: string;
  status: string;
  lastPingTime: string;
}

export interface GeofenceAlert {
  id: string;
  type: 'GEOFENCE_EXIT' | 'SPEED_WARNING' | 'UNAUTHORIZED_STOP' | 'MAINTENANCE_DUE';
  severity: 'INFO' | 'WARNING' | 'CAUTION' | 'CRITICAL';
  vehicleNumber: string;
  title: string;
  description: string;
  timestamp: string;
}

@Injectable({
  providedIn: 'root'
})
export class TmsService {

  // Bilties Subject
  private biltiesSubject = new BehaviorSubject<IndianBilty[]>([
    {
      id: 'blt-1',
      biltyNumber: 'BLT-MINE-2026-9041',
      lrNumber: 'LR-OD-2026-9041',
      ewayBillNo: 'EWAY-2901-8841-9012',
      eravannaPassNo: 'MTP-OR-2026-77341',
      issueDate: '2026-09-07',
      consignorName: 'Tata Steel Mining Ltd (Joda Pit Alpha)',
      consignorGstin: '21AAACT2727Q1ZT',
      originLocation: 'Barbil Iron Ore Lease Block 4, Keonjhar (Odisha)',
      consigneeName: 'Jindal Steel & Power Pellet Complex',
      consigneeGstin: '21AAACJ0123M1Z9',
      destinationLocation: 'Angul Industrial Plant, Angul (Odisha)',
      transporterName: 'Mahanadi Express Logistics (GTA)',
      transporterGstin: '21AABCM4412L1ZV',
      commodityType: 'Iron Ore Calibrated Lumps (CLO 10-40mm)',
      hsnCode: '260111',
      mineralGrade: 'Fe 63.5% Premium Grade',
      grossWeightMt: 48.50,
      tareWeightMt: 16.20,
      netWeightMt: 32.30,
      weighbridgeSlipNo: 'WB-BARBIL-8812',
      vehicleNumber: 'OD-09-EQ-4491',
      vehicleType: '10-Tyre Heavy Tipper',
      driverName: 'Rajesh Mohanty',
      driverPhone: '+91 98610 12345',
      driverDl: 'DL-OD-2019-88123',
      freightRatePerMt: 1250,
      baseFreightAmount: 40375.00,
      hamaliLoadingCharges: 1500.00,
      biltyCharges: 250.00,
      tollSurcharge: 1200.00,
      advancePaid: 15000.00,
      balanceToPay: 28325.00,
      paymentMode: 'To Pay (5% GST RCM)',
      gstRcmApplicable: true,
      status: 'IN_TRANSIT',
      podImageUrl: 'https://images.unsplash.com/photo-1586528116311-ad8dd3c8310d?auto=format&fit=crop&w=400&q=80',
      createdAt: '2026-09-07T08:30:00Z',
      gpsSpeed: 42,
      gpsLocation: 'Keonjhar NH-520 Toll Crossing'
    },
    {
      id: 'blt-2',
      biltyNumber: 'BLT-MINE-2026-9042',
      lrNumber: 'LR-JH-2026-4402',
      ewayBillNo: 'EWAY-2002-9912-7718',
      eravannaPassNo: 'MTP-JH-2026-33910',
      issueDate: '2026-09-07',
      consignorName: 'Coal India Ltd (Rajmahal Open Cast Project)',
      consignorGstin: '20AAACC1102K1ZP',
      originLocation: 'Rajmahal Coal Mines, Godda (Jharkhand)',
      consigneeName: 'NTPC Farakka Super Thermal Power Station',
      consigneeGstin: '19AAACN8891P1ZK',
      destinationLocation: 'Farakka Plant Siding, Murshidabad (West Bengal)',
      transporterName: 'Eastern Freightways Logistics',
      transporterGstin: '20AAAFE3390H1ZX',
      commodityType: 'Non-Coking Thermal Coal (Grade G11)',
      hsnCode: '270112',
      mineralGrade: 'GCV 4100 Kcal/Kg',
      grossWeightMt: 54.20,
      tareWeightMt: 18.00,
      netWeightMt: 36.20,
      weighbridgeSlipNo: 'WB-RAJMAHAL-9941',
      vehicleNumber: 'JH-04-TR-9921',
      vehicleType: 'Multi-Axle Coal Dumper',
      driverName: 'Gurmit Singh',
      driverPhone: '+91 94311 55678',
      driverDl: 'DL-JH-2017-44012',
      freightRatePerMt: 980,
      baseFreightAmount: 35476.00,
      hamaliLoadingCharges: 1200.00,
      biltyCharges: 250.00,
      tollSurcharge: 850.00,
      advancePaid: 12000.00,
      balanceToPay: 25776.00,
      paymentMode: 'To Pay (5% GST RCM)',
      gstRcmApplicable: true,
      status: 'GEOFENCE_EXIT',
      createdAt: '2026-09-07T10:15:00Z',
      gpsSpeed: 34,
      gpsLocation: 'Rajmahal Mine Gate Exit Checkpoint'
    },
    {
      id: 'blt-3',
      biltyNumber: 'BLT-MINE-2026-9043',
      lrNumber: 'LR-CG-2026-1184',
      ewayBillNo: 'EWAY-2203-1184-5542',
      eravannaPassNo: 'MTP-CG-2026-11048',
      issueDate: '2026-09-06',
      consignorName: 'NMDC Bailadila Iron Ore Deposit 14',
      consignorGstin: '22AAACN0942F1Z8',
      originLocation: 'Kirandul Pit Zone B, Dantewada (Chhattisgarh)',
      consigneeName: 'Essar Steel Vizag Pellet Plant',
      consigneeGstin: '37AAACE4419G1Z2',
      destinationLocation: 'Visakhapatnam Port Berth 5 (Andhra Pradesh)',
      transporterName: 'South Central Bulk Carriers',
      transporterGstin: '22AABCS8810K1ZT',
      commodityType: 'Iron Ore Fines (-10mm)',
      hsnCode: '260112',
      mineralGrade: 'Fe 64.0% Premium Grade',
      grossWeightMt: 52.80,
      tareWeightMt: 17.50,
      netWeightMt: 35.30,
      weighbridgeSlipNo: 'WB-BAILA-1102',
      vehicleNumber: 'CG-17-AB-5531',
      vehicleType: '12-Tyre Heavy Hauler',
      driverName: 'Dharamveer Verma',
      driverPhone: '+91 97555 66778',
      driverDl: 'DL-CG-2016-99041',
      freightRatePerMt: 1450,
      baseFreightAmount: 51185.00,
      hamaliLoadingCharges: 1800.00,
      biltyCharges: 250.00,
      tollSurcharge: 1500.00,
      advancePaid: 20000.00,
      balanceToPay: 34735.00,
      paymentMode: 'Paid',
      gstRcmApplicable: true,
      status: 'UNLOADED_POD',
      podImageUrl: 'https://images.unsplash.com/photo-1586528116311-ad8dd3c8310d?auto=format&fit=crop&w=400&q=80',
      createdAt: '2026-09-06T14:00:00Z',
      gpsSpeed: 0,
      gpsLocation: 'Visakhapatnam Port Weighbridge Bay'
    }
  ]);

  // Stockpiles Subject
  private stockpilesSubject = new BehaviorSubject<MiningStockpile[]>([
    {
      id: 'stk-1',
      stockpileCode: 'STK-IRON-CLO-01',
      mineralName: 'Iron Ore Calibrated Lumps (CLO 10-40mm)',
      mineralGrade: 'Fe 63.5% Premium Grade',
      stockpileZone: 'Stockpile Yard A (Crusher 1 Output)',
      currentQuantityMt: 124500.0,
      capacityMaxMt: 200000.0,
      moisturePercent: 3.2,
      dailyExtractionRateMt: 4200.0,
      dailyDispatchRateMt: 3800.0,
      lastSurveyedAt: 'Today, 06:00 AM'
    },
    {
      id: 'stk-2',
      stockpileCode: 'STK-IRON-FINE-02',
      mineralName: 'Iron Ore High-Grade Fines (-10mm)',
      mineralGrade: 'Fe 62.2% Standard Grade',
      stockpileZone: 'Stockpile Yard B (Pellet Feed Silos)',
      currentQuantityMt: 185200.0,
      capacityMaxMt: 300000.0,
      moisturePercent: 5.8,
      dailyExtractionRateMt: 6100.0,
      dailyDispatchRateMt: 5200.0,
      lastSurveyedAt: 'Today, 06:00 AM'
    },
    {
      id: 'stk-3',
      stockpileCode: 'STK-COAL-G11-03',
      mineralName: 'Thermal Power Non-Coking Coal',
      mineralGrade: 'GCV 4200 Kcal/Kg (Grade G11)',
      stockpileZone: 'Coal Storage Silo Yard 3',
      currentQuantityMt: 68400.0,
      capacityMaxMt: 150000.0,
      moisturePercent: 9.4,
      dailyExtractionRateMt: 2800.0,
      dailyDispatchRateMt: 2100.0,
      lastSurveyedAt: 'Today, 05:30 AM'
    },
    {
      id: 'stk-4',
      stockpileCode: 'STK-LIME-BF-04',
      mineralName: 'Blast Furnace Flux Limestone',
      mineralGrade: 'CaO 49.5%, SiO2 2.1%',
      stockpileZone: 'Limestone Quarry Stockpile 4',
      currentQuantityMt: 47700.0,
      capacityMaxMt: 100000.0,
      moisturePercent: 1.8,
      dailyExtractionRateMt: 1150.0,
      dailyDispatchRateMt: 740.0,
      lastSurveyedAt: 'Yesterday, 18:00 PM'
    }
  ]);

  // Machinery Fleet Subject
  private machinerySubject = new BehaviorSubject<MiningMachinery[]>([
    {
      id: 'mac-1',
      assetTag: 'EXCAV-CAT-349-01',
      registrationNo: 'HEMM-OD-09-01',
      assetType: 'EXCAVATOR',
      makeModel: 'Caterpillar 349D2 L (3.2 Cum Bucket)',
      assignedSite: 'Pit Alpha - Bench Level 4',
      operatorDriverName: 'Ranjan Patra',
      engineHoursTotal: 8420.5,
      fuelLevelPercent: 78,
      fuelConsumptionRate: 38.5, // L/hr
      payloadCapacityMt: 45.0,
      fitnessValidUntil: '2027-05-15',
      insuranceValidUntil: '2027-03-20',
      pucValidUntil: '2027-01-10',
      lastServiceDate: '2026-08-25',
      nextServiceDueHours: 8500.0,
      operationalStatus: 'ACTIVE_HAULING',
      currentLat: 21.8124,
      currentLng: 85.3421
    },
    {
      id: 'mac-2',
      assetTag: 'DUMP-KOM-785-04',
      registrationNo: 'OD-09-TR-4491',
      assetType: 'DUMPER',
      makeModel: 'Komatsu HD785-7 (100 Ton Heavy Off-Highway)',
      assignedSite: 'Main Haul Road Sector 2',
      operatorDriverName: 'Pradeep Naik',
      engineHoursTotal: 11240.0,
      fuelLevelPercent: 64,
      fuelConsumptionRate: 42.0, // L/hr
      payloadCapacityMt: 100.0,
      fitnessValidUntil: '2027-08-10',
      insuranceValidUntil: '2027-06-15',
      pucValidUntil: '2027-02-28',
      lastServiceDate: '2026-08-18',
      nextServiceDueHours: 11500.0,
      operationalStatus: 'ACTIVE_HAULING',
      currentLat: 21.8156,
      currentLng: 85.3489
    },
    {
      id: 'mac-3',
      assetTag: 'TIPPER-TATA-2830-10',
      registrationNo: 'OD-09-EQ-4491',
      assetType: 'TIPPER',
      makeModel: 'Tata Prima 2830.K Heavy Tipper (16 Cum Box)',
      assignedSite: 'Weighbridge Inbound Gate 1',
      operatorDriverName: 'Rajesh Mohanty',
      engineHoursTotal: 4820.0,
      fuelLevelPercent: 85,
      fuelConsumptionRate: 2.4, // KMPL
      payloadCapacityMt: 32.0,
      fitnessValidUntil: '2027-02-14',
      insuranceValidUntil: '2027-01-20',
      pucValidUntil: '2026-12-15',
      lastServiceDate: '2026-09-01',
      nextServiceDueHours: 5000.0,
      operationalStatus: 'AT_WEIGHBRIDGE',
      currentLat: 21.8210,
      currentLng: 85.3540
    },
    {
      id: 'mac-4',
      assetTag: 'LOADER-VOLVO-L250',
      registrationNo: 'HEMM-OD-09-08',
      assetType: 'WHEEL_LOADER',
      makeModel: 'Volvo L250H Heavy Wheel Loader (6.5 Cum)',
      assignedSite: 'Stockpile Yard A',
      operatorDriverName: 'Manoj Tripathy',
      engineHoursTotal: 6310.0,
      fuelLevelPercent: 52,
      fuelConsumptionRate: 26.5, // L/hr
      payloadCapacityMt: 35.0,
      fitnessValidUntil: '2027-04-10',
      insuranceValidUntil: '2027-05-18',
      pucValidUntil: '2026-11-30',
      lastServiceDate: '2026-08-20',
      nextServiceDueHours: 6500.0,
      operationalStatus: 'ACTIVE_HAULING',
      currentLat: 21.8180,
      currentLng: 85.3465
    }
  ]);

  // Drivers Subject
  private driversSubject = new BehaviorSubject<MiningDriver[]>([
    {
      id: 'drv-1',
      driverCode: 'DRV-MINE-101',
      fullName: 'Rajesh Mohanty',
      phoneNumber: '+91 98610 12345',
      licenseNumber: 'DL-OD-2019-88123',
      licenseValidUntil: '2029-08-14',
      aadhaarMasked: 'XXXX-XXXX-4412',
      miningSafetyPassNo: 'DGMS-PASS-9041',
      medicalFitnessExpiry: '2027-06-30',
      assignedVehicleNo: 'OD-09-EQ-4491',
      dutyStatus: 'ON_DUTY_HAULING',
      safetyScoreRating: 4.9,
      speedViolationsCount: 0,
      totalTripsCompleted: 1420
    },
    {
      id: 'drv-2',
      driverCode: 'DRV-MINE-102',
      fullName: 'Pradeep Naik',
      phoneNumber: '+91 94370 88912',
      licenseNumber: 'DL-OD-2018-44912',
      licenseValidUntil: '2028-11-20',
      aadhaarMasked: 'XXXX-XXXX-9918',
      miningSafetyPassNo: 'DGMS-PASS-8842',
      medicalFitnessExpiry: '2027-04-15',
      assignedVehicleNo: 'OD-09-TR-4491',
      dutyStatus: 'ON_DUTY_HAULING',
      safetyScoreRating: 4.8,
      speedViolationsCount: 1,
      totalTripsCompleted: 980
    },
    {
      id: 'drv-3',
      driverCode: 'DRV-MINE-103',
      fullName: 'Gurmit Singh',
      phoneNumber: '+91 94311 55678',
      licenseNumber: 'DL-JH-2017-44012',
      licenseValidUntil: '2030-01-25',
      aadhaarMasked: 'XXXX-XXXX-2234',
      miningSafetyPassNo: 'DGMS-PASS-7719',
      medicalFitnessExpiry: '2027-07-20',
      assignedVehicleNo: 'JH-04-TR-9921',
      dutyStatus: 'ON_DUTY_HAULING',
      safetyScoreRating: 4.7,
      speedViolationsCount: 2,
      totalTripsCompleted: 1840
    },
    {
      id: 'drv-4',
      driverCode: 'DRV-MINE-104',
      fullName: 'Ranjan Patra',
      phoneNumber: '+91 98612 99441',
      licenseNumber: 'DL-OD-2016-11094',
      licenseValidUntil: '2027-09-12',
      aadhaarMasked: 'XXXX-XXXX-5561',
      miningSafetyPassNo: 'DGMS-PASS-6610',
      medicalFitnessExpiry: '2027-02-18',
      assignedVehicleNo: 'HEMM-OD-09-01',
      dutyStatus: 'ON_DUTY_HAULING',
      safetyScoreRating: 4.95,
      speedViolationsCount: 0,
      totalTripsCompleted: 2100
    }
  ]);

  // Geofence Sites Subject
  private sitesSubject = new BehaviorSubject<MiningSiteGeofence[]>([
    {
      id: 'ste-1',
      siteCode: 'GEO-PIT-ALPHA',
      siteName: 'Barbil Iron Ore Pit Alpha (Extraction Zone)',
      leaseNumber: 'ML-OD-2018-8812',
      zoneType: 'PIT',
      centerLat: 21.8124,
      centerLng: 85.3421,
      geofenceRadiusMeters: 800.0,
      activeVehiclesInside: 18,
      alertOnBreach: true,
      status: 'OPERATIONAL'
    },
    {
      id: 'ste-2',
      siteCode: 'GEO-CRUSHER-01',
      siteName: 'Primary Gyratory Crusher & Screening Plant',
      leaseNumber: 'ML-OD-2018-8812',
      zoneType: 'CRUSHER',
      centerLat: 21.8160,
      centerLng: 85.3460,
      geofenceRadiusMeters: 350.0,
      activeVehiclesInside: 8,
      alertOnBreach: false,
      status: 'OPERATIONAL'
    },
    {
      id: 'ste-3',
      siteCode: 'GEO-WEIGH-01',
      siteName: 'Automated RFID Weighbridge & e-Ravanna Gate',
      leaseNumber: 'ML-OD-2018-8812',
      zoneType: 'WEIGHBRIDGE_OUT',
      centerLat: 21.8210,
      centerLng: 85.3540,
      geofenceRadiusMeters: 200.0,
      activeVehiclesInside: 5,
      alertOnBreach: true,
      status: 'OPERATIONAL'
    },
    {
      id: 'ste-4',
      siteCode: 'GEO-RAIL-SIDING',
      siteName: 'Barbil Railway Siding Bulk Loading Terminal',
      leaseNumber: 'RL-OD-2020-04',
      zoneType: 'RAIL_SIDING',
      centerLat: 21.8300,
      centerLng: 85.3700,
      geofenceRadiusMeters: 600.0,
      activeVehiclesInside: 12,
      alertOnBreach: false,
      status: 'OPERATIONAL'
    }
  ]);

  // Live Telematics Subject
  private liveVehiclesSubject = new BehaviorSubject<LiveMiningVehicle[]>([
    {
      vehicleNumber: 'OD-09-EQ-4491',
      biltyNumber: 'BLT-MINE-2026-9041',
      driverName: 'Rajesh Mohanty',
      cargoType: 'Iron Ore Lumps (32.3 MT)',
      currentLat: 21.8210,
      currentLng: 85.3540,
      speedKmh: 42,
      fuelPercent: 85,
      currentGeofence: 'Weighbridge Gate 1 Outbound',
      geofenceStatus: 'OUTSIDE_MINE_GEOFENCE',
      etaDestinationHours: 4.2,
      routeOrigin: 'Barbil Iron Pit Alpha',
      routeDestination: 'Angul Industrial Pellet Plant',
      status: 'IN_TRANSIT',
      lastPingTime: '10 sec ago'
    },
    {
      vehicleNumber: 'JH-04-TR-9921',
      biltyNumber: 'BLT-MINE-2026-9042',
      driverName: 'Gurmit Singh',
      cargoType: 'Thermal Coal G11 (36.2 MT)',
      currentLat: 24.8100,
      currentLng: 87.2400,
      speedKmh: 54,
      fuelPercent: 68,
      currentGeofence: 'NH-80 Highway Corridor',
      geofenceStatus: 'OUTSIDE_MINE_GEOFENCE',
      etaDestinationHours: 2.1,
      routeOrigin: 'Rajmahal Open Cast Mine',
      routeDestination: 'NTPC Farakka Power Siding',
      status: 'IN_TRANSIT',
      lastPingTime: '25 sec ago'
    },
    {
      vehicleNumber: 'CG-17-AB-5531',
      biltyNumber: 'BLT-MINE-2026-9043',
      driverName: 'Dharamveer Verma',
      cargoType: 'Iron Ore Fines (35.3 MT)',
      currentLat: 17.6868,
      currentLng: 83.2185,
      speedKmh: 0,
      fuelPercent: 42,
      currentGeofence: 'Visakhapatnam Port Berth 5 Geofence',
      geofenceStatus: 'INSIDE_DESTINATION',
      etaDestinationHours: 0.0,
      routeOrigin: 'Bailadila Deposit 14 Pit',
      routeDestination: 'Visakhapatnam Port Berth 5',
      status: 'UNLOADED_POD',
      lastPingTime: '1 min ago'
    }
  ]);

  // Geofence Alerts Subject
  private alertsSubject = new BehaviorSubject<GeofenceAlert[]>([
    {
      id: 'alt-101',
      type: 'GEOFENCE_EXIT',
      severity: 'INFO',
      vehicleNumber: 'OD-09-EQ-4491',
      title: 'Mine Site Gate Exit Event (Transit Started)',
      description: 'Vehicle cleared Weighbridge Outbound & exited Barbil Mine Lease Boundary ML-OD-2018-8812 with verified e-Ravanna pass.',
      timestamp: '12 Mins ago'
    },
    {
      id: 'alt-102',
      type: 'SPEED_WARNING',
      severity: 'WARNING',
      vehicleNumber: 'JH-04-TR-9921',
      title: 'Haul Road Speed Limit Exceeded (38 Km/h vs 30 Km/h Limit)',
      description: 'Overspeeding detected on Pit Haul Road Ramp 3. Driver alert buzzer triggered.',
      timestamp: '28 Mins ago'
    },
    {
      id: 'alt-103',
      type: 'UNAUTHORIZED_STOP',
      severity: 'CAUTION',
      vehicleNumber: 'OR-04-XX-1120',
      title: 'Route Deviation / Stationary on NH-520',
      description: 'Vehicle stationary for > 20 mins outside authorized mineral transportation corridor.',
      timestamp: '45 Mins ago'
    }
  ]);

  private shipmentsSubject = new BehaviorSubject<LiveShipmentTracking[]>([
    {
      id: 'shp-1',
      shipmentNumber: 'SHP-BLR-2026-8841',
      lrNumber: 'LR-BLR-2026-9041',
      vehicleNo: 'KA-01-EQ-4491',
      driverName: 'Ramesh Kumar',
      driverPhone: '+91 98765 43210',
      transporterName: 'Royal India Transports (GTA)',
      origin: 'Bengaluru Peenya Hub (Karnataka)',
      destination: 'Chennai Guindy Warehouse (Tamil Nadu)',
      currentLocation: 'Krishnagiri NH-44 Toll Plaza (Tamil Nadu)',
      lastTollPlaza: 'Krishnagiri Plaza (Lane 04 - FASTag Auto-Debit)',
      lastTollTime: '11:15 AM Today',
      speedKmH: 62,
      etaHours: 3.5,
      progressPercent: 68,
      temperatureCelsius: 4.2,
      cargoWeightKg: 4500,
      status: 'IN_TRANSIT',
      lat: 12.5266,
      lng: 78.2146
    },
    {
      id: 'shp-2',
      shipmentNumber: 'SHP-PUN-2026-9912',
      lrNumber: 'LR-PUN-2026-8812',
      vehicleNo: 'MH-12-PQ-9876',
      driverName: 'Suresh Patil',
      driverPhone: '+91 91234 56789',
      transporterName: 'VRL Logistics Ltd',
      origin: 'Pune Chakan MIDC (Maharashtra)',
      destination: 'Ahmedabad Sanand Depot (Gujarat)',
      currentLocation: 'Vapi NH-48 Border Checkpost (Gujarat)',
      lastTollPlaza: 'Vapi Toll Plaza (Lane 02 - FASTag Approved)',
      lastTollTime: '10:45 AM Today',
      speedKmH: 58,
      etaHours: 5.2,
      progressPercent: 82,
      cargoWeightKg: 8900,
      status: 'IN_TRANSIT',
      lat: 20.3712,
      lng: 72.9038
    }
  ]);

  getLiveShipments(): Observable<LiveShipmentTracking[]> {
    return this.shipmentsSubject.asObservable();
  }

  // Observables
  getBilties(): Observable<IndianBilty[]> {
    return this.biltiesSubject.asObservable();
  }

  getStockpiles(): Observable<MiningStockpile[]> {
    return this.stockpilesSubject.asObservable();
  }

  getMachinery(): Observable<MiningMachinery[]> {
    return this.machinerySubject.asObservable();
  }

  getDrivers(): Observable<MiningDriver[]> {
    return this.driversSubject.asObservable();
  }

  getSites(): Observable<MiningSiteGeofence[]> {
    return this.sitesSubject.asObservable();
  }

  getLiveVehicles(): Observable<LiveMiningVehicle[]> {
    return this.liveVehiclesSubject.asObservable();
  }

  getAlerts(): Observable<GeofenceAlert[]> {
    return this.alertsSubject.asObservable();
  }

  private apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) {
    this.syncInitialDataFromBackend();
  }

  private syncInitialDataFromBackend(): void {
    // Fetch bilties from backend
    this.http.get<{ data: IndianBilty[] }>(`${this.apiUrl}/bilties`).pipe(
      catchError(() => of({ data: [] }))
    ).subscribe(res => {
      if (res && res.data && res.data.length > 0) {
        this.biltiesSubject.next(res.data);
      }
    });

    // Fetch sites from backend
    this.http.get<MiningSiteGeofence[]>(`${this.apiUrl}/mining/sites`).pipe(
      catchError(() => of([]))
    ).subscribe(sites => {
      if (sites && sites.length > 0) {
        this.sitesSubject.next(sites);
      }
    });

    // Fetch machinery from backend
    this.http.get<MiningMachinery[]>(`${this.apiUrl}/mining/machinery`).pipe(
      catchError(() => of([]))
    ).subscribe(machinery => {
      if (machinery && machinery.length > 0) {
        this.machinerySubject.next(machinery);
      }
    });

    // Fetch drivers from backend
    this.http.get<MiningDriver[]>(`${this.apiUrl}/mining/drivers`).pipe(
      catchError(() => of([]))
    ).subscribe(drivers => {
      if (drivers && drivers.length > 0) {
        this.driversSubject.next(drivers);
      }
    });

    // Fetch stockpiles from backend
    this.http.get<MiningStockpile[]>(`${this.apiUrl}/mining/stockpiles`).pipe(
      catchError(() => of([]))
    ).subscribe(stockpiles => {
      if (stockpiles && stockpiles.length > 0) {
        this.stockpilesSubject.next(stockpiles);
      }
    });

    // Fetch telematics from backend
    this.http.get<{ data: LiveMiningVehicle[] }>(`${this.apiUrl}/telematics/live-vehicles`).pipe(
      catchError(() => of({ data: [] }))
    ).subscribe(res => {
      if (res && res.data && res.data.length > 0) {
        this.liveVehiclesSubject.next(res.data);
      }
    });
  }

  // Bilty Operations
  addBilty(bilty: IndianBilty): void {
    const list = this.biltiesSubject.getValue();
    this.biltiesSubject.next([bilty, ...list]);
    
    // Save to backend REST API
    this.http.post(`${this.apiUrl}/bilties`, bilty).pipe(
      catchError(err => of(null))
    ).subscribe();
  }

  updateBiltyStatus(biltyId: string, newStatus: IndianBilty['status']): void {
    const list = this.biltiesSubject.getValue().map(item => {
      if (item.id === biltyId) {
        return { ...item, status: newStatus };
      }
      return item;
    });
    this.biltiesSubject.next(list);

    // Sync status to backend
    this.http.put(`${this.apiUrl}/bilties/${biltyId}/status`, { status: newStatus }).pipe(
      catchError(err => of(null))
    ).subscribe();
  }

  // Stockpile update
  updateStockpileQuantity(stockpileId: string, deltaMt: number): void {
    const list = this.stockpilesSubject.getValue().map(item => {
      if (item.id === stockpileId) {
        return { ...item, currentQuantityMt: item.currentQuantityMt + deltaMt };
      }
      return item;
    });
    this.stockpilesSubject.next(list);
  }
}

