import { HttpInterceptorFn, HttpErrorResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { AuthService } from '../services/auth.service';
import { catchError, throwError } from 'rxjs';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);

  let headers = req.headers;

  const token = authService.token();
  if (token) {
    headers = headers.set('Authorization', `Bearer ${token}`);
  }

  const activeSiteId = authService.activeSiteId();
  if (activeSiteId) {
    headers = headers.set('X-Site-Id', activeSiteId);
  }

  const activeTenantId = authService.activeTenantId();
  if (activeTenantId && authService.isSuperAdmin()) {
    headers = headers.set('X-Tenant-Id', activeTenantId);
  }

  const targetUrl = req.url.startsWith('/api')
    ? 'https://sy.prosperassettracking.com' + req.url
    : req.url;

  const authReq = req.clone({
    url: targetUrl,
    headers
  });

  return next(authReq).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401) {
        console.warn('401 Unauthorized on TMS API request');
      } else if (error.status === 403) {
        console.warn('403 Forbidden:', error.error?.message || 'Access Denied');
      }
      return throwError(() => error);
    })
  );
};
