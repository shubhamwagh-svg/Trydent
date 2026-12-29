import type { GatePass } from '../../gate-passes/gate-passes.component';

/** The three printed gate passes: loaded container in, empty container in, container out. */
export type PassKind = 'in-loaded' | 'in-empty' | 'out';

export interface PassField {
  label: string;
  value: string;
}
export interface PassColumn {
  label: string;
  key: string;
}

/** A gate pass laid out as the paper one. Values the API does not send are '' (shown as a dash). */
export interface PassDoc {
  kind: PassKind;
  number: string;
  company: { name: string; cin: string; address: string };
  title: string;
  subtitle: string;
  /** QR image (data: or https:), '' when not sent. */
  qr: string;
  left: PassField[];
  right: PassField[];
  columns: PassColumn[];
  rows: Record<string, string>[];
  bayNo: string;
  preparedBy: string;
}

/** Letterheads of the clients whose paper pass is known; any other client shows its name only. */
const LETTERHEADS: { match: RegExp; name: string; cin: string; address: string }[] = [
  {
    match: /sarveshwar/i,
    name: 'Sarveshwar Logistics Services Pvt. Ltd',
    cin: 'U63000MH2010PTC201671',
    address: 'Sarveshwar CFS, Dighode Circle, Village: Dighode, Taluka: Uran, District: Raigad-400702',
  },
];

const col = (key: string, label: string): PassColumn => ({ key, label: `GATE_PASS.${label}` });
const COLUMNS: Record<PassKind, PassColumn[]> = {
  'in-loaded': [
    col('sr', 'SR_NO'), col('joNo', 'JO_NO'), col('container', 'CONTAINER_NO'), col('size', 'SIZE'), col('type', 'TYPE'), col('cargoType', 'CARGO_TYPE'), col('load', 'STATUS'),
    col('scanType', 'SCAN_TYPE'), col('joType', 'JO_TYPE'), col('seal1', 'SEAL_1'), col('seal2', 'SEAL_2'), col('location', 'LOCATION'), col('remarks', 'REMARKS'),
  ],
  'in-empty': [
    col('sr', 'SR_NO'), col('container', 'CONTAINER_NO'), col('size', 'SIZE'), col('type', 'TYPE'), col('load', 'STATUS'), col('seal1', 'SEAL_NO'), col('tareWeight', 'TARE_WEIGHT'), col('remarks', 'REMARKS'),
  ],
  out: [
    col('container', 'CONTAINER_NO'), col('size', 'SIZE'), col('type', 'TYPE'), col('cargoType', 'CARGO_TYPE'), col('agentSeal', 'AGENT_SEAL'), col('customSeal', 'CUSTOM_SEAL'), col('packages', 'PKGS'),
    col('netWeight', 'NET_WEIGHT'), col('grossWeight', 'GROSS_WEIGHT'), col('viaNo', 'VIA_NO'), col('vessel', 'VESSEL'), col('pod', 'POD'), col('acHolder', 'AC_HOLDER'), col('line', 'SHIPPING_LINE'),
    col('invoiceValidity', 'INVOICE_VALIDITY'),
  ],
};

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
/** 17-Dec-2026 07:49, as printed. Text that is not a date is kept as sent. */
export function passDate(v: string): string {
  const d = new Date(v);
  if (!v || isNaN(d.getTime())) return v || '';
  const two = (n: number) => String(n).padStart(2, '0');
  return `${two(d.getDate())}-${MONTHS[d.getMonth()]}-${d.getFullYear()} ${two(d.getHours())}:${two(d.getMinutes())}`;
}

const titled = (v: string) => v.toLowerCase().replace(/_/g, ' ').replace(/\b\w/g, (c) => c.toUpperCase());
/** The first of these fields that has a value. */
const read = (o: any, ...keys: string[]): string => {
  for (const k of keys) {
    const v = o?.[k];
    if (v !== undefined && v !== null && String(v).trim() !== '') return String(v).trim();
  }
  return '';
};

export function passKind(p: GatePass): PassKind {
  if (p.gateType === 'GATE_OUT') return 'out';
  return /EMPTY/i.test(p.cargoStatus) ? 'in-empty' : 'in-loaded';
}

/**
 * The printed form of a gate pass. GET /gate-passes sends one container per row, so the rows with the same pass no.
 * (`all`) are its containers; a `containers` list on the pass is used when the API sends one.
 */
