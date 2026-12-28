import { ApedaScheme, BatchStatus, CropType } from '../models/gp.models';

export const DISTRICT_TALUKAS: Record<string, readonly string[]> = {
  Nashik: ['Pimpalgaon Baswant', 'Dindori', 'Niphad', 'Sinnar', 'Chandwad', 'Kalwan'],
  Solapur: ['Sangola', 'Barshi', 'Pandharpur'],
  Sangli: ['Tasgaon', 'Miraj', 'Atpadi'],
  Ratnagiri: ['Nachane', 'Ratnagiri'],
  Sindhudurg: ['Devgad / Jamsande', 'Vengurla'],
  Jalgaon: ['Raver', 'Yawal'],
  Pune: ['Baramati', 'Indapur'],
  Wardha: ['Ashti', 'Wardha'],
  Amravati: ['Warud', 'Morshi'],
  Nagpur: ['Katol', 'Narkhed'],
  Jalna: ['Jalna'],
  Latur: ['Latur'],
  Hingoli: ['Hingoli'],
};

export const DISTRICTS = Object.keys(DISTRICT_TALUKAS);

export interface CropConfig {
  readonly code: string;
  readonly scheme: ApedaScheme;
  readonly defaultRatePerKg: number;
  readonly defaultColdRoom: string;
  readonly safeTempMin: number;
  readonly safeTempMax: number;
  readonly varieties: readonly string[];
}

export const CROP_CONFIG: Record<CropType, CropConfig> = {
  'Table Grapes': {
    code: 'GP',
    scheme: 'GrapeNet',
    defaultRatePerKg: 115,
    defaultColdRoom: 'CR-1 Grapes (0-2°C)',
    safeTempMin: 0,
    safeTempMax: 4,
    varieties: ['Thompson Seedless', 'Flame Seedless', 'Sonaka', 'Sharad Seedless'],
  },
  Pomegranate: {
    code: 'PM',
    scheme: 'AnarNet',
    defaultRatePerKg: 135,
    defaultColdRoom: 'CR-2 Pomegranate (4-6°C)',
    safeTempMin: 4,
    safeTempMax: 8,
    varieties: ['Bhagwa'],
  },
  Mango: {
    code: 'MG',
    scheme: 'MangoNet',
    defaultRatePerKg: 420,
    defaultColdRoom: 'VHT Chamber B (12.5-14.5°C)',
    safeTempMin: 12,
    safeTempMax: 16,
    varieties: ['Alphonso / Hapus', 'Kesar'],
  },
  Banana: {
    code: 'BN',
    scheme: 'HortiNet',
    defaultRatePerKg: 26,
    defaultColdRoom: 'CR-3 Citrus/Banana (12-14°C)',
    safeTempMin: 12,
    safeTempMax: 15,
    varieties: ['Grand Naine G9'],
  },
  'Nagpur Orange': {
    code: 'OR',
    scheme: 'HortiNet',
    defaultRatePerKg: 58,
    defaultColdRoom: 'CR-3 Citrus/Banana (12-14°C)',
    safeTempMin: 6,
    safeTempMax: 12,
    varieties: ['Nagpur Santra'],
  },
};

export const CROPS: readonly CropType[] = Object.keys(CROP_CONFIG) as CropType[];
export const APEDA_SCHEMES: readonly ApedaScheme[] = ['GrapeNet', 'AnarNet', 'MangoNet', 'HortiNet'];

export const GROWER_TYPES = ['Individual Farmer', 'FPO', 'Co-operative', 'Contract Estate'] as const;
export const GROWER_STATUSES = ['Active', 'KYC Pending', 'Suspended', 'Inactive'] as const;
export const BANK_STATUSES = ['Verified', 'Pending', 'Rejected'] as const;
export const MRL_STATUSES = ['Pending', 'Sample Sent', 'Cleared / Ready', 'Failed / Hold'] as const;

export const HARVEST_TIME_SLOTS = [
  '05:30 - 08:30',
  '06:00 - 09:00',
  '07:00 - 10:00',
  '10:00 - 13:00',
  '14:00 - 17:00',
  '17:00 - 20:00',
] as const;

export const VEHICLE_TYPES = [
  'Reefer 12 MT',
  'Reefer 7 MT',
  'Insulated Van',
  'Open Crate Truck',
  'Pickup Bolero / Tempo',
] as const;

export const COLD_CHAMBERS = [
  'CR-1 Grapes (0-2°C)',
  'CR-2 Pomegranate (4-6°C)',
  'CR-3 Citrus/Banana (12-14°C)',
  'Pre-Cool Unit A (1-3°C)',
  'VHT Chamber B (12.5-14.5°C)',
  'Quarantine / Hold Bay CR-4',
] as const;

