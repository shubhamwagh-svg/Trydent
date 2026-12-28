export type VehicleStatus =
  | 'Expected'
  | 'Checked In'
  | 'At Weighbridge'
  | 'At Dock'
  | 'Ready for Exit'
  | 'On Hold'
  | 'Exited';

export type VehiclePurpose =
  | 'Inbound Produce'
  | 'Export Dispatch'
  | 'Empty Container'
  | 'Packaging Supply'
  | 'Maintenance / Service';

export type WeighStatus =
  | 'Pending'
  | 'Gross Recorded'
  | 'Verified'
  | 'Discrepancy'
  | 'Re-weigh Required';

export interface GatePassRecord {
  id: string;                 // GP-2026-201
  passNo: string;             // PASS-2026-201
  vehicleNo: string;          // MH15 EG 4821
  vehicleType: string;
  purpose: VehiclePurpose;
  cropOrCargo: string;
  partyName: string;          // Grower / Exporter / Transporter
  driverName: string;
  driverMobile: string;
  licenseNo: string;
  dockBay: string;
  entryDate: string;          // YYYY-MM-DD
  entryTime: string;          // HH:mm
  exitTime?: string;          // HH:mm
  turnaroundMin?: number;
  sealNo?: string;
  securityCheckOk: boolean;
  status: VehicleStatus;
  statusReason?: string;
  remarks?: string;
}

export interface WeighTicketRecord {
  id: string;                 // WB-2026-301
  gatePassId: string;         // FK -> GatePassRecord.id
  vehicleNo: string;
  partyName: string;
  cropOrCargo: string;
  lane: string;
  operator: string;
  weighedDate: string;
  weighedTime: string;
  expectedMt: number;
  grossMt: number;
  tareMt: number;
  netMt: number;              // Auto: gross - tare
  varianceMt: number;         // Auto: net - expected
  variancePct: number;        // Auto: (variance / expected) * 100
  status: WeighStatus;
  verifiedBy?: string;
  verifiedAt?: string;
  remarks?: string;
}

export interface PersistedGateState {
  passes: GatePassRecord[];
  tickets: WeighTicketRecord[];
}
