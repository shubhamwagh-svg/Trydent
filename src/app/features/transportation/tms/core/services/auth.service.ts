

import { Injectable, signal, computed } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, tap, Subject, of, switchMap } from 'rxjs';
import { UserProfile, LoginResponse, SiteLookup } from '../models/models';

@Injectable({
  providedIn: 'root'
})
export class AuthService {
  private readonly TOKEN_KEY = 'trackpro_token';
  private readonly USER_KEY = 'trackpro_user';
  private readonly SITE_KEY = 'trackpro_active_site';
  private readonly TENANT_KEY = 'trackpro_active_tenant';

  // Signals
  currentUser = signal<UserProfile | null>(null);
  token = signal<string | null>(null);
  activeSiteId = signal<string | null>(null);
  activeTenantId = signal<string | null>(null);

  // Event emitters for instant multi-component data refresh (< 1s)
  siteChanged$ = new Subject<string | null>();
  tenantChanged$ = new Subject<string | null>();

  // Computed state
  isLoggedIn = computed(() => !!this.token() && !!this.currentUser());
  isSuperAdmin = computed(() => this.currentUser()?.isSuperAdmin ?? false);
  isTenantAdmin = computed(() => this.currentUser()?.isTenantAdmin ?? false);
  isTransporter = computed(() => {
    const role = (this.currentUser()?.roleName || '').toLowerCase();
    return role.includes('transpot') || role.includes('transport');
  });
  userRoleName = computed(() => this.currentUser()?.roleName ?? 'Guest');
  userEmail = computed(() => this.currentUser()?.email ?? '');
  userFullName = computed(() => this.currentUser()?.fullName ?? '');
  currentTenantName = computed(() => this.currentUser()?.tenantName ?? 'Global');

  authorizedSites = computed<SiteLookup[]>(() => {
    return this.currentUser()?.authorizedSites ?? [];
  });

  isMultiSiteUser = computed(() => {
    if (this.isSuperAdmin() || this.isTenantAdmin()) return true;
    return (this.authorizedSites().length > 1);
  });

  activeSite = computed<SiteLookup | null>(() => {
    const currentId = this.activeSiteId();
    if (!currentId) return null;
    return this.authorizedSites().find(s => s.id === currentId) ?? null;
  });

  constructor(private http: HttpClient, private router: Router) {
    this.restoreSession();
  }

  private restoreSession(): void {
    const savedToken = localStorage.getItem(this.TOKEN_KEY);
    const savedUser = localStorage.getItem(this.USER_KEY);
    const savedSite = localStorage.getItem(this.SITE_KEY);
    const savedTenant = localStorage.getItem(this.TENANT_KEY);

    if (savedToken && savedUser) {
      try {
        const user: UserProfile = JSON.parse(savedUser);
        this.token.set(savedToken);
        this.currentUser.set(user);
        this.activeSiteId.set(savedSite || user.activeSiteId);
        this.activeTenantId.set(savedTenant || user.tenantId);
      } catch {
        this.logout();
      }
    }
  }

  login(email: string, password: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/auth/login', { email, password }).pipe(
      tap(res => {
        this.token.set(res.token);
        this.currentUser.set(res.user);
        this.activeSiteId.set(res.user.activeSiteId);
        this.activeTenantId.set(res.user.tenantId);

        localStorage.setItem(this.TOKEN_KEY, res.token);
        localStorage.setItem(this.USER_KEY, JSON.stringify(res.user));
        if (res.user.activeSiteId) {
          localStorage.setItem(this.SITE_KEY, res.user.activeSiteId);
        }
        if (res.user.tenantId) {
          localStorage.setItem(this.TENANT_KEY, res.user.tenantId);
        }
      })
    );
  }

  logout(): void {
    this.token.set(null);
    this.currentUser.set(null);
    this.activeSiteId.set(null);
    this.activeTenantId.set(null);

    localStorage.removeItem(this.TOKEN_KEY);
    localStorage.removeItem(this.USER_KEY);
    localStorage.removeItem(this.SITE_KEY);
    localStorage.removeItem(this.TENANT_KEY);

    this.router.navigate(['/login']);
  }

  switchSite(siteId: string | null): Observable<SiteLookup | null> {
    if (!siteId || siteId === 'null') {
      this.activeSiteId.set(null);
      localStorage.removeItem(this.SITE_KEY);
      const u = this.currentUser();
      if (u) {
        const updated = {
          ...u,
          activeSiteId: null,
          activeSiteName: 'All Sites in Scope'
        };
        this.currentUser.set(updated);
        localStorage.setItem(this.USER_KEY, JSON.stringify(updated));
      }
      this.siteChanged$.next(null);
      return of(null);
    }

    return this.http.post<SiteLookup>('/api/auth/switch-site', { siteId }).pipe(
      tap(site => {
        this.activeSiteId.set(site.id);
        localStorage.setItem(this.SITE_KEY, site.id);

        // Update active site in currentUser object
        const u = this.currentUser();
        if (u) {
          const updated = {
            ...u,
            activeSiteId: site.id,
            activeSiteName: `${site.name} (${site.code})`
          };
          this.currentUser.set(updated);
          localStorage.setItem(this.USER_KEY, JSON.stringify(updated));
        }

        // Broadcast site change event so all active components refresh immediately
        this.siteChanged$.next(site.id);
      })
    );
  }

  switchTenant(tenantId: string | null): Observable<UserProfile> {
    if (tenantId === 'null' || !tenantId) tenantId = null;

    // Immediately update signal so any HTTP interceptor call has the new X-Tenant-Id
    this.activeTenantId.set(tenantId);
    if (tenantId) {
      localStorage.setItem(this.TENANT_KEY, tenantId);
    } else {
      localStorage.removeItem(this.TENANT_KEY);
    }

    // Reset active site when switching tenant so previous tenant's site is not carried over
    this.activeSiteId.set(null);
    localStorage.removeItem(this.SITE_KEY);

    return this.http.post('/api/auth/switch-tenant', { tenantId }).pipe(
      switchMap(() => this.refreshProfile()),
      tap(() => {
        // Broadcast tenant change to all active components
        this.tenantChanged$.next(tenantId);
        this.siteChanged$.next(null);
      })
    );
  }

  refreshProfile(): Observable<UserProfile> {
    return this.http.get<UserProfile>('/api/auth/me').pipe(
      tap(user => {
        this.currentUser.set(user);
        this.activeSiteId.set(user.activeSiteId);
        localStorage.setItem(this.USER_KEY, JSON.stringify(user));
        if (user.activeSiteId) {
          localStorage.setItem(this.SITE_KEY, user.activeSiteId);
        } else {
          localStorage.removeItem(this.SITE_KEY);
        }
        this.siteChanged$.next(user.activeSiteId);
      })
    );
  }

  hasPermission(module: string, action: string): boolean {
    if (this.isSuperAdmin()) return true;
    const user = this.currentUser();
    if (!user || !user.permissions) return false;

    const target = `${module}.${action}`.toLowerCase();
    const wildModule = `${module}.*`.toLowerCase();
    const wildAll = '*.*';

    return user.permissions.some(p => {
      const lower = p.toLowerCase();
      return lower === target || lower === wildModule || lower === wildAll;
    });
  }
}
