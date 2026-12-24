import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import type { ZakupZKsef } from './ksef-model';

/** Wypełnienie dokumentu zakupu z pliku XML pobranego z KSeF; plik nie jest zapisywany na serwerze. */
@Component({
  selector: 'mkp-wczytaj-z-ksef',
  imports: [MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <details>
      <summary i18n>Wczytaj z pliku KSeF</summary>
      <div class="pola">
        <label>
          <span i18n>Numer KSeF (nie ma go w pliku)</span>
          <input
            type="text"
            maxlength="64"
            data-testid="numer-ksef"
            [value]="numer()"
            (input)="numer.set($any($event.target).value)"
          />
        </label>
        <label>
          <span i18n>Plik XML faktury</span>
          <input
            type="file"
            accept=".xml,application/xml,text/xml"
            data-testid="plik-ksef"
            (change)="wybierz($event)"
          />
        </label>
        <button
          mat-stroked-button
          type="button"
          [disabled]="!plik() || trwa()"
          (click)="wczytaj()"
          i18n
        >
          Wczytaj dane
        </button>
      </div>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
        @for (e of bledyPol(b); track e) {
          <p class="blad" role="alert">{{ e }}</p>
        }
      }
    </details>
    @if (wynik(); as w) {
      <p role="status" i18n>
        Dane wczytane z pliku. Sprawdź je i wybierz kategorie kosztów, zanim zapiszesz szkic.
      </p>
      @if (w.bruttoFaktury) {
        <p><ng-container i18n>Kwota faktury w pliku:</ng-container> {{ w.bruttoFaktury }}</p>
      }
      @if (w.uwagi.length > 0 || w.bledyPliku.length > 0) {
        <ul>
          @for (u of w.uwagi; track $index) {
            <li>{{ u.komunikat }}</li>
          }
          @for (b of w.bledyPliku; track $index) {
            <li class="blad">{{ b.komunikat }}</li>
          }
        </ul>
      }
    }
  `,
  styles: `
    details {
      margin: 8px 0;
    }
    summary {
      cursor: pointer;
    }
    .pola {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: end;
      margin: 8px 0;
    }
    label {
      display: grid;
      gap: 4px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class WczytajZKsef {
  private readonly http = inject(HttpClient);

  readonly wczytano = output<ZakupZKsef>();

  protected readonly numer = signal('');
  protected readonly plik = signal<File | null>(null);
  protected readonly wynik = signal<ZakupZKsef | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);

  protected wybierz(e: Event): void {
    this.plik.set((e.target as HTMLInputElement).files?.[0] ?? null);
  }

  /** Komunikaty pól różne od ogólnego — formularz pliku nie ma osobnych miejsc na błędy. */
  protected bledyPol(b: BladZSerwera): string[] {
    const wszystkie = [...Object.values(b.bledyPol).flat(), ...b.bledyOgolne];
    return [...new Set(wszystkie)].filter((k) => k !== b.komunikat);
  }

  protected async wczytaj(): Promise<void> {
    const plik = this.plik();
    if (!plik) {
      return;
    }
    const dane = new FormData();
    const numer = this.numer().trim();
    if (numer) {
      dane.append('numerKsef', numer);
    }
    dane.append('plik', plik, plik.name);
    this.trwa.set(true);
    this.blad.set(null);
    this.wynik.set(null);
    try {
      const w = await firstValueFrom(
        this.http.post<ZakupZKsef>('/api/v1/zakupy/ksef/odczyt', dane),
      );
      this.wynik.set(w);
      this.wczytano.emit(w);
    } catch (err) {
      this.blad.set(mapujProblem(err, ['numerKsef', 'plik']));
    } finally {
      this.trwa.set(false);
    }
  }
}