export const CRATE_TYPES: { readonly label: string; readonly kgPerCrate: number }[] = [
  { label: 'Ventilated Export Crate (20 kg)', kgPerCrate: 20 },
  { label: 'Stackable Lug (15 kg)', kgPerCrate: 15 },
  { label: 'Mango Field Crate (12 kg)', kgPerCrate: 12 },
  { label: 'Banana Bunch Stand (18 kg)', kgPerCrate: 18 },
  { label: 'Standard Plastic Crate (25 kg)', kgPerCrate: 25 },
];

export const RECEIVING_BAYS = [
  'Dock 01 - Inbound Grapes',
  'Dock 02 - Multi-Crop',
  'Dock 03 - Priority Reefer',
  'Dock 04 - Quarantine Inspection',
] as const;

export const BATCH_STATUSES: readonly BatchStatus[] = [
  'Received',
  'Under QC',
  'Cleared',
  'On Hold',
  'Rejected',
  'Graded',
  'In Packing',
  'Palletized',
  'Ready for Dispatch',
  'Dispatched',
];

export const STATUS_REASONS = [
  'EU MRL / Pesticide Residue Exceedance',
  'Arrival Pulp Temperature Out of Spec',
  'Visual Defects / Bruising / Decay High',
  'Low Sweetness (Brix Below Spec)',
  'Expired GlobalG.A.P. / Missing APEDA Docs',
  'Net Weight Discrepancy / Crate Shortage',
  'Moisture / Humidity / Condensation Issue',
  'Pending Lab Re-test (GC-MS/MS)',
  'Packaging / Label Compliance Issue',
  'Released After Lab Re-test Pass',
  'Released After Sorting / Rework',
  'Released After Certificate Renewal',
  'Other (See Remarks)',
] as const;

export const QC_STAGES = [
  'Receiving Dock Check',
  'Pre-Cooling Check',
  'Lab MRL Check',
  'Pre-Packing Check',
  'Post-Packing Final Check',
] as const;

export const QC_APPEARANCES = [
  'Excellent (Export Grade)',
  'Good (Minor Marks)',
  'Fair (Local / Grade B)',
  'Poor (High Defects / Reject)',
] as const;

export const QC_FIRMNESSS = [
  'Firm / Optimal',
  'Slightly Soft',
  'Soft / Over-ripe',
  'Immature / Hard',
] as const;

export const OPERATORS = [
  'Anushka Kulkarni',
  'Sneha Deshmukh',
  'Rajesh Patil',
  'Vikram Joshi',
  'Priya Nair',
  'Amit Shinde',
] as const;

export const DEDUCTION_TYPES = [
  'None',
  'Cooling Charges',
  'Crate Rental',
  'Transport Recovery',
  'Quality Penalty',
  'Advance Adjusted',
] as const;

export const PAYMENT_MODES = ['NEFT / RTGS', 'UPI', 'Bank Cheque', 'Pending'] as const;

export const PACKHOUSE_LINES = [
  'Line 1 - Grapes Sorting',
  'Line 2 - Pomegranate Wax/Grade',
  'Line 3 - Mango VHT & Tray',
  'Line 4 - Banana/Citrus Pack',
] as const;

export const SHIFTS = [
  'Morning A (06:00-14:00)',
  'Afternoon B (14:00-22:00)',
  'Night C (22:00-06:00)',
] as const;

export const BOX_TYPES: { readonly label: string; readonly netKg: number }[] = [
  { label: '4.5 kg Grape Carry-Bag Carton', netKg: 4.5 },
  { label: '5.0 kg Punnet Export Box', netKg: 5.0 },
  { label: '3.5 kg Pomegranate Tray Carton', netKg: 3.5 },
  { label: '10.0 kg Mango Export Box (Foam Net)', netKg: 10.0 },
  { label: '13.0 kg Banana Telescopic Carton', netKg: 13.0 },
  { label: '15.0 kg Citrus Waxed Carton', netKg: 15.0 },
];

export const PALLET_TYPES = [
  'Euro Wooden HT (800x1200 mm)',
  'US Standard HT (1000x1200 mm)',
  'Plastic Export Pallet',
  'Air-Freight Skid',
] as const;

export const DESTINATIONS = [
  'Rotterdam (NL)',
  'London Gateway (UK)',
  'Hamburg (DE)',
  'Jebel Ali (UAE)',
  'Singapore (SG)',
  'Colombo (LK)',
  'Domestic Modern Trade (Mumbai/Pune)',
] as const;

export const PACKING_STATUSES = [
  'In Packing',
  'Packed',
  'Palletized',
  'Stored in Cold Room',
  'On Hold',
  'Ready for Dispatch',
  'Dispatched',
] as const;
