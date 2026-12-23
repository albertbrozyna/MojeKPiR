import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { OdpowiedzZAkcjami, StronaKursorowa } from '../../core/ui-engine/models';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import {
  MetadaneFormularzaRozrachunkow,
  Pismo,
  Rozrachunek,
  URL_PISMA,
  URL_ROZRACHUNKI,
  WyliczeniePisma,
} from './rozrachunki-modele';
import { WyliczeniePismaWidok } from './wyliczenie-pisma';

/** Nowa nota lub wezwanie: wybór należności po terminie, dane pisma, wyliczenie i wystawienie (układ `windykacja.pismo`). */
@Component({
  selector: 'mkp-pismo-nowe',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    KwotaPipe,
    DostosujWidok,
    DynamicForm,
    WyliczeniePismaWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Nowe pismo</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Wezwanie przypomina o zaległości. Nota obciąża odsetkami i staje się nową należnością.
          Numer nada seria numeracji typu WZ albo NO — załóż ją przed pierwszym pismem.
        </p>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        <h2 i18n>Należności po terminie</h2>
        <p i18n>Wybierz należności jednego kontrahenta.</p>
        @for (r of naleznosci(); track r.id) {
          <div>
            <mat-checkbox [checked]="wybrane().has(r.id)" (change)="przelacz(r.id)">
              {{ r.numer }}, {{ r.kontrahent.nazwa ?? '—' }},
              <ng-container i18n>termin</ng-container> {{ r.termin }}:
              {{ r.saldo | kwota: r.waluta }}
            </mat-checkbox>
          </div>
        } @empty {
          <p i18n>Nie ma należności po terminie.</p>
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="windykacja.pismo" (zapisano)="wczytajMetadane()" />
          <mkp-dynamic-form
            #formularz
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci"
            [bledySerwera]="blad()"
            [tylkoPola]="true"
          />
          <div class="pasek">
            <button
              mat-stroked-button
              type="button"
              [disabled]="trwa() || wybrane().size === 0"
              (click)="przelicz()"
              i18n
            >
              Przelicz
            </button>
            <button
              mat-flat-button
              type="button"
              [disabled]="trwa() || wybrane().size === 0"
              (click)="wystaw()"
              i18n
            >
              Wystaw
            </button>
          </div>
        }
        @if (wyliczenie(); as w) {
          <h2 i18n>Wyliczenie</h2>
          <mkp-wyliczenie-pisma [wyliczenie]="w" />
        }
        <a mat-button routerLink="/windykacja" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PismoNowe implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly wskazany = inject(ActivatedRoute).snapshot.queryParamMap.get('rozrachunek');
  private readonly formularz = viewChild<DynamicForm>('formularz');
  /** Jeden klucz na ekran: ponowione kliknięcie nie wystawi drugiego pisma. */
  private klucz = crypto.randomUUID();

  protected readonly meta = signal<MetadaneFormularzaRozrachunkow | null>(null);
  protected readonly naleznosci = signal<Rozrachunek[]>([]);
  protected readonly wybrane = signal<ReadonlySet<string>>(new Set());
  protected readonly wyliczenie = signal<WyliczeniePisma | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly wartosci = { rodzaj: 'wezwanie', rekompensata: false };

  ngOnInit(): void {
    void this.zapytaj(async () => {
      await this.wczytajMetadane();
      const strona = await firstValueFrom(
        this.http.get<StronaKursorowa<Rozrachunek>>(URL_ROZRACHUNKI, {
          params: { rodzaj: 'Naleznosc', przeterminowane: true, sort: 'termin', limit: 100 },
        }),
      );
      let lista = strona.items;
      if (this.wskazany) {
        if (!lista.some((r) => r.id === this.wskazany)) {
          const o = await firstValueFrom(
            this.http.get<OdpowiedzZAkcjami<Rozrachunek>>(`${URL_ROZRACHUNKI}/${this.wskazany}`),
          );
          lista = [o.data, ...lista];
        }
        this.wybrane.set(new Set([this.wskazany]));
      }
      this.naleznosci.set(lista);
    });
  }

  protected async wczytajMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(
        this.http.get<MetadaneFormularzaRozrachunkow>(`${URL_PISMA}/metadane-formularza`),
      ),
    );
  }

  protected przelacz(id: string): void {
    this.wybrane.update((w) => {
      const n = new Set(w);
      if (!n.delete(id)) {
        n.add(id);
      }
      return n;
    });
    this.wyliczenie.set(null);
  }

  protected async przelicz(): Promise<void> {
    const dane = this.dane();
    if (dane) {
      await this.zapytaj(async () => {
        this.wyliczenie.set(null);
        this.wyliczenie.set(
          await firstValueFrom(this.http.post<WyliczeniePisma>(`${URL_PISMA}/podglad`, dane)),
        );
      });
    }
  }

  protected async wystaw(): Promise<void> {
    const dane = this.dane();
    if (dane) {
      await this.zapytaj(async () => {
        try {
          const p = await firstValueFrom(
            this.http.post<Pismo>(URL_PISMA, dane, { headers: { 'Idempotency-Key': this.klucz } }),
          );
          await this.router.navigate(['/windykacja', p.id]);
        } catch (e) {
          this.klucz = crypto.randomUUID();
          throw e;
        }
      });
    }
  }

  private dane(): Record<string, unknown> | null {
    const pola = this.formularz()?.zbierz();
    return pola ? { ...pola, rozrachunki: [...this.wybrane()] } : null;
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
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
