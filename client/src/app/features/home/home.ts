import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, effect, inject, input, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { HealthService } from '../../core/health/health.service';
import { describeApiError } from '../../core/http/api-error';
import { describeSpotifyResult, isSyncActive, SpotifyService } from '../../core/spotify/spotify.service';

interface Track {
  title: string;
  note: string;
}

@Component({
  selector: 'app-home',
  imports: [DecimalPipe, DatePipe],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class Home implements OnInit {
  private readonly router = inject(Router);
  private readonly spotifyService = inject(SpotifyService);

  /** Set by the API's redirect after the Spotify callback: ?spotify=connected | error&reason=… */
  readonly spotify = input<string>();
  readonly reason = input<string>();

  protected readonly user = inject(AuthService).user;
  protected readonly firstName = computed(() => this.user()?.displayName.split(' ')[0] ?? '');
  protected readonly today = new Date();
  protected readonly health = inject(HealthService).createHealthResource();
  protected readonly spotifyStatus = this.spotifyService.createStatusResource();

  protected readonly notice = signal<{ text: string; isError: boolean } | null>(null);
  protected readonly busy = signal(false);

  protected readonly lastSync = computed(() => this.spotifyStatus.value()?.lastSync ?? null);
  protected readonly syncing = computed(() => isSyncActive(this.lastSync()));

  constructor() {
    // While a sync runs in the background, check its status every 1.5 s. Stops by itself when it finishes.
    // The effect must depend on each *response* (lastSync is a new object every time), not just on "syncing":
    // "syncing" stays true across polls, so depending on it alone would schedule only one check.
    effect((onCleanup) => {
      const run = this.lastSync();
      if (!isSyncActive(run) || this.spotifyStatus.isLoading()) {
        return;
      }
      const timer = setTimeout(() => this.spotifyStatus.reload(), 1500);
      onCleanup(() => clearTimeout(timer));
    });
  }

  // What's coming next after Spotify, written as the album's tracklist (see the roadmap in README.md).
  protected readonly tracks: Track[] = [
    { title: 'Your music profile', note: 'Genres, artists and the shape of your taste' },
    { title: 'Bass profile', note: 'Your level, your techniques, your goals' },
    { title: 'Songs to learn', note: 'Music you love, at a level you can play' },
    { title: 'Practice tracker', note: 'From "want to learn" to "nailed it"' },
  ];

  ngOnInit(): void {
    const text = describeSpotifyResult(this.spotify(), this.reason());
    if (text) {
      this.notice.set({ text, isError: this.spotify() === 'error' });
      // Drop the query string so a reload doesn't show the message again.
      this.router.navigate([], { queryParams: {}, replaceUrl: true });
    }
  }

  protected connectSpotify(): void {
    this.busy.set(true);
    this.spotifyService.connect().subscribe({
      next: ({ url }) => window.location.assign(url),
      error: (error) => {
        this.notice.set({ text: describeApiError(error), isError: true });
        this.busy.set(false);
      },
    });
  }

  protected syncNow(): void {
    this.busy.set(true);
    this.spotifyService.sync().subscribe({
      next: () => {
        this.spotifyStatus.reload();
        this.busy.set(false);
      },
      error: (error) => {
        this.notice.set({ text: describeApiError(error), isError: true });
        this.busy.set(false);
      },
    });
  }

  protected disconnectSpotify(): void {
    this.busy.set(true);
    this.spotifyService.disconnect().subscribe({
      next: () => {
        this.notice.set({ text: 'Spotify disconnected. Your TuneUp account is untouched.', isError: false });
        this.spotifyStatus.reload();
        this.busy.set(false);
      },
      error: (error) => {
        this.notice.set({ text: describeApiError(error), isError: true });
        this.busy.set(false);
      },
    });
  }
}
