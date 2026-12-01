import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthResponse } from './auth.models';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

const session = (token: string): AuthResponse => ({
  accessToken: token,
  expiresAt: '2030-01-01T00:00:00Z',
  user: { id: '1', email: 'bassist@example.com', displayName: 'Bass Player', role: 'User' },
});

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
    router = TestBed.inject(Router);
  });

  afterEach(() => backend.verify());

  async function signIn(token: string) {
    const login = firstValueFrom(auth.login({ email: 'bassist@example.com', password: 'x' }));
    backend.expectOne('/api/auth/login').flush(session(token));
    await login;
  }

  it('adds the access token to API calls', async () => {
    await signIn('token-1');

    const result = firstValueFrom(http.get('/api/things'));
    const request = backend.expectOne('/api/things');

    expect(request.request.headers.get('Authorization')).toBe('Bearer token-1');
    request.flush({});
    await result;
  });

  it('does not add the token to auth endpoints', () => {
    http.post('/api/auth/login', {}).subscribe({ error: () => {} });
    const request = backend.expectOne('/api/auth/login');

    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush(null, { status: 401, statusText: 'Unauthorized' });
  });

  it('on 401, refreshes once and retries with the new token', async () => {
    await signIn('expired');

    const result = firstValueFrom(http.get<{ ok: boolean }>('/api/things'));
    backend.expectOne('/api/things').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/auth/refresh').flush(session('fresh'));
    const retry = backend.expectOne('/api/things');

    expect(retry.request.headers.get('Authorization')).toBe('Bearer fresh');
    retry.flush({ ok: true });
    expect(await result).toEqual({ ok: true });
  });

  it('shares a single refresh between parallel requests that get 401', async () => {
    await signIn('expired');

    const a = firstValueFrom(http.get('/api/a'));
    const b = firstValueFrom(http.get('/api/b'));
    backend.expectOne('/api/a').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/b').flush(null, { status: 401, statusText: 'Unauthorized' });

    // expectOne fails if two refresh requests were sent.
    backend.expectOne('/api/auth/refresh').flush(session('fresh'));
    backend.expectOne('/api/a').flush({});
    backend.expectOne('/api/b').flush({});
    await Promise.all([a, b]);
  });

  it('when refresh fails, signs out and goes to login', async () => {
    await signIn('expired');
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    const result = firstValueFrom(http.get('/api/things'));
    backend.expectOne('/api/things').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' });

    await expect(result).rejects.toBeTruthy();
    expect(auth.isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.anything());
  });
});
