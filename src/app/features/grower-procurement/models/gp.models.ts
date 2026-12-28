export type CropType =
  | 'Table Grapes'
  | 'Pomegranate'
  | 'Mango'
  | 'Banana'
  | 'Nagpur Orange';

export type ApedaScheme = 'GrapeNet' | 'AnarNet' | 'MangoNet' | 'HortiNet';

export type BatchStatus =
  | 'Received'
  | 'Under QC'
  | 'Cleared'
  | 'On Hold'
  | 'Rejected'
  | 'Graded'
  | 'In Packing'
  | 'Palletized'
  | 'Ready for Dispatch'
  | 'Dispatched';

export interface Grower {
  id: string;
  name: string;
  type: 'Individual Farmer' | 'FPO' | 'Co-operative' | 'Contract Estate';
  contactPerson: string;
  phone: string;
  email?: string;
  district: string;
  taluka: string;
  village?: string;
  plotId: string;
  secondaryPlots?: string;
  gps?: string;
  acreage: number;
  primaryCrop: CropType;
  variety: string;
  scheme: ApedaScheme;
  apedaId: string;
  globalGapCert: string;
  globalGapExpiry: string;
  organicCertified: boolean;
  bankAccountHolder?: string;
  bankName?: string;
  bankAccountNo?: string;
  ifscCode?: string;
  upiId: string;
  bankStatus: 'Verified' | 'Pending' | 'Rejected';
  status: 'Active' | 'KYC Pending' | 'Suspended' | 'Inactive';
  remarks?: string;
  createdAt: string;
}

export interface HarvestPlan {
  id: string;
  growerId: string;
  plotId: string;
  crop: CropType;
  variety: string;
  harvestDate: string;
  timeSlot: string;
  expectedMt: number;
  crateType: string;
  estimatedCrates: number;
  mrlStatus: 'Pending' | 'Sample Sent' | 'Cleared / Ready' | 'Failed / Hold';
  labSampleDate?: string;
  vehicleType: string;
  targetColdRoom: string;
  fieldOfficer: string;
  status: 'Planned' | 'Confirmed' | 'Harvested' | 'Dispatched to Hub' | 'Cancelled';
  convertedBatchId?: string;
  remarks?: string;
}

export interface BatchGRN {
  id: string;
  grnNo: string;
  harvestPlanId?: string;
  sourceType: 'Harvest Plan' | 'Walk-in';
  growerId: string;
  plotId: string;
  crop: CropType;
  variety: string;
  scheme: ApedaScheme;
  apedaId: string;
  receivedDate: string;
  receivedTime: string;
  vehicleNo: string;
  vehicleType: string;
  transporter?: string;
  driverName: string;
  driverMobile: string;
  receivingBay: string;
  weighbridgeSlipNo?: string;
  crateType: string;
  cratesCount: number;
  grossMt: number;
  tareMt: number;
  netMt: number;
  arrivalTempC: number;
  coldRoom: string;
  docsChecked: {
    challan: boolean;
    sprayDiary: boolean;
    apedaForm: boolean;
    hygieneOk: boolean;
  };
  status: BatchStatus;
  currentHoldReason?: string;
  latestRemark?: string;
  remarks?: string;
}

export interface QcInspection {
  id: string;
  batchId: string;
  inspectedAt: string;
  inspectorName: string;
  stage: string;
  brix: number;
  acidityPct?: number;
  fruitSize?: string;
  appearance: string;
  firmness: string;
  defectPct: number;
  decayPct: number;
  sampleSize: string;
  labName?: string;
  labRefNo?: string;
  mrlChemical?: string;
  mrlPpm?: number;
  mrlLimitPpm?: number;
  mrlResult: 'Pass' | 'Pending' | 'Warning / Exceeded' | 'N/A';
  outcome: 'Cleared' | 'Conditional Pass' | 'On Hold' | 'Rejected';
  reason?: string;
  remarks: string;
}

export interface StatusAuditLog {
  id: string;
  batchId: string;
  fromStatus: BatchStatus;
  toStatus: BatchStatus;
  reason?: string;
  remarks: string;
  changedBy: string;
  timestamp: string;
  sourceModule: string;
}

export interface GradeSettlement {
  id: string;
  batchId: string;
  gradingDate: string;
  supervisor: string;
  gradeAKg: number;
  gradeBKg: number;
  rejectKg: number;
  gradeAPct: number;
  gradeBPct: number;
  rejectPct: number;
  contractRatePerKg: number;
  gradeBFactor: number;
  deductionType: string;
  deductionAmount: number;
  deductionRemarks?: string;
  grossPayable: number;
  netPayable: number;
  settlementStatus: 'Pending Grading' | 'Ready for Approval' | 'Approved' | 'Paid';
  paymentMode: 'NEFT / RTGS' | 'UPI' | 'Bank Cheque' | 'Pending';
  utrRefNo?: string;
  paymentDate?: string;
  voucherNo: string;
  remarks?: string;
}

export interface PackingPalletRecord {
  id: string;
  batchId: string;
  packingDate: string;
  shift: string;
  line: string;
  supervisor: string;
  boxType: string;
  netWtPerCartonKg: number;
  cartonsPacked: number;
  totalPackedKg: number;
  wastageKg: number;
  lotCode: string;
  palletType: string;
  grossPalletKg: number;
  strappingOk: boolean;
  phytoStampOk: boolean;
  destination: string;
  buyerPoRef?: string;
  coldRoom: string;
  rackLocation: string;
  targetContainerNo?: string;
  status:
    | 'In Packing'
    | 'Packed'
    | 'Palletized'
    | 'Stored in Cold Room'
    | 'On Hold'
    | 'Ready for Dispatch'
    | 'Dispatched';
  remarks?: string;
}

export interface ToastMessage {
  readonly id: number;
  readonly text: string;
  readonly kind: 'success' | 'warning' | 'error' | 'info';
}

export interface PersistedGpState {
  growers: Grower[];
  harvestPlans: HarvestPlan[];
  batches: BatchGRN[];
  qcInspections: QcInspection[];
  auditLogs: StatusAuditLog[];
  settlements: GradeSettlement[];
  pallets: PackingPalletRecord[];
}
