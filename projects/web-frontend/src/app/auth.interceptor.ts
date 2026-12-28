import { Injectable } from '@angular/core';
import { HttpInterceptor, HttpRequest, HttpHandler, HttpEvent, HttpErrorResponse } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';

@Injectable()
export class AuthInterceptor implements HttpInterceptor {
  intercept(req: HttpRequest<any>, next: HttpHandler): Observable<HttpEvent<any>> {
    const token = localStorage.getItem('token');
    let headers = req.headers;
    if (token) {
      headers = headers.set('Authorization', `Bearer ${token}`);
    }

    // Cache busting and headers for all GET requests to prevent browser caching
    let finalReq = req;
    if (req.method === 'GET') {
      const cacheBuster = `_cb=${new Date().getTime()}`;
      const hasQuery = req.url.includes('?');
      const separator = hasQuery ? '&' : '?';
      const newUrl = `${req.url}${separator}${cacheBuster}`;
      
      finalReq = req.clone({
        headers: headers
          .set('Cache-Control', 'no-cache, no-store, must-revalidate')
          .set('Pragma', 'no-cache')
          .set('Expires', '0'),
        url: newUrl
      });
    } else {
      finalReq = req.clone({
        headers: headers
      });
    }

    return next.handle(finalReq).pipe(
      catchError((error: HttpErrorResponse) => {
        if (error.status === 401) {
          localStorage.removeItem('token');
          localStorage.removeItem('user');
          window.location.reload();
        }
        return throwError(() => error);
      })
    );
  }
}
