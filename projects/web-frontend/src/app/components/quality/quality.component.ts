import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-quality',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Quality Assurance, Laboratory &amp; Export Compliance</h2>
        <p class="page-subtitle">Full agro-export QC: Physical/Chemical/Microbial tests, Sample Custody, Equipment Calibration, NCR/CAPA &amp; Printable CoA</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
        <button class="t-btn t-btn-primary t-btn-sm" (click)="showLabModal = true"><i class="fa-solid fa-flask"></i> Log Lab Test</button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showQcModal = true"><i class="fa-solid fa-clipboard-check"></i> Log QC Inspection</button>
      </div>
    </div>

    <!-- KPI Row -->
    <div class="kpi-strip-5" *ngIf="data">
      <div class="kpi-pastel-card green">
        <div class="kpi-top"><i class="fa-solid fa-circle-check" style="color:#10b981;"></i><span class="kpi-value">{{ data.summary.passRatePct }}%</span></div>
        <span class="kpi-label">QC Lot Pass Rate</span>
      </div>
      <div class="kpi-pastel-card red">
        <div class="kpi-top"><i class="fa-solid fa-hand" style="color:#dc2626;"></i><span class="kpi-value">{{ data.summary.holdCount }}</span></div>
        <span class="kpi-label">Quarantine / QC Holds</span>
      </div>
      <div class="kpi-pastel-card blue">
        <div class="kpi-top"><i class="fa-solid fa-flask-vial" style="color:#0b63ce;"></i><span class="kpi-value">{{ data.summary.labPassCount }} / {{ data.summary.labPassCount + data.summary.labFailCount }}</span></div>
        <span class="kpi-label">Lab Tests Passed</span>
      </div>
      <div class="kpi-pastel-card yellow">
        <div class="kpi-top"><i class="fa-solid fa-triangle-exclamation" style="color:#d97706;"></i><span class="kpi-value">{{ ncrs.length }}</span></div>
        <span class="kpi-label">Open NCR / CAPA Cases</span>
      </div>
      <div class="kpi-pastel-card purple">
        <div class="kpi-top"><i class="fa-solid fa-award" style="color:#6366f1;"></i><span class="kpi-value">{{ data.complianceDocs.length }}</span></div>
        <span class="kpi-label">Export Certificates / CoA</span>
      </div>
    </div>

    <!-- Sub-Tabs covering EVERY Lab & QA Function -->
    <div class="sub-tabs">
      <button class="sub-tab" [class.active]="tab === 'qc'" (click)="tab = 'qc'">QC Inspections</button>
      <button class="sub-tab" [class.active]="tab === 'lab'" (click)="tab = 'lab'">Lab Analysis (MRL / Micro / Chem)</button>
      <button class="sub-tab" [class.active]="tab === 'samples'" (click)="tab = 'samples'">Sample Custody &amp; Instruments</button>
      <button class="sub-tab" [class.active]="tab === 'ncr'" (click)="tab = 'ncr'">NCR &amp; CAPA ({{ ncrs.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'coa'" (click)="tab = 'coa'">CoA &amp; Compliance Docs</button>
    </div>

    <!-- TAB 1: QC INSPECTIONS -->
    <div class="panel-card" *ngIf="data && tab === 'qc'">
      <div class="panel-head"><h3><i class="fa-solid fa-clipboard-check" style="color:#7c3aed;"></i> Multi-Stage Quality Inspections (Inbound / In-Process / Pre-Dispatch)</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr><th>QC Code</th><th>Batch</th><th>Product</th><th>Stage</th><th>Brix</th><th>Firmness</th><th>Defect %</th><th>Core Temp</th><th>Grade</th><th>Decision</th><th>Action</th></tr>
          </thead>
          <tbody>
            <tr *ngFor="let q of data.inspections">
              <td><code class="code-pill">{{ q.inspectionCode }}</code></td>
              <td>{{ q.batchCode }}</td>
              <td><strong>{{ q.productName }}</strong><div style="font-size:10px;color:#64748b;">{{ q.inspector }}</div></td>
              <td>{{ q.stage }}</td>
              <td>{{ q.brixLevel }}°Bx</td>
              <td>{{ q.firmnessKg }} kg</td>
              <td>{{ q.defectPct }}%</td>
              <td>{{ q.coreTempC }}°C</td>
              <td><span class="t-badge info">{{ q.visualGrade }}</span></td>
              <td><span class="t-badge" [ngClass]="q.decision === 'Approved' ? 'success' : (q.decision === 'Hold' ? 'warning' : 'danger')">{{ q.decision }}</span></td>
              <td style="display:flex; gap:4px;">
                <button class="t-btn t-btn-success t-btn-sm" (click)="decide(q.id, 'Approved')">Release</button>
                <button class="t-btn t-btn-outline t-btn-sm" (click)="decide(q.id, 'Hold')">Hold</button>
                <button class="t-btn t-btn-outline t-btn-sm" (click)="openCoa(q)"><i class="fa-solid fa-file-pdf"></i> CoA</button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 2: LAB ANALYSIS -->
    <div class="panel-card" *ngIf="data && tab === 'lab'">
      <div class="panel-head"><h3><i class="fa-solid fa-microscope" style="color:#0b63ce;"></i> Laboratory Analytical Reports (Pesticide MRL, Microbial, Brix/Acid, Heavy Metals)</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Sample ID</th><th>Batch</th><th>Product</th><th>Test Parameter</th><th>Measured</th><th>Limit Spec</th><th>Standard</th><th>Analyst</th><th>Result</th></tr></thead>
          <tbody>
            <tr *ngFor="let l of data.labTests">
              <td><code class="code-pill">{{ l.sampleId }}</code></td>
              <td>{{ l.batchCode }}</td>
              <td><strong>{{ l.productName }}</strong></td>
              <td>{{ l.testType }}</td>
              <td><strong>{{ l.measuredValue }}</strong></td>
              <td style="color:#64748b;">{{ l.limitSpec }}</td>
              <td>{{ l.complianceStandard }}</td>
              <td>{{ l.testedBy }}</td>
              <td><span class="t-badge" [ngClass]="l.result === 'Pass' ? 'success' : 'danger'">{{ l.result }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 3: SAMPLE CUSTODY & INSTRUMENT CALIBRATION -->
    <div class="grid-2-equal" *ngIf="tab === 'samples'">
      <div class="panel-card">
        <div class="panel-head"><h3><i class="fa-solid fa-vials" style="color:#0891b2;"></i> Sample Chain-of-Custody &amp; Retention</h3></div>
        <div class="table-wrap">
          <table class="t-table">
            <thead><tr><th>Sample</th><th>Batch</th><th>Seal Bag</th><th>Retention Bin</th><th>Drawn By</th><th>Status</th></tr></thead>
            <tbody>
              <tr *ngFor="let s of samples">
                <td><code class="code-pill">{{ s.sampleId }}</code></td>
                <td>{{ s.batch }}</td>
                <td>{{ s.sealBag }}</td>
                <td>{{ s.bin }}</td>
                <td>{{ s.drawnBy }}</td>
                <td><span class="t-badge" [ngClass]="s.status === 'Retained' ? 'info' : 'success'">{{ s.status }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="panel-card">
        <div class="panel-head"><h3><i class="fa-solid fa-screwdriver-wrench" style="color:#6366f1;"></i> Lab Instrument Calibration Status</h3></div>
        <div class="table-wrap">
          <table class="t-table">
            <thead><tr><th>Instrument</th><th>ID</th><th>Last Calibrated</th><th>Next Due</th><th>Status</th></tr></thead>
            <tbody>
              <tr *ngFor="let eq of instruments">
                <td><strong>{{ eq.name }}</strong></td>
                <td><code class="code-pill">{{ eq.id }}</code></td>
                <td>{{ eq.lastCal }}</td>
                <td>{{ eq.nextDue }}</td>
                <td><span class="t-badge" [ngClass]="eq.status === 'Calibrated' ? 'success' : 'warning'">{{ eq.status }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>

    <!-- TAB 4: NCR & CAPA -->
    <div class="panel-card" *ngIf="tab === 'ncr'">
      <div class="panel-head">
        <h3><i class="fa-solid fa-triangle-exclamation" style="color:#dc2626;"></i> Non-Conformance Reports (NCR) &amp; CAPA Tracker</h3>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showNcrModal = true"><i class="fa-solid fa-plus"></i> Raise NCR</button>
      </div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>NCR No</th><th>Batch</th><th>Issue</th><th>Root Cause</th><th>CAPA Action</th><th>Quarantine Bin</th><th>Owner</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let n of ncrs">
              <td><code class="code-pill">{{ n.ncrNo }}</code></td>
              <td>{{ n.batch }}</td>
              <td><strong>{{ n.issue }}</strong></td>
              <td>{{ n.rootCause }}</td>
              <td>{{ n.capa }}</td>
              <td><code class="code-pill">{{ n.quarantineBin }}</code></td>
              <td>{{ n.owner }}</td>
              <td><span class="t-badge" [ngClass]="n.status === 'Closed' ? 'success' : 'danger'">{{ n.status }}</span></td>
              <td><button class="t-btn t-btn-success t-btn-sm" [disabled]="n.status === 'Closed'" (click)="n.status = 'Closed'">Close CAPA</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 5: COA & COMPLIANCE DOCS -->
    <div class="panel-card" *ngIf="data && tab === 'coa'">
      <div class="panel-head"><h3><i class="fa-solid fa-file-shield" style="color:#10b981;"></i> Export Compliance Certificates &amp; Phytosanitary Docs</h3></div>
      <div class="kpi-strip-4">
        <div *ngFor="let doc of data.complianceDocs" style="padding:12px; border:1px solid #e2e8f0; border-radius:10px; background:#f8fafc;">
          <div style="display:flex; justify-content:space-between; align-items:center;">
            <code class="code-pill">{{ doc.docNumber }}</code>
            <span class="t-badge" [ngClass]="doc.status === 'Valid' ? 'success' : 'warning'">{{ doc.status }}</span>
          </div>
          <div style="font-weight:700; font-size:12.5px; margin-top:8px;">{{ doc.docType }}</div>
          <div style="font-size:11px; color:#475569; margin-top:2px;">Batch: {{ doc.batchCode }}</div>
          <div style="font-size:10.5px; color:#64748b; margin-top:2px;">Issued by {{ doc.issuedBy }} • Valid until {{ doc.validUntil | date:'mediumDate' }}</div>
        </div>
      </div>
    </div>

    <!-- PRINTABLE COA MODAL -->
    <div class="modal-backdrop" *ngIf="selectedCoa">
      <div class="modal-card" style="max-width:680px;">
        <div class="modal-head"><h3>Certificate of Analysis (CoA) — {{ selectedCoa.batchCode }}</h3><button class="icon-btn" (click)="selectedCoa = null"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body" style="display:flex; flex-direction:column; gap:10px; font-size:12px;">
          <div style="display:flex; justify-content:space-between; border-bottom:1px solid #e2e8f0; padding-bottom:8px;">
            <div><strong style="font-size:15px;color:#0c1e35;">TRIDENT FRUITS — NABL QUALITY LAB</strong><div style="font-size:11px;color:#64748b;">Export Phytosanitary &amp; Cold-Chain Assurance</div></div>
            <div style="text-align:right;"><div><strong>QC Ref:</strong> {{ selectedCoa.inspectionCode }}</div><div><strong>Status:</strong> {{ selectedCoa.decision }}</div></div>
          </div>
          <div style="display:grid; grid-template-columns:1fr 1fr; gap:8px; background:#f8fafc; padding:10px; border-radius:8px;">
            <div><strong>Product:</strong> {{ selectedCoa.productName }}</div>
            <div><strong>Batch:</strong> {{ selectedCoa.batchCode }}</div>
            <div><strong>Brix:</strong> {{ selectedCoa.brixLevel }}°Bx</div>
            <div><strong>Firmness:</strong> {{ selectedCoa.firmnessKg }} kg/cm²</div>
            <div><strong>Defect %:</strong> {{ selectedCoa.defectPct }}%</div>
            <div><strong>Core Temp:</strong> {{ selectedCoa.coreTempC }}°C</div>
            <div><strong>Visual Grade:</strong> {{ selectedCoa.visualGrade }}</div>
            <div><strong>Inspector:</strong> {{ selectedCoa.inspector }}</div>
          </div>
          <div style="font-size:11.5px; color:#166534; background:#dcfce7; padding:8px 12px; border-radius:6px;">
            <i class="fa-solid fa-shield-halved"></i> Certified compliant with FSSAI, GlobalGAP &amp; EU MRL export norms (subject to active hold clearance).
          </div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="selectedCoa = null">Close</button>
          <button class="t-btn t-btn-primary" (click)="printDoc()"><i class="fa-solid fa-print"></i> Print CoA</button>
        </div>
      </div>
    </div>

    <!-- QC Modal -->
    <div class="modal-backdrop" *ngIf="showQcModal">
      <div class="modal-card">
        <div class="modal-head"><h3>Log Quality Inspection</h3><button class="icon-btn" (click)="showQcModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Batch Code</label><input class="t-input" [(ngModel)]="form.batchCode"></div>
          <div class="form-field"><label>Product Name</label><input class="t-input" [(ngModel)]="form.productName"></div>
          <div class="form-field"><label>Stage</label><select class="t-select" [(ngModel)]="form.stage"><option>Inbound</option><option>In-Process</option><option>Pre-Dispatch</option></select></div>
          <div class="form-field"><label>Inspector</label><input class="t-input" [(ngModel)]="form.inspector"></div>
          <div class="form-field"><label>Brix (°Bx)</label><input class="t-input" type="number" step="0.1" [(ngModel)]="form.brixLevel"></div>
          <div class="form-field"><label>Firmness (kg)</label><input class="t-input" type="number" step="0.1" [(ngModel)]="form.firmnessKg"></div>
          <div class="form-field"><label>Defect %</label><input class="t-input" type="number" step="0.1" [(ngModel)]="form.defectPct"></div>
          <div class="form-field"><label>Core Temp (°C)</label><input class="t-input" type="number" step="0.1" [(ngModel)]="form.coreTempC"></div>
          <div class="form-field"><label>Decision</label><select class="t-select" [(ngModel)]="form.decision"><option>Approved</option><option>Hold</option><option>Rejected</option></select></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showQcModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveQc()">Save Inspection</button>
        </div>
      </div>
    </div>

    <!-- Lab Test Modal -->
    <div class="modal-backdrop" *ngIf="showLabModal">
      <div class="modal-card">
        <div class="modal-head"><h3>Log Laboratory Test Report</h3><button class="icon-btn" (click)="showLabModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Batch Code</label><input class="t-input" [(ngModel)]="labForm.batchCode"></div>
          <div class="form-field"><label>Product Name</label><input class="t-input" [(ngModel)]="labForm.productName"></div>
          <div class="form-field"><label>Test Parameter</label><select class="t-select" [(ngModel)]="labForm.testType"><option>Pesticide Residue (MRL)</option><option>Microbial (E. coli / Salmonella)</option><option>Brix / Acid Ratio</option><option>Heavy Metals (Pb/Cd/As)</option><option>SO2 / Ethylene Residue</option><option>Moisture Content</option></select></div>
          <div class="form-field"><label>Measured Value</label><input class="t-input" [(ngModel)]="labForm.measuredValue"></div>
          <div class="form-field"><label>Limit Spec</label><input class="t-input" [(ngModel)]="labForm.limitSpec"></div>
          <div class="form-field"><label>Compliance Standard</label><input class="t-input" [(ngModel)]="labForm.complianceStandard"></div>
          <div class="form-field"><label>Result</label><select class="t-select" [(ngModel)]="labForm.result"><option>Pass</option><option>Fail</option><option>Pending</option></select></div>
          <div class="form-field"><label>Analyst</label><input class="t-input" [(ngModel)]="labForm.testedBy"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showLabModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveLab()">Save Lab Report</button>
        </div>
      </div>
    </div>

    <!-- Raise NCR Modal -->
    <div class="modal-backdrop" *ngIf="showNcrModal">
      <div class="modal-card">
        <div class="modal-head"><h3>Raise NCR / CAPA Case</h3><button class="icon-btn" (click)="showNcrModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Batch</label><input class="t-input" [(ngModel)]="ncrForm.batch"></div>
          <div class="form-field"><label>Quarantine Bin</label><input class="t-input" [(ngModel)]="ncrForm.quarantineBin"></div>
          <div class="form-field"><label>Issue</label><input class="t-input" [(ngModel)]="ncrForm.issue"></div>
          <div class="form-field"><label>Root Cause</label><input class="t-input" [(ngModel)]="ncrForm.rootCause"></div>
          <div class="form-field"><label>CAPA Action</label><input class="t-input" [(ngModel)]="ncrForm.capa"></div>
          <div class="form-field"><label>Owner</label><input class="t-input" [(ngModel)]="ncrForm.owner"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showNcrModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveNcr()">Create NCR</button>
        </div>
      </div>
    </div>
  `
})
export class QualityComponent implements OnInit {
  tab: 'qc' | 'lab' | 'samples' | 'ncr' | 'coa' = 'qc';
  data: any = null;
  showQcModal = false;
  showLabModal = false;
  showNcrModal = false;
  selectedCoa: any = null;

  samples = [
    { sampleId: 'LAB-2026-101', batch: 'BATCH-2026-081', sealBag: 'SB-9012', bin: 'LAB-RET-A1', drawnBy: 'Dr. Anjali Deshmukh', status: 'Retained' },
    { sampleId: 'LAB-2026-102', batch: 'BATCH-2026-082', sealBag: 'SB-9015', bin: 'LAB-RET-A2', drawnBy: 'Rohan Kulkarni', status: 'Tested' },
    { sampleId: 'LAB-2026-104', batch: 'BATCH-2026-084', sealBag: 'SB-9021', bin: 'LAB-QUAR-H1', drawnBy: 'Sneha Joshi', status: 'Retained' }
  ];

  instruments = [
    { name: 'Digital Refractometer (Brix)', id: 'EQ-REF-01', lastCal: '2026-12-01', nextDue: '2027-03-01', status: 'Calibrated' },
    { name: 'LC-MS/MS Pesticide Analyzer', id: 'EQ-LCMS-02', lastCal: '2026-11-15', nextDue: '2027-02-15', status: 'Calibrated' },
    { name: 'Fruit Penetrometer (Firmness)', id: 'EQ-PEN-03', lastCal: '2026-09-10', nextDue: '2026-12-30', status: 'Due Soon' },
    { name: 'Core Temp Probe (NIST)', id: 'EQ-TMP-04', lastCal: '2026-12-10', nextDue: '2027-06-10', status: 'Calibrated' }
  ];

  ncrs = [
    { ncrNo: 'NCR-2026-014', batch: 'BATCH-2026-084', issue: 'Pesticide MRL 0.014 > 0.01 limit', rootCause: 'Late pre-harvest spray interval', capa: 'Quarantine lot & notify grower for re-test', quarantineBin: 'QC-HOLD-H1', owner: 'Dr. Meera Nair', status: 'Open' }
  ];

  form: any = { batchCode: 'BATCH-2026-086', productName: 'Apples (Royal Gala)', stage: 'Inbound', inspector: 'Dr. Anjali Deshmukh', brixLevel: 14.1, firmnessKg: 7.2, defectPct: 1.5, coreTempC: 2.8, visualGrade: 'A', decision: 'Approved', remarks: 'Passed check' };
  labForm: any = { batchCode: 'BATCH-2026-086', productName: 'Apples (Royal Gala)', testType: 'Pesticide Residue (MRL)', measuredValue: '0.003 mg/kg', limitSpec: '< 0.01 mg/kg', complianceStandard: 'EU MRL / GlobalGAP', result: 'Pass', testedBy: 'Dr. Meera Nair' };
  ncrForm: any = { batch: 'BATCH-2026-086', issue: 'Temp excursion on arrival', rootCause: 'Reefer door seal leak', capa: 'Re-cool & inspect core temp', quarantineBin: 'QC-HOLD-H2', owner: 'Rohan Kulkarni' };

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }

  load(): void { this.api.getQualityOverview().subscribe(res => this.data = res); }
  decide(id: number, decision: string): void { this.api.updateInspectionDecision(id, decision).subscribe(() => this.load()); }
  saveQc(): void { this.api.createInspection(this.form).subscribe(() => { this.showQcModal = false; this.load(); }); }
  saveLab(): void { this.api.createLabTest(this.labForm).subscribe(() => { this.showLabModal = false; this.load(); }); }
  saveNcr(): void {
    this.ncrs.unshift({ ncrNo: `NCR-2026-0${15 + this.ncrs.length}`, ...this.ncrForm, status: 'Open' });
    this.showNcrModal = false;
  }
  openCoa(q: any): void { this.selectedCoa = q; }
  printDoc(): void { window.print(); }
}
