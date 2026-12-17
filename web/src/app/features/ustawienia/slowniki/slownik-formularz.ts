import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { BladZSerwera, mapujProblem } from '../../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola } from '../../../core/ui-engine/models';
import type { UkladModel } from '../../../core/uklady/uklad-model';
import { ActionBar } from '../../../shared/ui/action-bar';
import { DostosujWidok } from '../../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../../shared/ui/dynamic-form';
import { PozycjaSlownika, Slownik, SlownikiApi, akcjeDlaPaska } from './slowniki-api';
import { TlumaczeniaEdytor, WierszTlumaczenia, doSlownika, doWierszy } from './tlumaczenia-edytor';

interface EdytowanaPozycja {
  /** Kod istniejącej pozycji (edycja) albo `null` (nowa pozycja). */
  kodIstniejacej: string | null;
  kod: string;
  etykieta: string;
  kolor: string;
  wartosc: string;
  tlumaczenia: WierszTlumaczenia[];
}

const PUSTA: EdytowanaPozycja = {
  kodIstniejacej: null,
  kod: '',
  etykieta: '',
  kolor: '',
  wartosc: '',
  tlumaczenia: [],
};

/** Zamienia elementy listy miejscami (kolejność pozycji). */
export function przesun(kody: string[], indeks: number, o: -1 | 1): string[] {
  const cel = indeks + o;
  if (cel < 0 || cel >= kody.length) {
    return kody;
  }
  const wynik = [...kody];
  const [element] = wynik.splice(indeks, 1);
  wynik.splice(cel, 0, element as string);
  return wynik;
}

/**
 * Ekran słownika (ADR-068): dane słownika z metadanych (`mkp-dynamic-form` + edytor układu `slownik.formularz`), tłumaczenia nazwy
 * oraz pozycje (dodawanie, edycja, kolejność, dezaktywacja zamiast usuwania). Słownik wbudowany (z kodu/pluginu) jest tylko do odczytu.
 */
