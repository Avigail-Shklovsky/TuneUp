import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { HealthService } from '../../core/health/health.service';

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
export class Home {
  protected readonly user = inject(AuthService).user;
  protected readonly firstName = computed(() => this.user()?.displayName.split(' ')[0] ?? '');
  protected readonly today = new Date();
  protected readonly health = inject(HealthService).createHealthResource();

  // What's coming next, written as the album's tracklist (see the roadmap in README.md).
  protected readonly tracks: Track[] = [
    { title: 'Connect Spotify', note: 'Bring in what you actually listen to' },
    { title: 'Your music profile', note: 'Genres, artists and the shape of your taste' },
    { title: 'Bass profile', note: 'Your level, your techniques, your goals' },
    { title: 'Songs to learn', note: 'Music you love, at a level you can play' },
    { title: 'Practice tracker', note: 'From "want to learn" to "nailed it"' },
  ];
}
