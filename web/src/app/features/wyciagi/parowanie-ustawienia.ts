import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { MetadaneParowania, URL_PAROWANIE } from './parowanie-modele';

const URL = `${URL_PAROWANIE}/ustawienia`;

/** Serwer zapisuje cały zestaw, a formularz pomija pola ukryte układem — te zostają przy zapisanych wartościach. */
function scal(
  zapisane: Record<string, unknown>,
  dane: Record<string, unknown>,
): Record<string, unknown> {
  const wynik = { ...zapisane, ...dane };
  for (const grupa of ['wagi', 'rozpoznawanie']) {
    const dotad = (zapisane[grupa] ?? {}) as object;
    // `null` = wszystkie pola grupy wyczyszczone.
    wynik[grupa] =
      dane[grupa] === null
        ? Object.fromEntries(Object.keys(dotad).map((k) => [k, null]))
        : { ...dotad, ...(dane[grupa] as object) };
  }
  return wynik;
}

/** Próg pewności, automatyczne dopasowanie, wagi powodów i rozpoznawanie przelewów (układ `wyciagi.parowanie_ustawienia`). */
@Component({
  selector: 'mkp-parowanie-ustawienia',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Ustawienia dopasowania</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Im więcej powodów się zgadza i im więcej znaczą, tym wyższa pewność. Pusta liczba wraca do
          wartości domyślnej, a puste rozpoznawanie wyłącza podpowiedzi dla tych przelewów.
        </p>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (zapisano()) {
          <p role="status" i18n>Zapisano.</p>
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="wyciagi.parowanie_ustawienia" (zapisano)="wczytaj()" />
          <mkp-dynamic-form
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
          />
        }
        <a mat-button routerLink="/wyciagi/parowanie" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class ParowanieUstawienia implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly meta = signal<MetadaneParowania | null>(null);
  protected readonly wartosci = signal<Record<string, unknown>>({});
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly zapisano = signal(false);

  ngOnInit(): void {
    void this.wczytaj();
  }

  protected wczytaj(): Promise<void> {
    return this.zapytaj(async () => {
      const [meta, wartosci] = await Promise.all([
        firstValueFrom(this.http.get<MetadaneParowania>(`${URL}/metadane-formularza`)),
        firstValueFrom(this.http.get<Record<string, unknown>>(URL)),
      ]);
      this.wartosci.set(wartosci);
      this.meta.set(meta);
    });
  }

  protected zapisz(dane: Record<string, unknown>): Promise<void> {
    return this.zapytaj(async () => {
      this.wartosci.set(
        await firstValueFrom(
          this.http.put<Record<string, unknown>>(URL, scal(this.wartosci(), dane)),
        ),
      );
      this.zapisano.set(true);
    });
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    if (this.trwa()) {
      return;
    }
    this.trwa.set(true);
    this.zapisano.set(false);
    this.blad.set(null);
    try {
      await praca();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