@Component({
  selector: 'mkp-slownik-formularz',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DynamicForm,
    DostosujWidok,
    ActionBar,
    TlumaczeniaEdytor,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (slownik(); as s) {
            {{ s.nazwaWyswietlana }}
          } @else {
            <ng-container i18n>Nowy słownik</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (gotowy()) {
          @if (slownik()?.wbudowany) {
            <p i18n>Słownik wbudowany (z modułu lub dodatku) — tylko do odczytu.</p>
          } @else {
            <mkp-dostosuj-widok zasob="slownik.formularz" (zapisano)="zaladuj()" />
            <mkp-dynamic-form
              [pola]="pola()"
              [uklad]="uklad()"
              [wartosci]="dane()"
              [bledySerwera]="blad()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
            <mkp-tlumaczenia-edytor
              legenda="Tłumaczenia nazwy"
              i18n-legenda
              [wiersze]="tlumaczeniaNazwy()"
              (zmiana)="tlumaczeniaNazwy.set($event)"
            />
            @if (akcje().length > 0) {
              <mkp-action-bar [akcje]="akcje()" (wykonano)="zaladuj()" (blad)="blad.set($event)" />
            }
          }

          @if (slownik(); as s) {
            <h2 i18n>Pozycje</h2>
            <table class="pozycje">
              <thead>
                <tr>
                  <th i18n>Kod</th>
                  <th i18n>Etykieta</th>
                  <th i18n>Wartość pomocnicza</th>
                  <th i18n>Stan</th>
                  @if (!s.wbudowany) {
                    <th><span class="sr" i18n>Akcje</span></th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (
                  p of s.pozycje;
                  track p.kod;
                  let i = $index;
                  let pierwsza = $first;
                  let ostatnia = $last
                ) {
                  <tr [class.nieaktywna]="!p.aktywna">
                    <td>
                      @if (p.kolor) {
                        <span class="kolor" [style.background]="p.kolor" aria-hidden="true"></span>
                      }
                      {{ p.kod }}
                    </td>
                    <td>{{ p.etykietaWyswietlana }}</td>
                    <td>{{ p.wartosc }}</td>
                    <td>
                      @if (p.aktywna) {
                        <ng-container i18n>aktywna</ng-container>
                      } @else {
                        <ng-container i18n>nieaktywna</ng-container>
                      }
                    </td>
                    @if (!s.wbudowany) {
                      <td class="akcje">
                        <button mat-button type="button" (click)="edytujPozycje(p)" i18n>
                          Edytuj
                        </button>
                        <button
                          mat-button
                          type="button"
                          [disabled]="pierwsza"
                          (click)="przenies(i, -1)"
                          i18n-aria-label
                          aria-label="Przenieś wyżej"
                        >
                          ↑
                        </button>
                        <button
                          mat-button
                          type="button"
                          [disabled]="ostatnia"
                          (click)="przenies(i, 1)"
                          i18n-aria-label
                          aria-label="Przenieś niżej"
                        >
                          ↓
                        </button>
                        <button mat-button type="button" (click)="przelacz(p)">
                          @if (p.aktywna) {
                            <ng-container i18n>Dezaktywuj</ng-container>
                          } @else {
                            <ng-container i18n>Aktywuj</ng-container>
                          }
                        </button>
                      </td>
                    }
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="5" i18n>Brak pozycji.</td>
                  </tr>
                }
              </tbody>
            </table>

            @if (!s.wbudowany && s.id) {
              <form class="pozycja" (ngSubmit)="zapiszPozycje()">
                <h3>
                  @if (pozycja().kodIstniejacej) {
                    <ng-container i18n>Edycja pozycji</ng-container>
                  } @else {
                    <ng-container i18n>Nowa pozycja</ng-container>
                  }
                </h3>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Kod</mat-label>
                  <input
                    matInput
                    name="kod"
                    required
                    maxlength="64"
                    pattern="^[a-z0-9][a-z0-9_.\\-]*$"
                    [disabled]="pozycja().kodIstniejacej !== null"
                    [ngModel]="pozycja().kod"
                    (ngModelChange)="ustaw('kod', $event)"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Etykieta</mat-label>
                  <input
                    matInput
                    name="etykieta"
                    required
                    maxlength="200"
                    [ngModel]="pozycja().etykieta"
                    (ngModelChange)="ustaw('etykieta', $event)"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Kolor (#rrggbb)</mat-label>
                  <input
                    matInput
                    name="kolor"
                    maxlength="7"
                    [ngModel]="pozycja().kolor"
                    (ngModelChange)="ustaw('kolor', $event)"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Wartość pomocnicza</mat-label>
                  <input
                    matInput
                    name="wartosc"
                    maxlength="200"
                    [ngModel]="pozycja().wartosc"
                    (ngModelChange)="ustaw('wartosc', $event)"
                  />
                </mat-form-field>
                <mkp-tlumaczenia-edytor
                  legenda="Tłumaczenia etykiety"
                  i18n-legenda
                  [wiersze]="pozycja().tlumaczenia"
                  (zmiana)="pozycja.set({ ...pozycja(), tlumaczenia: $event })"
                />
                <button mat-flat-button type="submit" [disabled]="trwa()" i18n>
                  Zapisz pozycję
                </button>
                @if (pozycja().kodIstniejacej) {
                  <button mat-button type="button" (click)="pozycja.set(pusta)" i18n>Anuluj</button>
                }
              </form>
            }
          }
          @if (blad(); as b) {
            <p class="blad" role="alert">{{ b.komunikat }}</p>
          }
        } @else if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        <a mat-button routerLink="/ustawienia/slowniki" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .pozycje {
      width: 100%;
      border-collapse: collapse;
    }
    .pozycje th,
    .pozycje td {
      text-align: start;
      padding: 0.25rem 0.5rem;
    }
    .nieaktywna {
      opacity: 0.6;
    }
    .kolor {
      display: inline-block;
      width: 0.75rem;
      height: 0.75rem;
      border-radius: 50%;
      margin-inline-end: 0.5rem;
    }
    .pozycja {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      align-items: baseline;
      margin-block: 1rem;
    }
    .pozycja h3,
    .pozycja mkp-tlumaczenia-edytor {
      flex-basis: 100%;
    }
    .sr {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class SlownikFormularz implements OnInit {
  private readonly api = inject(SlownikiApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly pusta = PUSTA;
  protected readonly kod = signal<string | null>(null);
  protected readonly slownik = signal<Slownik | null>(null);
  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly uklad = signal<UkladModel | null>(null);
  protected readonly dane = signal<Record<string, unknown> | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly tlumaczeniaNazwy = signal<WierszTlumaczenia[]>([]);
  protected readonly pozycja = signal<EdytowanaPozycja>(PUSTA);
  protected readonly gotowy = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);

  async ngOnInit(): Promise<void> {
    const kod = this.route.snapshot.paramMap.get('kod');
    this.kod.set(kod && kod !== 'nowy' ? kod : null);
    await this.zaladuj();
  }

  async zaladuj(): Promise<void> {
    const kod = this.kod();
    try {
      let id: string | null = null;
      if (kod) {
        const znaleziony = await this.api.poKodzie(kod);
        if (!znaleziony) {
          this.blad.set({
            status: 404,
            komunikat: $localize`Słownik nie istnieje.`,
            kod: 'slownik.nie_istnieje',
            traceId: null,
            bledyPol: {},
            bledyOgolne: [],
          });
          return;
        }
        id = znaleziony.id;
        if (id) {
          const odp = await this.api.szczegoly(id);
          this.slownik.set(odp.data);
          this.akcje.set(akcjeDlaPaska(odp._actions));
        } else {
          this.slownik.set(znaleziony);
        }
        const s = this.slownik();
        this.dane.set(s ? { kod: s.kod, nazwa: s.nazwa, opis: s.opis, aktywny: s.aktywny } : null);
        this.tlumaczeniaNazwy.set(doWierszy(s?.nazwaTlumaczenia));
      }
      if (!this.slownik()?.wbudowany) {
        const meta = await this.api.metadaneFormularza(id);
        this.pola.set(meta.pola);
        this.uklad.set(meta.uklad?.uklad ?? null);
      }
      this.gotowy.set(true);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapisz(payload: Record<string, unknown>): Promise<void> {
    await this.wykonaj(async () => {
      const dane = {
        nazwa: payload['nazwa'],
        opis: payload['opis'] ?? null,
        nazwaTlumaczenia: doSlownika(this.tlumaczeniaNazwy()),
      };
      const id = this.slownik()?.id;
      if (id) {
        this.slownik.set(await this.api.zmien(id, dane));
      } else {
        const utworzony = await this.api.utworz({ ...dane, kod: payload['kod'] });
        await this.router.navigate(['/ustawienia/slowniki', utworzony.kod]);
      }
    });
  }

  protected edytujPozycje(p: PozycjaSlownika): void {
    this.pozycja.set({
      kodIstniejacej: p.kod,
      kod: p.kod,
      etykieta: p.etykieta,
      kolor: p.kolor ?? '',
      wartosc: p.wartosc ?? '',
      tlumaczenia: doWierszy(p.etykietaTlumaczenia),
    });
  }

  protected ustaw(pole: 'kod' | 'etykieta' | 'kolor' | 'wartosc', wartosc: string): void {
    this.pozycja.set({ ...this.pozycja(), [pole]: wartosc });
  }

  protected async zapiszPozycje(): Promise<void> {
    const id = this.slownik()?.id;
    if (!id) {
      return;
    }
    const p = this.pozycja();
    const dane = {
      etykieta: p.etykieta,
      etykietaTlumaczenia: doSlownika(p.tlumaczenia),
      kolor: p.kolor.trim() || null,
      wartosc: p.wartosc.trim() || null,
    };
    await this.wykonaj(async () => {
      this.slownik.set(
        p.kodIstniejacej
          ? await this.api.zmienPozycje(id, p.kodIstniejacej, dane)
          : await this.api.dodajPozycje(id, { ...dane, kod: p.kod }),
      );
      this.pozycja.set(PUSTA);
    });
  }

  protected async przenies(indeks: number, o: -1 | 1): Promise<void> {
    const s = this.slownik();
    if (!s?.id) {
      return;
    }
    const kody = przesun(
      s.pozycje.map((p) => p.kod),
      indeks,
      o,
    );
    await this.wykonaj(async () => this.slownik.set(await this.api.ustawKolejnosc(s.id!, kody)));
  }

  protected async przelacz(p: PozycjaSlownika): Promise<void> {
    const id = this.slownik()?.id;
    if (!id) {
      return;
    }
    await this.wykonaj(async () => {
      await this.api.przelaczPozycje(id, p.kod, !p.aktywna);
      this.slownik.set((await this.api.szczegoly(id)).data);
    });
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await akcja();
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          this.pola().map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
