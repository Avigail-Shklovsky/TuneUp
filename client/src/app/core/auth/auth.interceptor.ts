import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

// These endpoints authenticate with the password or the refresh cookie, not the access token,
// and a 401 from them is a real answer ("wrong password"), not a sign the token expired.
const AUTH_ENDPOINTS = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh', '/api/auth/logout'];

const withToken = (request: HttpRequest<unknown>, token: string | null) =>
  token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

/**
 * Adds the access token to API calls. If the API answers 401 (token expired),
 * refreshes once and retries the request; if refreshing fails too, sends the user to the login page.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const isApiCall = request.url.startsWith('/api/');
  if (!isApiCall || AUTH_ENDPOINTS.some((url) => request.url.startsWith(url))) {
    return next(request);
  }

  const auth = inject(AuthService);
  const router = inject(Router);

  return next(withToken(request, auth.accessToken)).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401) {
        return throwError(() => error);
      }

      return auth.refresh().pipe(
        switchMap((newToken) => {
          if (!newToken) {
            router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
            return throwError(() => error);
          }
          return next(withToken(request, newToken));
        }),
      );
    }),
  );
};
