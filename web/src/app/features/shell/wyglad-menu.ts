import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { PALETY, Tryb, WygladService } from '../../core/wyglad/wyglad.service';
import { Ikona } from '../../shared/ui/ikona';

const TRYBY: { kod: Tryb; nazwa: string }[] = [
  { kod: 'systemowy', nazwa: $localize`Jak w systemie` },
  { kod: 'jasny', nazwa: $localize`Jasny` },
  { kod: 'ciemny', nazwa: $localize`Ciemny` },
];

/** Tryb jasny/ciemny i paleta kolorów. */
@Component({
  selector: 'mkp-wyglad-menu',
  imports: [MatButtonModule, MatMenuModule, Ikona],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      matIconButton
      type="button"
      [matMenuTriggerFor]="menu"
      aria-label="Wygląd"
      i18n-aria-label
    >
      <mkp-ikona nazwa="paleta" />
    </button>
    <mat-menu #menu="matMenu">
      @for (t of tryby; track t.kod) {
        <button
          mat-menu-item
          role="menuitemradio"
          [attr.aria-checked]="wyglad.tryb() === t.kod"
          (click)="wyglad.ustaw({ tryb: t.kod })"
        >
          <span class="wiersz">
            {{ t.nazwa }}
            @if (wyglad.tryb() === t.kod) {
              <mkp-ikona nazwa="check" />
            }
          </span>
        </button>
      }
      <hr />
      @for (p of palety; track p.kod) {
        <button
          mat-menu-item
          role="menuitemradio"
          [attr.aria-checked]="wyglad.paleta() === p.kod"
          (click)="wyglad.ustaw({ paleta: p.kod })"
        >
          <span class="wiersz">
            <span class="probka" [style.background]="p.kolor"></span>{{ p.nazwa }}
            @if (wyglad.paleta() === p.kod) {
              <mkp-ikona nazwa="check" />
            }
          </span>
        </button>
      }
    </mat-menu>
  `,
  styles: `
    .wiersz {
      display: flex;
      align-items: center;
      gap: 12px;
      min-width: 160px;
    }
    .wiersz mkp-ikona {
      margin-inline-start: auto;
    }
    .probka {
      width: 18px;
      height: 18px;
      border-radius: 50%;
    }
    hr {
      border: 0;
      border-top: 1px solid var(--mkp-linia);
      margin: 4px 0;
    }
  `,
})
export class WygladMenu {
  protected readonly wyglad = inject(WygladService);
  protected readonly tryby = TRYBY;
  protected readonly palety = PALETY;
}
