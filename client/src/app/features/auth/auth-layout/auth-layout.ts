import { Component, input } from '@angular/core';
import { TabStaff } from '../../../shared/tab-staff/tab-staff';

/** Split "record sleeve" layout for the signed-out pages: poster on one side, the form on the other. */
@Component({
  selector: 'app-auth-layout',
  imports: [TabStaff],
  templateUrl: './auth-layout.html',
  styleUrl: './auth-layout.scss',
})
export class AuthLayout {
  /** Catalogue-style label shown on the poster, e.g. "Side A". */
  readonly side = input.required<string>();
}
