import { Injectable, signal } from '@angular/core';
import { NavItem } from '../models/navigation.model';

@Injectable({
  providedIn: 'root',
})
export class NavigationService {
  readonly menuItems = signal<readonly NavItem[]>([
    {
      id: 'dashboard',
      label: 'Dashboard',
      route: '/dashboard',
      icon: 'dashboard',
      description: 'Executive overview and operational command center.',
    },
    {
      id: 'grower-procurement',
      label: 'Grower & Procurement',
      route: '/grower-procurement',
      icon: 'sprout',
      description: 'Farmer onboarding, procurement, intake & traceability.',
      children: [
        { id: 'gp-overview', label: 'Overview', route: '/grower-procurement/overview' },
        { id: 'gp-growers', label: 'Grower & Farm Master', route: '/grower-procurement/growers' },
        { id: 'gp-harvest', label: 'Harvest Planning', route: '/grower-procurement/harvest' },
        { id: 'gp-grn', label: 'Inbound Receipt (GRN)', route: '/grower-procurement/grn' },
        { id: 'gp-qc', label: 'Quality & Hold', route: '/grower-procurement/qc-hold' },
        { id: 'gp-packing', label: 'Packing & Palletization', route: '/grower-procurement/packing' },
        { id: 'gp-settlement', label: 'Grading & Settlement', route: '/grower-procurement/settlement' },
        { id: 'gp-reports', label: 'Reports & Registers', route: '/grower-procurement/reports' },
      ],
    },
    {
      id: 'processing-packhouse',
      label: 'Processing & Packhouse',
      route: '/processing-packhouse',
      icon: 'processing',
      description: 'Intake, grading, packing and production visibility.',
    },
    {
      id: 'quality-lab',
      label: 'Quality & Laboratory',
      route: '/quality-lab',
      icon: 'quality',
      description: 'Quality checks, lab testing and compliance.',
    },
    {
      id: 'warehouse-cold-chain',
      label: 'Cold Chain WMS',
      route: '/warehouse-cold-chain',
      icon: 'warehouse',
      description: 'Cold storage, inventory, temperature monitoring.',
      children: [
        { id: 'wms-rooms', label: 'Cold Rooms & IoT', route: '/warehouse-cold-chain', queryParams: { tab: 'rooms' } },
        { id: 'wms-inbound', label: 'Inbound ERP & Bilty', route: '/warehouse-cold-chain', queryParams: { tab: 'inbound' } },
        { id: 'wms-packing', label: 'Packing & Pallets', route: '/warehouse-cold-chain', queryParams: { tab: 'packing' } },
        { id: 'wms-qc', label: 'QC & Holds', route: '/warehouse-cold-chain', queryParams: { tab: 'qc' } },
        { id: 'wms-vision', label: 'Vision AI Forklift', route: '/warehouse-cold-chain', queryParams: { tab: 'vision' } },
        { id: 'wms-bins', label: 'Chambers & Bins', route: '/warehouse-cold-chain', queryParams: { tab: 'bins' } },
        { id: 'wms-stock', label: 'Inventory & FEFO', route: '/warehouse-cold-chain', queryParams: { tab: 'stock' } },
        { id: 'wms-outbound', label: 'Outbound CFS ERP', route: '/warehouse-cold-chain', queryParams: { tab: 'outbound' } },
        { id: 'wms-gst', label: 'GST & Tax Invoices', route: '/warehouse-cold-chain', queryParams: { tab: 'gst' } },
        { id: 'wms-ops', label: 'Cycle Count & Returns', route: '/warehouse-cold-chain', queryParams: { tab: 'ops' } },
        { id: 'wms-masters', label: 'Masters & Settlement', route: '/warehouse-cold-chain', queryParams: { tab: 'masters' } },
      ],
    },
    {
      id: 'gate-appointments',
      label: 'Smart Gate & Weighbridge',
      route: '/gate-appointments',
      icon: 'gate',
      description: 'Vehicle check-in, weighing, security & automated entry.',
      children: [
        { id: 'gate-overview', label: 'Overview', route: '/gate-appointments/overview' },
        { id: 'gate-entries', label: 'Gate Entries & Passes', route: '/gate-appointments/gate' },
        { id: 'gate-weighbridge', label: 'Weighbridge', route: '/gate-appointments/weighbridge' },
        { id: 'gate-reports', label: 'Gate Reports', route: '/gate-appointments/reports' },
      ],
    },
    {
      id: 'cfs',
      label: 'CFS',
      route: '/cfs-yard',
      externalUrl: 'https://cfs.prosperinfotech.com/login',
      icon: 'container',
      description: 'Open Prosper CFS Portal.',
    },
    {
      id: 'cfs-yard',
      label: 'YMS / Yard',
      route: '/cfs-yard',
      externalUrl: 'https://yms.alltechlogistics.com/#/',
      icon: 'cfs',
      description: 'Open Yard Management System (YMS).',
    },
    {
      id: 'transportation',
      label: 'Transportation / Prosper TMS',
      route: '/transportation',
      icon: 'transportation',
      description: 'Fleet, trailer & container tracking with real-time visibility.',
      children: [
        { id: 'tms-dashboard', label: 'Dashboard', route: '/transportation/dashboard' },
        { id: 'tms-tracking', label: 'Live GPS Tracking', route: '/transportation/live-tracking' },
        { id: 'tms-trips', label: 'Trips', route: '/transportation/trips' },
        { id: 'tms-requests', label: 'Transport Requests', route: '/transportation/transport-requests' },
        { id: 'tms-load', label: 'Load Planning', route: '/transportation/load-planning' },
        { id: 'tms-vehicles', label: 'Vehicles', route: '/transportation/vehicles' },
        { id: 'tms-drivers', label: 'Drivers', route: '/transportation/drivers' },
        { id: 'tms-trailers', label: 'Trailers', route: '/transportation/trailers' },
        { id: 'tms-billing', label: 'Freight Billing', route: '/transportation/billing' },
        { id: 'tms-reports', label: 'Reports', route: '/transportation/reports' },
        { id: 'tms-epod', label: 'Proof of Delivery (ePOD)', route: '/transportation/proof-of-delivery' },
        { id: 'tms-alerts', label: 'Transport Alerts', route: '/transportation/alerts' },
        { id: 'tms-audit', label: 'Audit Logs', route: '/transportation/audit' },
      ],
    },
    {
      id: 'commercial',
      label: 'Customer, Commercial & Partner Portal',
      route: '/commercial',
      icon: 'commercial',
      description: 'Orders, inventory, shipments and customer collaboration.',
      children: [
        { id: 'com-overview', label: 'Home / Overview', route: '/commercial', queryParams: { tab: 'overview' } },
        { id: 'com-bookings', label: 'Bookings & Orders', route: '/commercial', queryParams: { tab: 'bookings' } },
        { id: 'com-shipments', label: 'Shipments & Customs', route: '/commercial', queryParams: { tab: 'shipments' } },
        { id: 'com-inventory', label: 'Inventory (Live WMS)', route: '/commercial', queryParams: { tab: 'inventory' } },
        { id: 'com-documents', label: 'Document Repository', route: '/commercial', queryParams: { tab: 'documents' } },
        { id: 'com-approvals', label: 'Approval Workflow', route: '/commercial', queryParams: { tab: 'approvals' } },
        { id: 'com-tariff', label: 'Tariff Engine', route: '/commercial', queryParams: { tab: 'tariff' } },
        { id: 'com-invoices', label: 'GST & Export Invoices', route: '/commercial', queryParams: { tab: 'invoices' } },
        { id: 'com-reports', label: 'Reports & Controls', route: '/commercial', queryParams: { tab: 'reports' } },
      ],
    },
    {
      id: 'smart-facility',
      label: 'Smart Facility & Security',
      route: '/smart-facility',
      externalUrl: 'https://cfs.prosperassettracking.com/prospervms/login',
      icon: 'shield-alert',
      description: 'Open Prosper VMS / Smart Facility & Security Portal.',
    },
    {
      id: 'alerts-actions',
      label: 'Alerts & Actions',
      route: '/alerts-actions',
      icon: 'alerts',
      description: 'Operational exceptions, SLA escalations, and action tracking.',
    },
  ]);

  readonly currentTitle = signal<string>('Dashboard');
  readonly currentSection = signal<string>('Operations');
  readonly facilities = [
    'All Facilities',
    'Nashik Hub',
    'Solapur Hub',
    'Ratnagiri Packhouse',
    'JNPT CFS',
  ] as const;
  readonly selectedFacility = signal<string>('All Facilities');

  setCurrentPage(title: string, section = 'Operations'): void {
    this.currentTitle.set(title);
    this.currentSection.set(section);
  }

  setFacility(facility: string): void {
    this.selectedFacility.set(facility);
  }
}
