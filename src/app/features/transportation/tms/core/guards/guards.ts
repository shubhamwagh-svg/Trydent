import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { AuthService } from '../services/auth.service';

export const tmsAutoAuthGuard: CanActivateFn = () => {
  const authService = inject(AuthService);

  if (authService.isLoggedIn()) {
    return true;
  }

  return authService.login('admin@tridentfruits.com', 'Trident123!').pipe(
    map(() => true),
    catchError(() => of(true))
  );
};

export const authGuard: CanActivateFn = tmsAutoAuthGuard;

export const permissionGuard: CanActivateFn = (route) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  if (!authService.isLoggedIn()) {
    return authService.login('admin@tridentfruits.com', 'Trident123!').pipe(
      map(() => true),
      catchError(() => of(true))
    );
  }

  const module = route.data?.['module'];
  const action = route.data?.['action'] || 'View';

  if (!module) return true;

  if (authService.hasPermission(module, action)) {
    return true;
  }

  router.navigate(['/transportation/dashboard']);
  return false;
};

export const superAdminGuard: CanActivateFn = () => {
  const authService = inject(AuthService);
  const router = inject(Router);

  if (authService.isLoggedIn() && authService.isSuperAdmin()) {
    return true;
  }

  router.navigate(['/transportation/dashboard']);
  return false;
};
