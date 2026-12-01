import { httpResource } from '@angular/common/http';
import { Injectable } from '@angular/core';

export interface HealthCheckEntry {
  name: string;
  status: string;
  durationMs: number;
}

export interface HealthReport {
  status: string;
  checks: HealthCheckEntry[];
}

@Injectable({ providedIn: 'root' })
export class HealthService {
  /** Calls GET /api/health. In development, /api is proxied to the .NET API (see proxy.conf.json). */
  createHealthResource() {
    return httpResource<HealthReport>(() => '/api/health');
  }
}
