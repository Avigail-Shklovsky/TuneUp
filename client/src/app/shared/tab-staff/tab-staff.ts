import { Component, input } from '@angular/core';

export interface TabNote {
  /** Horizontal position along the bar, 0–100. */
  at: number;
  fret: string;
}

export interface TabString {
  name: 'G' | 'D' | 'A' | 'E';
  /** Line thickness in px. Lower strings are heavier, like on a real bass. */
  gauge: number;
  notes: TabNote[];
}

// An original walking line, written for this page.
const DEFAULT_RIFF: TabString[] = [
  { name: 'G', gauge: 1, notes: [{ at: 70, fret: '5' }, { at: 80, fret: '7' }] },
  { name: 'D', gauge: 1.5, notes: [{ at: 44, fret: '5' }, { at: 56, fret: '7' }, { at: 92, fret: '5' }] },
  { name: 'A', gauge: 2, notes: [{ at: 22, fret: '3' }, { at: 32, fret: '5' }] },
  { name: 'E', gauge: 3, notes: [{ at: 4, fret: '0' }, { at: 10, fret: '0' }, { at: 16, fret: '3' }] },
];

/** Durations shared with the SCSS: the playhead sweeps once for SWEEP_SECONDS, then fades out. It does not loop. */
const CYCLE_SECONDS = 6;
const SWEEP_SECONDS = 4;

/**
 * Bass tablature drawn in HTML: four strings, fret numbers, and a playhead that "plays" the line once on load.
 * Decorative only (aria-hidden).
 */
@Component({
  selector: 'app-tab-staff',
  templateUrl: './tab-staff.html',
  styleUrl: './tab-staff.scss',
  host: {
    'aria-hidden': 'true',
    '[style.--cycle]': '"' + CYCLE_SECONDS + 's"',
  },
})
export class TabStaff {
  readonly strings = input<TabString[]>(DEFAULT_RIFF);

  /** Each note lights up when the playhead reaches it. */
  protected noteDelay(note: TabNote): string {
    return `${(note.at / 100) * SWEEP_SECONDS}s`;
  }
}
