import { inject } from '@angular/core';
import { CanActivateFn } from '@angular/router';
import { AuthService } from 'core/services/auth/auth.service';
import { catchError, map, of } from 'rxjs';

export const RootGuard: CanActivateFn = () => {
  const auth = inject(AuthService);

  if (auth.authenticated()) {
    return true;
  }

  // Always skip login page: auto-authenticate via API, fallback to bypassLogin('SiteAdmin')
  return auth.login('prajwal@prosperinfotech.com', 'CsT@2@26').pipe(
    map(() => true),
    catchError(() => {
      auth.bypassLogin('SiteAdmin');
      return of(true);
    }),
  );
};

export const rootGuard = RootGuard;
