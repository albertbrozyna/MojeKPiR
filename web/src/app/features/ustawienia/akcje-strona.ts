import { ChangeDetectionStrategy, Component } from '@angular/core';
import { Akcje } from './akcje';
import { AkcjeWlasne } from './akcje-wlasne';

/** Strona /ustawienia/akcje: dostosowania przycisków (ADR-047) oraz akcje własne (webhook). */
@Component({
  selector: 'mkp-akcje-strona',
  imports: [Akcje, AkcjeWlasne],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mkp-akcje />
    <mkp-akcje-wlasne />
  `,
  styles: ':host { display: flex; flex-direction: column; gap: 16px; }',
})
export class AkcjeStrona {}
