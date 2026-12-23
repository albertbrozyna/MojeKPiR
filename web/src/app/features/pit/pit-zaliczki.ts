import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { RozliczenieRocznePit, etykietaFormyPit, komunikatOstrzezeniaPit } from './pit-modele';

/** Zaliczki PIT roku z metadanych (układ `pit.zaliczki.lista`) i roczne rozliczenie podatku. */
@Component({
  selector: 'mkp-pit-zaliczki',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Zaliczki PIT</h1></mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/pit/wplaty" i18n>Wpłaty PIT</a>
        <a mat-button routerLink="/pit/odliczenia" i18n>Odliczenia i straty</a>
        <a mat-button routerLink="/pit/symulator" i18n>Symulator form</a>
        <mkp-dostosuj-widok zasob="pit.zaliczki.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/pit/zaliczki/metadane-listy"
            daneUrl="/api/v1/pit/zaliczki"
            kluczPreferencji="pit-zaliczki"
            linkWiersza="/pit/zaliczki"
            kluczWiersza="okres"
          />
        }
        <h2 i18n>Rozliczenie roczne</h2>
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
          <p>{{ forma(r.formaOpodatkowania) }}</p>
          <dl>
            <dt i18n>Przychód</dt>
            <dd>{{ r.przychod }}</dd>
            <dt i18n>Koszty</dt>
            <dd>{{ r.koszty }}</dd>
            <dt i18n>Dochód</dt>
            <dd>{{ r.dochod }}</dd>
            <dt i18n>Straty z lat ubiegłych</dt>
            <dd>{{ r.straty }}</dd>
            <dt i18n>Składki społeczne</dt>
            <dd>{{ r.skladkiSpoleczne }}</dd>
            <dt i18n>Składka zdrowotna</dt>
            <dd>{{ r.skladkaZdrowotna }}</dd>
            <dt i18n>Inne odliczenia od dochodu</dt>
            <dd>{{ r.odliczeniaOdDochodu }}</dd>
            <dt i18n>Podstawa opodatkowania</dt>
            <dd>{{ r.podstawa }}</dd>
            <dt i18n>Podatek obliczony</dt>
            <dd>{{ r.podatekObliczony }}</dd>
            <dt i18n>Odliczenia od podatku</dt>
            <dd>{{ r.odliczeniaOdPodatku }}</dd>
            <dt i18n>Podatek należny</dt>
            <dd>{{ r.podatek }}</dd>
            <dt i18n>Wpłacono</dt>
            <dd>{{ r.wplacono }}</dd>
            <dt i18n>Dopłata</dt>
            <dd>{{ r.doZaplaty }}</dd>
            <dt i18n>Nadpłata</dt>
            <dd>{{ r.nadplata }}</dd>
            <dt i18n>Termin zeznania i dopłaty</dt>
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
export class PitZaliczki {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly rok = signal(new Date().getFullYear());
  protected readonly roczne = signal<RozliczenieRocznePit | null>(null);
  protected readonly bladRoku = signal<BladZSerwera | null>(null);

  constructor() {
    void this.wczytajRok(this.rok());
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezeniaPit(kod);
  }

  protected forma(f: string): string {
    return etykietaFormyPit(f);
  }

  protected async wczytajRok(rok: number): Promise<void> {
    this.rok.set(rok);
    this.roczne.set(null);
    this.bladRoku.set(null);
    try {
      const r = await firstValueFrom(
        this.http.get<RozliczenieRocznePit>('/api/v1/pit/rozliczenie-roczne', {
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
