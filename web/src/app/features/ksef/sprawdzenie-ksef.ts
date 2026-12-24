import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import type { SprawdzenieKsef } from './ksef-model';

/** Wynik sprawdzenia faktury przed wysłaniem do KSeF: braki w danych, błędy pliku i progi sprzedaży poza KSeF. */
@Component({
  selector: 'mkp-sprawdzenie-ksef',
  imports: [MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section aria-labelledby="ksef-naglowek">
      <h2 id="ksef-naglowek" i18n>Sprawdzenie KSeF</h2>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
      }
      @if (wynik(); as w) {
        <p role="status">
          @if (w.gotowa) {
            <ng-container i18n>Dane faktury spełniają wymogi struktury</ng-container>
          } @else {
            <strong class="blad" i18n>Faktura nie spełnia wymogów struktury</strong>
          }
          {{ w.struktura }}.
        </p>
        @if (w.problemy.length > 0) {
          <ul>
            @for (p of w.problemy; track $index) {
              <li [class.blad]="p.blokuje">{{ p.komunikat }}</li>
            }
          </ul>
        }
        @if (w.bledyPliku.length > 0) {
          <h3 i18n>Błędy pliku</h3>
          <ul>
            @for (b of w.bledyPliku; track $index) {
              <li class="blad">
                {{ b.komunikat }}
                @if (b.element) {
                  ({{ b.element }})
                }
              </li>
            }
          </ul>
        }
        @if (w.obowiazek; as o) {
          @if (o.progSprzedazyRoku) {
            <p i18n>
              Poza KSeF wolno wystawiać faktury, gdy sprzedaż w roku {{ o.rokProgu }} nie
              przekroczyła {{ o.progSprzedazyRoku }} zł.
            </p>
          }
          @if (o.progSprzedazyMiesiaca) {
            <p i18n>
              Poza KSeF wolno wystawiać faktury, gdy sprzedaż z faktur w miesiącu nie przekracza
              {{ o.progSprzedazyMiesiaca }} zł.
            </p>
          }
        }
      }
      <button mat-button type="button" (click)="zamknij.emit()" i18n>Zamknij</button>
    </section>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class SprawdzenieKsefPanel {
  private readonly http = inject(HttpClient);

  /** Adres akcji `ksef_sprawdz`. */
  readonly adres = input.required<string>();
  readonly zamknij = output();

  protected readonly wynik = signal<SprawdzenieKsef | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);

  constructor() {
    effect(() => void this.wczytaj(this.adres()));
  }

  private async wczytaj(adres: string): Promise<void> {
    this.wynik.set(null);
    this.blad.set(null);
    try {
      this.wynik.set(await firstValueFrom(this.http.get<SprawdzenieKsef>(adres)));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
