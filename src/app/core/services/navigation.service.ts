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
    },
    {
      id: 'gate-appointments',
      label: 'Smart Gate & Weighbridge',
      route: '/gate-appointments',
      icon: 'gate',
      description: 'Vehicle check-in, weighing, security & automated entry.',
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
    },
    {
      id: 'cfs-yard',
      label: 'YMS / CFS / Yard',
      route: '/cfs-yard',
      icon: 'cfs',
      description: 'Yard visibility, container tracking and intelligent moves.',
    },
    {
      id: 'transportation',
      label: 'Transportation / Prosper TMS',
      route: '/transportation',
      icon: 'transportation',
      description: 'Fleet, trailer & container tracking with real-time visibility.',
      children: [
        { id: 'tms-dashboard', label: '1. Dashboard', route: '/transportation/dashboard' },
        { id: 'tms-live-tracking', label: '2. Live Tracking', route: '/transportation/live-tracking' },
        { id: 'tms-trips', label: '3. Trips', route: '/transportation/trips' },
        { id: 'tms-requests', label: '4. Requests', route: '/transportation/transport-requests' },
        { id: 'tms-vehicles', label: '5. Vehicles', route: '/transportation/vehicles' },
        { id: 'tms-drivers', label: '6. Drivers', route: '/transportation/drivers' },
        { id: 'tms-billing', label: '7. Freight Billing', route: '/transportation/billing' },
        { id: 'tms-epod', label: '8. ePOD & Docs', route: '/transportation/proof-of-delivery' },
        { id: 'tms-reports', label: '9. Reports', route: '/transportation/reports' },
      ],
    },
    {
      id: 'commercial',
      label: 'Customer, Commercial & Partner Portal',
      route: '/commercial',
      icon: 'commercial',
      description: 'Orders, inventory, shipments and customer collaboration.',
    },
    {
      id: 'smart-facility',
      label: 'Smart Facility & Security',
      route: '/smart-facility',
      icon: 'quality',
      description: 'Visitor QR passes, watchlist alerts & safety cameras.',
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
