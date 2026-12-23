import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { MetadaneFormularzaRozrachunkow, Rozrachunek, URL_ROZRACHUNKI } from './rozrachunki-modele';

/** Rozrachunek spoza dokumentów programu, np. stan otwarcia (układ `rozrachunki.rozrachunek`). */
@Component({
  selector: 'mkp-rozrachunek-nowy',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Nowy rozrachunek</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Dla kwot sprzed używania programu. Faktury i zakupy z programu tworzą rozrachunki same.
        </p>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="rozrachunki.rozrachunek" (zapisano)="wczytaj()" />
          <mkp-dynamic-form
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
          />
        }
        <a mat-button routerLink="/rozrachunki" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class RozrachunekNowy implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  protected readonly meta = signal<MetadaneFormularzaRozrachunkow | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly wartosci = { rodzaj: 'Naleznosc', waluta: 'PLN' };

  ngOnInit(): void {
    void this.wczytaj();
  }

  protected async wczytaj(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(
          this.http.get<MetadaneFormularzaRozrachunkow>(`${URL_ROZRACHUNKI}/metadane-formularza`),
        ),
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      const r = await firstValueFrom(this.http.post<Rozrachunek>(URL_ROZRACHUNKI, dane));
      await this.router.navigate(['/rozrachunki', r.id]);
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
