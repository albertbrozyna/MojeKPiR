import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { RozliczenieRoczneZdrowotnej, komunikatOstrzezeniaZus } from './zus-modele';

/** Składki ZUS roku z metadanych (układ `zus.skladki.lista`) i roczne rozliczenie składki zdrowotnej. */
@Component({
  selector: 'mkp-zus-skladki',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Składki ZUS</h1></mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/zus/platnosci" i18n>Wpłaty do ZUS</a>
        <a mat-button routerLink="/zus/ustawienia" i18n>Ustawienia ZUS</a>
        <mkp-dostosuj-widok zasob="zus.skladki.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/zus/skladki/metadane-listy"
            daneUrl="/api/v1/zus/skladki"
            kluczPreferencji="zus-skladki"
            linkWiersza="/zus/skladki"
            kluczWiersza="miesiac"
          />
        }
        <h2 i18n>Roczne rozliczenie składki zdrowotnej</h2>
        <div class="pasek">
          <button mat-stroked-button type="button" (click)="wczytajRok(rok() - 1)" i18n>
            Poprzedni rok
          </button>
          <strong aria-live="polite">{{ rok() }}</strong>
          <button mat-stroked-button type="button" (click)="wczytajRok(rok() + 1)" i18n>
            Następny rok
          </button>
        </div>
        @if (bladRoku(); as b) {
          <p role="note">{{ b.komunikat }}</p>
        }
        @if (roczne(); as r) {
          @for (o of r.ostrzezenia; track o) {
            <p role="note">{{ ostrzezenie(o) }}</p>
          }
          <dl>
            <dt i18n>Dochód albo przychód roku</dt>
            <dd>{{ r.podstawaObliczen }}</dd>
            <dt i18n>Podstawa roczna</dt>
            <dd>
              {{ r.podstawaRoczna }} ({{ r.miesiace }} <ng-container i18n>mies.</ng-container>)
            </dd>
            <dt i18n>Składka roczna</dt>
            <dd>{{ r.skladkaRoczna }}</dd>
            <dt i18n>Suma składek należnych</dt>
            <dd>{{ r.sumaNaleznych }}</dd>
            <dt i18n>Suma składek zapłaconych</dt>
            <dd>{{ r.sumaZaplaconych }}</dd>
            <dt i18n>Dopłata</dt>
            <dd>{{ r.doplata }}</dd>
            <dt i18n>Do zwrotu</dt>
            <dd>{{ r.zwrot }}</dd>
            <dt i18n>Termin rozliczenia</dt>
            <dd>{{ r.termin }}</dd>
          </dl>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px 16px;
    }
    dl {
      display: grid;
      grid-template-columns: max-content auto;
      gap: 4px 16px;
    }
    dd {
      margin: 0;
    }
  `,
})
export class ZusSkladki {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly rok = signal(new Date().getFullYear());
  protected readonly roczne = signal<RozliczenieRoczneZdrowotnej | null>(null);
  protected readonly bladRoku = signal<BladZSerwera | null>(null);

  constructor() {
    void this.wczytajRok(this.rok());
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezeniaZus(kod);
  }

  protected async wczytajRok(rok: number): Promise<void> {
    this.rok.set(rok);
    this.roczne.set(null);
    this.bladRoku.set(null);
    try {
      const r = await firstValueFrom(
        this.http.get<RozliczenieRoczneZdrowotnej>('/api/v1/zus/zdrowotna/rozliczenie-roczne', {
          params: { rok },
        }),
      );
      if (this.rok() === rok) {
        this.roczne.set(r);
      }
    } catch (e) {
      if (this.rok() === rok) {
        this.bladRoku.set(mapujProblem(e, []));
      }
    }
  }
}
