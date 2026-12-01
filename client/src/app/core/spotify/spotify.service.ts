import { HttpClient, httpResource } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type SyncState = 'Queued' | 'Running' | 'Succeeded' | 'Failed';

export interface SyncRun {
  id: string;
  status: SyncState;
  requestedAt: string;
  completedAt: string | null;
  error: string | null;
  artistCount: number;
  trackCount: number;
  playlistCount: number;
  newPlayCount: number;
}

export interface SpotifyStatus {
  configured: boolean;
  connected: boolean;
  spotifyUserId: string | null;
  displayName: string | null;
  connectedAt: string | null;
  lastSyncAt: string | null;
  lastSync: SyncRun | null;
}

export const isSyncActive = (run: SyncRun | null | undefined): boolean =>
  run?.status === 'Queued' || run?.status === 'Running';

/** Messages for the ?spotify=error&reason=… the API redirects back with. */
const ERROR_MESSAGES: Record<string, string> = {
  'spotify.access_denied': "No worries: Spotify wasn't connected. You can try again any time.",
  'spotify.invalid_ticket': 'That connect link timed out. Give it another go.',
  'spotify.invalid_flow': 'The Spotify sign-in timed out or came from another tab. Give it another go.',
  'spotify.exchange_failed':
    "Spotify didn't let us in. While TuneUp is in development, your Spotify account has to be on the app's user list.",
  'spotify.not_configured': "Spotify isn't set up on this server yet.",
};

export function describeSpotifyResult(result: string | undefined, reason: string | undefined): string | null {
  if (result === 'connected') {
    return "Spotify connected. We're pulling in what you listen to; it takes a few seconds.";
  }
  if (result === 'error') {
    return (reason && ERROR_MESSAGES[reason]) ?? "Couldn't connect Spotify. Please try again.";
  }
  return null;
}

@Injectable({ providedIn: 'root' })
export class SpotifyService {
  private readonly http = inject(HttpClient);

  createStatusResource() {
    return httpResource<SpotifyStatus>(() => '/api/integrations/spotify/status');
  }

  /**
   * Starts the OAuth flow. The API returns a short-lived link on the Spotify redirect's host (127.0.0.1 in development),
   * and the whole page goes there: Spotify's consent screen can't run inside our app.
   */
  connect(): Observable<{ url: string }> {
    return this.http.post<{ url: string }>('/api/integrations/spotify/connect-link', null);
  }

  /** Queues an import in the background. Follow it through the status resource. */
  sync(): Observable<SyncRun> {
    return this.http.post<SyncRun>('/api/integrations/spotify/sync', null);
  }

  disconnect(): Observable<void> {
    return this.http.delete<void>('/api/integrations/spotify/disconnect');
  }
}
