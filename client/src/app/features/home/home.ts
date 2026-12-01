import { DecimalPipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { HealthService } from '../../core/health/health.service';

@Component({
  selector: 'app-home',
  imports: [DecimalPipe],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class Home {
  protected readonly user = inject(AuthService).user;
  protected readonly health = inject(HealthService).createHealthResource();
}
