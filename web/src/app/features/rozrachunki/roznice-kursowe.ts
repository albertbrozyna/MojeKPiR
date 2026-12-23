import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { URL_ROZNICE, dzis } from './rozrachunki-modele';

/** Różnice kursowe od zapłat w walucie (11a-2), układ `rozrachunki.roznice_kursowe`; wiersz prowadzi do płatności. */
@Component({
  selector: 'mkp-roznice-kursowe',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DostosujWidok,
    DynamicList,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Różnice kursowe</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Powstają same po zapłacie dokumentu w walucie i trafiają do księgi w dniu zapłaty. Gdy
          brakuje kursu albo zapłata jest sprzed włączenia tej funkcji, przelicz zakres dat.
        </p>
        <form class="pasek" (ngSubmit)="przelicz()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Zapłaty od</mat-label>
            <input matInput type="date" name="od" [(ngModel)]="od" required />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Zapłaty do</mat-label>
            <input matInput type="date" name="do" [(ngModel)]="koniec" required />
          </mat-form-field>
          <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>Przelicz</button>
        </form>
        <p role="status">{{ wynik() }}</p>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        <a mat-button routerLink="/platnosci" i18n>Płatności</a>
        <mkp-dostosuj-widok zasob="rozrachunki.roznice_kursowe" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/roznice-kursowe/metadane-listy"
            daneUrl="/api/v1/roznice-kursowe"
            kluczPreferencji="roznice-kursowe"
            linkWiersza="/platnosci"
            kluczWiersza="platnoscId"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class RozniceKursowe {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly trwa = signal(false);
  protected readonly wynik = signal('');
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected od = `${dzis().slice(0, 4)}-01-01`;
  protected koniec = dzis();

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }

  protected async przelicz(): Promise<void> {
    if (this.trwa() || !this.od || !this.koniec) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    this.wynik.set('');
    try {
      const w = await firstValueFrom(
        this.http.post<{ zmian: number; obcieto: boolean }>(`${URL_ROZNICE}/przelicz`, {
          od: this.od,
          do: this.koniec,
        }),
      );
      this.wynik.set(
        w.obcieto
          ? $localize`Zmian: ${w.zmian}. Zakres jest za duży — podziel go na krótsze.`
          : $localize`Zmian: ${w.zmian}.`,
      );
      this.ponow();
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
