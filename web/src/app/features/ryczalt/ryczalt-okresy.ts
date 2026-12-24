import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { RozliczenieRoczneRyczaltu, komunikatOstrzezeniaRyczaltu } from './ryczalt-modele';
import { RyczaltStawki } from './ryczalt-stawki';

/** Ryczałt za okresy roku z metadanych (układ `ryczalt.okresy.lista`) i dane do zeznania PIT-28. */
@Component({
  selector: 'mkp-ryczalt-okresy',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    DynamicList,
    DostosujWidok,
    DataPipe,
    KwotaPipe,
    RyczaltStawki,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Ryczałt od przychodów</h1></mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/ewidencja-przychodow" i18n>Ewidencja przychodów</a>
        <a mat-button routerLink="/pit/wplaty" i18n>Wpłaty podatku</a>
        <a mat-button routerLink="/pit/odliczenia" i18n>Odliczenia i straty</a>
        <a mat-button routerLink="/pit/symulator" i18n>Symulator form</a>
        <mkp-dostosuj-widok
          zasob="ryczalt.okresy.lista"
          (zapisano)="odswiez.update((n) => n + 1)"
        />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ryczalt/okresy/metadane-listy"
            daneUrl="/api/v1/ryczalt/okresy"
            kluczPreferencji="ryczalt-okresy"
            linkWiersza="/ryczalt"
            kluczWiersza="okres"
          />
        }
        <h2 i18n>Dane do PIT-28</h2>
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
            <dt i18n>Przychód</dt>
            <dd>{{ r.przychod | kwota }}</dd>
            <dt i18n>Straty z lat ubiegłych</dt>
            <dd>{{ r.straty | kwota }}</dd>
            <dt i18n>Składki społeczne</dt>
            <dd>{{ r.skladkiSpoleczne | kwota }}</dd>
            <dt i18n>Składka zdrowotna</dt>
            <dd>{{ r.skladkaZdrowotna | kwota }}</dd>
            <dt i18n>Inne odliczenia od przychodu</dt>
            <dd>{{ r.odliczenia | kwota }}</dd>
            <dt i18n>Podstawa opodatkowania</dt>
            <dd>{{ r.podstawa | kwota }}</dd>
            <dt i18n>Ryczałt od przychodów</dt>
            <dd>{{ r.podatek | kwota }}</dd>
            <dt i18n>Należny za okresy roku</dt>
            <dd>{{ r.nalezne | kwota }}</dd>
            <dt i18n>Wpłacono</dt>
            <dd>{{ r.wplacono | kwota }}</dd>
            <dt i18n>Dopłata</dt>
            <dd>{{ r.doZaplaty | kwota }}</dd>
            <dt i18n>Nadpłata</dt>
            <dd>{{ r.nadplata | kwota }}</dd>
            <dt i18n>Termin zeznania i dopłaty</dt>
            <dd>{{ r.termin | data }}</dd>
          </dl>
          <mkp-ryczalt-stawki [pozycje]="r.pozycje" />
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
export class RyczaltOkresy {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly rok = signal(new Date().getFullYear());
  protected readonly roczne = signal<RozliczenieRoczneRyczaltu | null>(null);
  protected readonly bladRoku = signal<BladZSerwera | null>(null);

  constructor() {
    void this.wczytajRok(this.rok());
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezeniaRyczaltu(kod);
  }

  protected async wczytajRok(rok: number): Promise<void> {
    this.rok.set(rok);
    this.roczne.set(null);
    this.bladRoku.set(null);
    try {
      const r = await firstValueFrom(
        this.http.get<RozliczenieRoczneRyczaltu>('/api/v1/ryczalt/rozliczenie-roczne', {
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
