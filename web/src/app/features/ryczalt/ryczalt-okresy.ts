import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';
import {
  MetadaneFormularzaRyczaltu,
  RozliczenieRoczneRyczaltu,
  komunikatOstrzezeniaRyczaltu,
} from './ryczalt-modele';
import { RyczaltStawki } from './ryczalt-stawki';

const ROCZNE_URL = '/api/v1/ryczalt/rozliczenie-roczne';
const KWOTA = new KwotaPipe();

/** Ryczałt za okresy roku z metadanych (układ `ryczalt.okresy.lista`) i dane do zeznania PIT-28 (układ `ryczalt.rozliczenie_roczne`). */
@Component({
  selector: 'mkp-ryczalt-okresy',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    DynamicForm,
    DynamicList,
    DostosujWidok,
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
          @if (metaRoku(); as m) {
            <mkp-dostosuj-widok
              zasob="ryczalt.rozliczenie_roczne"
              (zapisano)="wczytajMetadaneRoku()"
            />
            <mkp-dynamic-form
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="wartosciRoku()"
              [tylkoPola]="true"
            />
          }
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
  `,
})
export class RyczaltOkresy {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly rok = signal(new Date().getFullYear());
  protected readonly roczne = signal<RozliczenieRoczneRyczaltu | null>(null);
  protected readonly bladRoku = signal<BladZSerwera | null>(null);

  protected readonly metaRoku = signal<MetadaneFormularzaRyczaltu | null>(null);
  /** Pola są tylko do odczytu, więc kwoty pokazujemy od razu sformatowane. */
  protected readonly wartosciRoku = computed(() => {
    const roczne: Record<string, unknown> = { ...this.roczne() };
    for (const p of this.metaRoku()?.pola ?? []) {
      const v = roczne[p.name];
      if (p.type === 'money' && typeof v === 'string') {
        roczne[p.name] = KWOTA.transform(v);
      }
    }
    return roczne;
  });

  constructor() {
    void this.wczytajMetadaneRoku();
    void this.wczytajRok(this.rok());
  }

  protected async wczytajMetadaneRoku(): Promise<void> {
    try {
      this.metaRoku.set(
        await firstValueFrom(
          this.http.get<MetadaneFormularzaRyczaltu>(`${ROCZNE_URL}/metadane-formularza`),
        ),
      );
    } catch (e) {
      this.bladRoku.set(mapujProblem(e, []));
    }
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
        this.http.get<RozliczenieRoczneRyczaltu>(ROCZNE_URL, {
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
