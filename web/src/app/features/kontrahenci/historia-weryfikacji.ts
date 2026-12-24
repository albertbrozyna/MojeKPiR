import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import {
  Weryfikacja,
  WeryfikacjeService,
  opisRodzaju,
  opisWyniku,
  opisZrodla,
} from '../../core/kontrahenci/weryfikacje.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadaneListy } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';

/** Zapisane sprawdzenia kontrahenta w wykazie podatników VAT i VIES — dowód, co i kiedy odpowiedziały rejestry. */
@Component({
  selector: 'mkp-historia-weryfikacji',
  imports: [DataPipe, DatePipe, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 i18n>Sprawdzenia w rejestrach</h2>
    @if (blad(); as b) {
      <p class="blad" role="alert">{{ b.komunikat }}</p>
    }
    @if (meta(); as m) {
      @if (wiersze().length > 0) {
        <mkp-dostosuj-widok zasob="kontrahent.weryfikacje" (zapisano)="odswiezMetadane()" />
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Sprawdzenia kontrahenta"
          i18n-aria-label
        >
          <table>
            <thead>
              <tr>
                @for (k of m.columns; track k.name) {
                  <th scope="col">{{ k.label }}</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (w of wiersze(); track w.id) {
                <tr>
                  @for (k of m.columns; track k.name) {
                    <td>
                      @switch (k.name) {
                        @case ('naDzien') {
                          {{ w.naDzien | data }}
                        }
                        @case ('wykonanoO') {
                          {{ w.wykonanoO | date: 'dd.MM.yyyy HH:mm' }}
                        }
                        @case ('rodzaj') {
                          {{ rodzaj(w.rodzaj) }}
                        }
                        @case ('wynik') {
                          {{ wynik(w) }}
                        }
                        @case ('zrodlo') {
                          {{ zrodlo(w.zrodlo) }}
                        }
                        @default {
                          {{ $any(w)[k.name] ?? '–' }}
                        }
                      }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <p i18n>Kontrahent nie był jeszcze sprawdzany w wykazie podatników VAT ani w VIES.</p>
      }
    }
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .przewijana {
      overflow-x: auto;
    }
  `,
})
export class HistoriaWeryfikacji {
  private readonly api = inject(WeryfikacjeService);

  readonly kontrahentId = input.required<string>();
  /** Zmienia się po akcji na karcie — wymusza ponowny odczyt. */
  readonly wersja = input(0);

  protected readonly meta = signal<MetadaneListy | null>(null);
  protected readonly wiersze = signal<Weryfikacja[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);

  protected readonly rodzaj = opisRodzaju;
  protected readonly wynik = opisWyniku;
  protected readonly zrodlo = opisZrodla;

  constructor() {
    void this.odswiezMetadane();
    effect(() => {
      this.wersja();
      const id = this.kontrahentId();
      untracked(() => void this.wczytaj(id));
    });
  }

  protected async odswiezMetadane(): Promise<void> {
    try {
      this.meta.set(await this.api.metadane());
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  private async wczytaj(id: string): Promise<void> {
    try {
      const wiersze = await this.api.historia(id);
      if (id === this.kontrahentId()) {
        this.wiersze.set(wiersze);
        this.blad.set(null);
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
