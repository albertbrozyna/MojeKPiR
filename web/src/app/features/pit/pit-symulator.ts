import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal, viewChild } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { UkladyService } from '../../core/uklady/uklady.service';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  MetadaneFormularzaPit,
  ScenariuszPit,
  SymulacjaPit,
  etykietaFormyPit,
  komunikatSymulacjiPit,
} from './pit-modele';

const URL = '/api/v1/pit/symulacja';

/** Porównanie skali, podatku liniowego i ryczałtu na założeniach rocznych (układ `pit.symulacja`). */
@Component({
  selector: 'mkp-pit-symulator',
  imports: [
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DostosujWidok,
    DynamicForm,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Symulator form opodatkowania</h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="pit.symulacja" (zapisano)="wczytajMetadane()" />
          <mkp-dynamic-form
            #formularz
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="zalozenia()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            etykieta="Porównaj"
            i18n-etykieta
            (zapisz)="porownaj($event)"
          />
        }
        @if (wynik(); as w) {
          <h2><ng-container i18n>Porównanie za rok</ng-container> {{ w.rok }}</h2>
          <p>
            <ng-container i18n>Przychód:</ng-container> {{ w.przychod }},
            <ng-container i18n>koszty:</ng-container> {{ w.koszty }},
            <ng-container i18n>składki społeczne:</ng-container> {{ w.skladkiSpoleczne }},
            <ng-container i18n>Fundusz Pracy:</ng-container> {{ w.fundusze }}
          </p>
          @if (w.miesiaceKsiegi > 0) {
            <p role="note">
              <ng-container i18n>Pełne miesiące z księgi:</ng-container> {{ w.miesiaceKsiegi }}.
              @if (w.prognoza) {
                <ng-container i18n>Resztę roku przyjęto proporcjonalnie.</ng-container>
              }
            </p>
          }
          @for (o of w.ostrzezenia; track o) {
            <p role="note">{{ opis(o) }}</p>
          }
          <div class="przewijanie" tabindex="0" role="region" aria-label="Wyniki" i18n-aria-label>
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Forma</th>
                  <th scope="col" i18n>Podstawa</th>
                  <th scope="col" i18n>Podatek</th>
                  <th scope="col" i18n>Składka zdrowotna</th>
                  <th scope="col" i18n>Podatek i składki razem</th>
                  <th scope="col" i18n>Zostaje po kosztach</th>
                </tr>
              </thead>
              <tbody>
                @for (f of w.formy; track f.forma; let pierwsza = $first) {
                  <tr>
                    <th scope="row">
                      {{ forma(f.forma) }}
                      @if (pierwsza) {
                        <small i18n>najniższe obciążenie</small>
                      }
                    </th>
                    <td>{{ f.podstawa }}</td>
                    <td>{{ f.podatek }}</td>
                    <td>{{ f.skladkaZdrowotna }}</td>
                    <td>{{ f.obciazenie }}</td>
                    <td>{{ f.doDyspozycji }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @for (f of w.formy; track f.forma) {
            @for (o of f.ostrzezenia; track o) {
              <p role="note">{{ forma(f.forma) }}: {{ opis(o) }}</p>
            }
          }
          <h3 i18n>Założenia</h3>
          <ul>
            @for (z of w.zalozenia; track z) {
              <li>{{ opis(z) }}</li>
            }
          </ul>
          <p>
            <strong>{{ w.zastrzezenie }}</strong>
          </p>
        }
        @if (mozeZapisac()) {
          <div class="pasek">
            <mat-form-field>
              <mat-label i18n>Nazwa scenariusza</mat-label>
              <input
                matInput
                #nazwa
                maxlength="120"
                autocomplete="off"
                (input)="nazwaScenariusza.set(nazwa.value)"
              />
            </mat-form-field>
            <button
              mat-stroked-button
              type="button"
              [disabled]="trwa() || nazwaScenariusza().trim() === ''"
              (click)="zapiszScenariusz()"
              i18n
            >
              Zapisz założenia
            </button>
          </div>
        }
        @if (scenariusze().length > 0) {
          <h2 i18n>Zapisane scenariusze</h2>
          <ul>
            @for (s of scenariusze(); track s.id) {
              <li>
                {{ s.nazwa }}
                <button mat-button type="button" (click)="otworz(s)">
                  <ng-container i18n>Otwórz</ng-container>
                  <span class="cdk-visually-hidden">{{ s.nazwa }}</span>
                </button>
                @if (mozeZapisac()) {
                  <button mat-button type="button" [disabled]="trwa()" (click)="usun(s)">
                    <ng-container i18n>Usuń</ng-container>
                    <span class="cdk-visually-hidden">{{ s.nazwa }}</span>
                  </button>
                }
              </li>
            }
          </ul>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .przewijanie {
      overflow-x: auto;
    }
    table {
      border-collapse: collapse;
    }
    th,
    td {
      padding: 4px 12px;
      text-align: right;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
    th:first-child {
      text-align: left;
    }
    small {
      display: block;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px 16px;
      margin-top: 16px;
    }
  `,
})
export class PitSymulator {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly formularz = viewChild<DynamicForm>('formularz');

  protected readonly meta = signal<MetadaneFormularzaPit | null>(null);
  protected readonly zalozenia = signal<Record<string, unknown>>({ rok: new Date().getFullYear() });
  protected readonly wynik = signal<SymulacjaPit | null>(null);
  protected readonly scenariusze = signal<ScenariuszPit[]>([]);
  protected readonly nazwaScenariusza = signal('');
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly mozeZapisac = signal(false);

  constructor() {
    inject(UkladyService)
      .uprawnienia()
      .then((u) => this.mozeZapisac.set(u.includes('pit.symulacja')))
      .catch(() => this.mozeZapisac.set(false));
    void this.wczytajMetadane();
    void this.wykonaj(() => this.wczytajScenariusze());
  }

  protected forma(f: string): string {
    return etykietaFormyPit(f);
  }

  protected opis(kod: string): string {
    return komunikatSymulacjiPit(kod);
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(this.http.get<MetadaneFormularzaPit>(`${URL}/metadane-formularza`)),
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected async porownaj(wartosci: Record<string, unknown>): Promise<void> {
    this.wynik.set(null);
    await this.wykonaj(async () => {
      this.wynik.set(await firstValueFrom(this.http.post<SymulacjaPit>(URL, wartosci)));
    });
  }

  protected async zapiszScenariusz(): Promise<void> {
    const zalozenia = this.formularz()?.zbierz();
    if (!zalozenia) {
      return;
    }
    await this.wykonaj(async () => {
      await firstValueFrom(
        this.http.post(`${URL}/scenariusze`, { nazwa: this.nazwaScenariusza(), zalozenia }),
      );
      await this.wczytajScenariusze();
      this.komunikat.set($localize`Zapisano scenariusz.`);
    });
  }

  /** Wynik liczy się od nowa, bo zasady i księga mogły się zmienić od zapisu. */
  protected async otworz(s: ScenariuszPit): Promise<void> {
    this.zalozenia.set(s.zalozenia);
    await this.porownaj(s.zalozenia);
  }

  protected async usun(s: ScenariuszPit): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Usunąć scenariusz?`))) {
      return;
    }
    await this.wykonaj(async () => {
      await firstValueFrom(this.http.delete(`${URL}/scenariusze/${s.id}`));
      await this.wczytajScenariusze();
    });
  }

  private async wczytajScenariusze(): Promise<void> {
    this.scenariusze.set(
      (await firstValueFrom(this.http.get<{ items: ScenariuszPit[] }>(`${URL}/scenariusze`))).items,
    );
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await akcja();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