export function buildPassDoc(p: GatePass, all: GatePass[] = [], clientName = ''): PassDoc {
  const raw = p.raw ?? {};
  const kind = passKind(p);
  const head = LETTERHEADS.find((l) => l.match.test(clientName));
  const cycle = titled(p.cycleType);
  const empty = /EMPTY/i.test(p.cargoStatus);
  const load = empty ? 'Empty' : p.cargoStatus ? 'Loaded' : '';
  const words = (...w: string[]) => w.filter(Boolean).join(' ');

  const same = all.filter((x) => x.number && x.number === p.number && x.gateType === p.gateType);
  const passes = same.some((x) => x.container === p.container) ? same : [p];
  const sent: any[] =
    Array.isArray(raw.containers) && raw.containers.length
      ? raw.containers
      : passes.map((x) => ({ ...(x.raw ?? {}), containerNumber: x.container, containerSize: x.size, containerType: x.containerType }));
  const rows = sent.map((c, i) => ({
    sr: String(i + 1),
    joNo: read(c, 'joNo'),
    container: read(c, 'containerNumber', 'containerNo'),
    size: read(c, 'containerSize', 'size').replace(/\s*ft$/i, ''),
    type: read(c, 'containerType', 'type'),
    cargoType: read(c, 'cargoType'),
    load: read(c, 'loadType') || (empty ? 'Empty' : ''),
    scanType: read(c, 'scanType'),
    joType: read(c, 'joType'),
    seal1: read(c, 'sealNo'),
    seal2: read(c, 'sealNo2'),
    location: read(c, 'location'),
    remarks: read(c, 'remarks'),
    tareWeight: read(c, 'tareWeight'),
    agentSeal: read(c, 'agentSeal'),
    customSeal: read(c, 'customSeal'),
    packages: read(c, 'packages'),
    netWeight: read(c, 'netWeight'),
    grossWeight: read(c, 'grossWeight'),
    viaNo: read(c, 'viaNo') || read(raw, 'viaNo'),
    vessel: read(c, 'vesselName') || read(raw, 'vesselName'),
    pod: read(c, 'pod') || read(raw, 'pod'),
    acHolder: read(c, 'accountHolder') || read(raw, 'accountHolder'),
    line: read(c, 'lineName') || read(raw, 'lineName'),
    invoiceValidity: passDate(read(c, 'invoiceValidity') || read(raw, 'invoiceValidity')),
  }));

  const field = (label: string, value: string): PassField => ({ label: `GATE_PASS.${label}`, value });
  const no = field('PASS_NO', p.number);
  const date = field('PASS_DATE', passDate(read(raw, 'gatePassDate') || p.createdAt));
  const vehicle = field('VEHICLE_NO', read(raw, 'vehicleNo'));
  const transporter = field('TRANSPORTER', read(raw, 'transporter'));
  const customer = field('CUSTOMER_NAME', read(raw, 'customerName'));
  const line = read(raw, 'lineName');
  const sides: Record<PassKind, [PassField[], PassField[]]> = {
    out: [[no, vehicle, transporter, field('POL', read(raw, 'pol'))], [date]],
    'in-empty': [
      [no, customer, field('SHIPPING_LINE', line), field('PICKUP_LOCATION', read(raw, 'pickupLocation'))],
      [date, vehicle, transporter, field('BOOKING_NO', read(raw, 'bookingNo'))],
    ],
    'in-loaded': [
      [no, customer, field('PORT_NAME', read(raw, 'portName')), field('VESSEL_NAME', read(raw, 'vesselName')), field('LINE_NAME', line)],
      [date, vehicle, transporter, field('DRIVER_NAME', read(raw, 'driverName')), field('IMPORTER_NAME', read(raw, 'importerName'))],
    ],
  };
  const titles: Record<PassKind, [string, string]> = {
    out: [cycle || load ? words(cycle, load, 'Out - Gate Pass') : 'Gate Out Pass', p.movementCategory.toUpperCase().replace(/_/g, ' ')],
    'in-empty': ['Gate In', words(cycle, 'Empty Container')],
    'in-loaded': [words(cycle, 'Gate In'), words(load, 'Container In')],
  };
  const qr = read(raw, 'qrCode');

  return {
    kind,
    number: p.number,
    company: { name: head?.name ?? clientName, cin: head?.cin ?? '', address: head?.address ?? '' },
    title: titles[kind][0],
    subtitle: titles[kind][1],
    qr: /^(data:image\/|https:\/\/)/i.test(qr) ? qr : '',
    left: sides[kind][0],
    right: sides[kind][1],
    columns: COLUMNS[kind],
    rows,
    bayNo: read(raw, 'bayNo'),
    preparedBy: read(raw, 'preparedBy'),
  };
}
