import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { StronaKursorowa } from '../../core/ui-engine/models';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { Rozrachunek, URL_ROZRACHUNKI, etykietaStatusuRozrachunku } from './rozrachunki-modele';

/** Stan zapłaty dokumentu na jego ekranie; bez uprawnienia do rozrachunków nic nie pokazuje. */
@Component({
  selector: 'mkp-rozliczenie-dokumentu',
  imports: [RouterLink, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (rozrachunek(); as r) {
      <p>
        <ng-container i18n>Zapłata:</ng-container> {{ status(r.status) }}
        @if (r.saldo !== '0.00' && r.saldo !== '0') {
          — <ng-container i18n>saldo</ng-container> {{ r.saldo | kwota: r.waluta }}
        }
        @if (r.przeterminowany) {
          &ngsp;<span class="blad">
            (<ng-container i18n>dni po terminie:</ng-container> {{ r.dniPoTerminie }})
          </span>
        }
        &ngsp;<a [routerLink]="['/rozrachunki', r.id]" i18n>Rozrachunek i płatności</a>
      </p>
    }
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class RozliczenieDokumentu implements OnInit {
  private readonly http = inject(HttpClient);

  readonly dokumentId = input.required<string>();
  protected readonly rozrachunek = signal<Rozrachunek | null>(null);
  protected readonly status = etykietaStatusuRozrachunku;

  async ngOnInit(): Promise<void> {
    try {
      const strona = await firstValueFrom(
        this.http.get<StronaKursorowa<Rozrachunek>>(URL_ROZRACHUNKI, {
          params: { dokumentId: this.dokumentId() },
        }),
      );
      this.rozrachunek.set(strona.items[0] ?? null);
    } catch {
      // Informacja dodatkowa: brak uprawnienia albo wyłączony moduł nie przeszkadza w pracy z dokumentem.
      this.rozrachunek.set(null);
    }
  }
}
