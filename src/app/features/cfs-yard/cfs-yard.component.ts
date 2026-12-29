import { CommonModule } from '@angular/common';
import { Component } from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';

@Component({
  selector: 'app-cfs-yard',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div style="display:flex; flex-direction:column; height:calc(100vh - 96px); border-radius:12px; overflow:hidden; border:1px solid #e2e8f0; background:#fff;">
      <div style="display:flex; justify-content:space-between; align-items:center; padding:8px 14px; background:#071d36; color:#fff; font-size:12px;">
        <div style="display:flex; align-items:center; gap:10px;">
          <strong style="color:#ffcf00;">PROSPER CFS — LIVE UI</strong>
          <span style="opacity:.85;">(C:\\Artechnoservices\\cfs-frontend-ui • Auto-logged in via SmartYard API)</span>
        </div>
        <a style="background:#ffcf00; color:#071d36; padding:4px 10px; border-radius:6px; font-weight:700; font-size:11px; text-decoration:none;" href="http://localhost:4200/dashboard" target="_blank" rel="noopener noreferrer">
          Open Full Window
        </a>
      </div>
      <iframe
        [src]="iframeUrl"
        title="Prosper CFS Admin UI"
        style="flex:1; width:100%; height:100%; border:none;"
        allow="fullscreen"
      ></iframe>
    </div>
  `,
})
export class CfsYardComponent {
  iframeUrl: SafeResourceUrl;
  constructor(sanitizer: DomSanitizer) {
    this.iframeUrl = sanitizer.bypassSecurityTrustResourceUrl('http://localhost:4200/dashboard');
  }
}
