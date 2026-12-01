import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { catchError, finalize, map, Observable, of, shareReplay, tap } from 'rxjs';
import { AuthResponse, LoginRequest, RegisterRequest, User } from './auth.models';

/**
 * Holds the signed-in session.
 *
 * - The access token lives only in memory (a signal), never in localStorage, so injected scripts can't read it.
 * - The refresh token is an HttpOnly cookie the browser sends to /api/auth automatically; this code never sees it.
 * - On page load, `restoreSession()` calls /refresh: if the cookie is still valid, the user stays signed in.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  private readonly _user = signal<User | null>(null);
  private readonly _accessToken = signal<string | null>(null);

  readonly user = this._user.asReadonly();
  readonly isAuthenticated = computed(() => this._user() !== null);

  // While a refresh is in flight, every caller shares it: only one /refresh request at a time.
  // Two parallel refreshes would use the same token twice, which the API treats as theft and ends the session.
  private refreshInFlight: Observable<string | null> | null = null;

  get accessToken(): string | null {
    return this._accessToken();
  }

  login(request: LoginRequest): Observable<User> {
    return this.http.post<AuthResponse>('/api/auth/login', request).pipe(
      tap((response) => this.setSession(response)),
      map((response) => response.user),
    );
  }

  register(request: RegisterRequest): Observable<User> {
    return this.http.post<AuthResponse>('/api/auth/register', request).pipe(
      tap((response) => this.setSession(response)),
      map((response) => response.user),
    );
  }

  /** Gets a new access token using the refresh cookie. Emits the token, or null if the session is over. */
  refresh(): Observable<string | null> {
    this.refreshInFlight ??= this.http.post<AuthResponse>('/api/auth/refresh', null).pipe(
      tap((response) => this.setSession(response)),
      map((response) => response.accessToken),
      catchError(() => {
        this.clearSession();
        return of(null);
      }),
      finalize(() => (this.refreshInFlight = null)),
      shareReplay(1),
    );
    return this.refreshInFlight;
  }

  /** Called once at startup. Never fails: no valid cookie simply means "signed out". */
  restoreSession(): Observable<void> {
    return this.refresh().pipe(map(() => undefined));
  }

  logout(): Observable<void> {
    return this.http.post<void>('/api/auth/logout', null).pipe(
      catchError(() => of(undefined)),
      finalize(() => this.clearSession()),
    );
  }

  /** Drops the local session without calling the API (e.g. after the API rejected our refresh). */
  clearSession(): void {
    this._accessToken.set(null);
    this._user.set(null);
  }

  private setSession(response: AuthResponse): void {
    this._accessToken.set(response.accessToken);
    this._user.set(response.user);
  }
}
