import { DecimalPipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { HealthService } from '../../core/health/health.service';

@Component({
  selector: 'app-home',
  imports: [DecimalPipe],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class Home {
  protected readonly health = inject(HealthService).createHealthResource();
}
