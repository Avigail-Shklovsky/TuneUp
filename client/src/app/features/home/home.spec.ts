import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SpotifyStatus, SyncState } from '../../core/spotify/spotify.service';
import { Home } from './home';

const STATUS_URL = '/api/integrations/spotify/status';

const status = (sync: SyncState): SpotifyStatus => ({
  configured: true,
  connected: true,
  spotifyUserId: 'u1',
  displayName: 'Demo',
  connectedAt: '2026-12-01T00:00:00Z',
  lastSyncAt: null,
  lastSync: {
    id: 'run-1',
    status: sync,
    requestedAt: '2026-12-01T00:00:00Z',
    completedAt: sync === 'Succeeded' ? '2026-12-01T00:00:30Z' : null,
    error: null,
    artistCount: 3,
    trackCount: 5,
    playlistCount: 1,
    newPlayCount: 2,
  },
});

describe('Home sync polling', () => {
  let backend: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      imports: [Home],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.useRealTimers());

  /** Lets Angular run effects/resources, then answers the pending status request. */
  async function answerStatus(sync: SyncState) {
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
    backend.expectOne(STATUS_URL).flush(status(sync));
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
  }

  it('keeps polling while the sync is still running, and stops when it finishes', async () => {
    TestBed.createComponent(Home);
    backend.match('/api/health');

    await answerStatus('Running');
    await vi.advanceTimersByTimeAsync(1500);
    // Regression: the second "Running" used to stop polling, leaving "Importing…" on screen forever.
    await answerStatus('Running');
    await vi.advanceTimersByTimeAsync(1500);
    await answerStatus('Succeeded');

    await vi.advanceTimersByTimeAsync(5000);
    TestBed.tick();
    backend.expectNone(STATUS_URL);
  });
});
