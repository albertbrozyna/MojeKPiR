import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom, lastValueFrom } from 'rxjs';
import { SessionService } from '../../core/auth/session.service';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';
import { ZalacznikiService } from '../../core/zalaczniki/zalaczniki.service';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

const URL_WYDRUKI = '/api/v1/firma/wydruki';

export interface ElementWydruku {
  kod: string;
  etykieta: string;
  wymagany: boolean;
}

export interface UstawieniaWydrukow {
  wersja: number;
  zmienionoO: string | null;
  jezyk: string | null;
  kolor: string;
  logoZalacznikId: string | null;
  stopka: string | null;
  sekcje: string[];
  kolumny: string[];
  polaWlasne: string[];
  emailTemat: string | null;
  emailTresc: string | null;
  dostepneSekcje: ElementWydruku[];
  dostepneKolumny: ElementWydruku[];
  dostepnePolaWlasne: ElementWydruku[];
}

type Lista = 'sekcje' | 'kolumny' | 'polaWlasne';

export interface PozycjaListy extends ElementWydruku {
  wybrany: boolean;
}

/** Elementy w kolejności edycji: najpierw wybrane (w ustawionej kolejności), potem pominięte. */
export function pozycjeListy(dostepne: ElementWydruku[], wybrane: string[]): PozycjaListy[] {
  return [
    ...wybrane
      .map((k) => dostepne.find((d) => d.kod === k))
      .filter((d): d is ElementWydruku => d !== undefined)
      .map((d) => ({ ...d, wybrany: true })),
    ...dostepne.filter((d) => !wybrane.includes(d.kod)).map((d) => ({ ...d, wybrany: false })),
  ];
}

export function przesunKod(wybrane: string[], kod: string, o: -1 | 1): string[] {
  const i = wybrane.indexOf(kod);
  const j = i + o;
  if (i < 0 || j < 0 || j >= wybrane.length) {
    return wybrane;
  }
  const wynik = [...wybrane];
  wynik.splice(j, 0, ...wynik.splice(i, 1));
  return wynik;
}

/** Wygląd wydruku faktury i treść e-maila (układ `wydruki.ustawienia`): logo, sekcje, kolumny, podgląd i wersje. */
@Component({
  selector: 'mkp-wydruki',
  imports: [DatePipe, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Wydruki i e-mail</h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (ustawienia(); as u) {
          @if (meta(); as m) {
            <mkp-dostosuj-widok zasob="wydruki.ustawienia" (zapisano)="wczytajMetadane()" />
            <mkp-dynamic-form
              #formularz
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="u"
              [bledySerwera]="blad()"
              [tylkoPola]="true"
            />
            <p class="podpowiedz" i18n>
              W temacie i treści możesz użyć pól: {{ polaSzablonu }}. Puste pole oznacza tekst
              domyślny programu.
            </p>

            <h2 i18n>Logo</h2>
            <p>
              @if (logo()) {
                <ng-container i18n>Logo jest ustawione.</ng-container>
              } @else {
                <ng-container i18n>Brak logo.</ng-container>
              }
            </p>
            @if (edytowalne()) {
              <label>
                <ng-container i18n>Wybierz plik (JPEG lub PNG, do 1 MB)</ng-container>
                <input
                  type="file"
                  accept=".jpg,.jpeg,.png"
                  [disabled]="trwa()"
                  (change)="wgrajLogo($event)"
                />
              </label>
              @if (logo()) {
                <button mat-button type="button" (click)="logo.set(null)" i18n>Usuń logo</button>
              }
            }

            @for (l of listy(); track l.klucz) {
              @if (l.pozycje.length > 0) {
                <fieldset [disabled]="!edytowalne()">
                  <legend>{{ l.tytul }}</legend>
                  <ul>
                    @for (p of l.pozycje; track p.kod) {
                      <li>
                        <label>
                          <input
                            type="checkbox"
                            [checked]="p.wybrany"
                            [disabled]="p.wymagany"
                            (change)="przelacz(l.klucz, p.kod)"
                          />
                          {{ p.etykieta }}
                          @if (p.wymagany) {
                            <span class="podpowiedz" i18n>(wymagane)</span>
                          }
                        </label>
                        @if (p.wybrany) {
                          <button
                            type="button"
                            [attr.aria-label]="etykietaWyzej(p.etykieta)"
                            (click)="przesun(l.klucz, p.kod, -1)"
                          >
                            ↑
                          </button>
                          <button
                            type="button"
                            [attr.aria-label]="etykietaNizej(p.etykieta)"
                            (click)="przesun(l.klucz, p.kod, 1)"
                          >
                            ↓
                          </button>
                        }
                      </li>
                    }
                  </ul>
                </fieldset>
              }
            }

            <div class="przyciski">
              @if (edytowalne()) {
                <button mat-flat-button type="button" [disabled]="trwa()" (click)="zapisz()" i18n>
                  Zapisz
                </button>
              }
              <button mat-stroked-button type="button" [disabled]="trwa()" (click)="podglad()" i18n>
                Podgląd PDF
              </button>
              @if (edytowalne() && u.wersja > 0) {
                <button mat-button type="button" [disabled]="trwa()" (click)="przywroc(0)" i18n>
                  Przywróć ustawienia domyślne
                </button>
              }
            </div>
          }
          @if (wersje().length > 1) {
            <h2 i18n>Poprzednie wersje</h2>
            <ul>
              @for (w of wersje().slice(1); track w.wersja) {
                <li>
                  {{ w.wersja }} — {{ w.zmienionoO | date: 'yyyy-MM-dd HH:mm' }}
                  @if (edytowalne()) {
                    <button
                      mat-button
                      type="button"
                      [disabled]="trwa()"
                      [attr.aria-label]="etykietaPrzywroc(w.wersja)"
                      (click)="przywroc(w.wersja)"
                      i18n
                    >
                      Przywróć
                    </button>
                  }
                </li>
              }
            </ul>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .przyciski {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      margin: 12px 0;
    }
    fieldset {
      margin: 12px 0;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 4px;
    }
    fieldset ul {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    .podpowiedz {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class Wydruki {
  private readonly http = inject(HttpClient);
  private readonly pliki = inject(PlikiZSerwera);
  private readonly zalaczniki = inject(ZalacznikiService);
  private readonly sesja = inject(SessionService);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly formularz = viewChild<DynamicForm>('formularz');

  protected readonly polaSzablonu = '{numer}, {data}, {termin}, {kwota}, {sprzedawca}, {nabywca}';
  protected readonly ustawienia = signal<UstawieniaWydrukow | null>(null);
  protected readonly wersje = signal<UstawieniaWydrukow[]>([]);
  protected readonly meta = signal<{
    pola: MetadanePola[];
    uklad?: UkladZastosowany | null;
  } | null>(null);
  protected readonly logo = signal<string | null>(null);
  protected readonly wybrane = signal<Record<Lista, string[]>>({
    sekcje: [],
    kolumny: [],
    polaWlasne: [],
  });
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly edytowalne = computed(
    () => this.meta()?.pola.some((p) => p.editable) ?? false,
  );
  protected readonly listy = computed(() => {
    const u = this.ustawienia();
    const w = this.wybrane();
    return u
      ? [
          {
            klucz: 'sekcje' as const,
            tytul: $localize`Sekcje wydruku`,
            pozycje: pozycjeListy(u.dostepneSekcje, w.sekcje),
          },
          {
            klucz: 'kolumny' as const,
            tytul: $localize`Kolumny pozycji`,
            pozycje: pozycjeListy(u.dostepneKolumny, w.kolumny),
          },
          {
            klucz: 'polaWlasne' as const,
            tytul: $localize`Pola własne na wydruku`,
            pozycje: pozycjeListy(u.dostepnePolaWlasne, w.polaWlasne),
          },
        ]
      : [];
  });

  constructor() {
    void this.wykonaj(async () => {
      this.ustaw(await firstValueFrom(this.http.get<UstawieniaWydrukow>(URL_WYDRUKI)));
      await this.wczytajMetadane();
      await this.wczytajWersje();
    });
  }

  protected etykietaWyzej(nazwa: string): string {
    return $localize`Wyżej: ${nazwa}`;
  }

  protected etykietaNizej(nazwa: string): string {
    return $localize`Niżej: ${nazwa}`;
  }

  protected etykietaPrzywroc(wersja: number): string {
    return $localize`Przywróć wersję ${wersja}`;
  }

  protected przelacz(lista: Lista, kod: string): void {
    this.wybrane.update((w) => ({
      ...w,
      [lista]: w[lista].includes(kod) ? w[lista].filter((k) => k !== kod) : [...w[lista], kod],
    }));
  }

  protected przesun(lista: Lista, kod: string, o: -1 | 1): void {
    this.wybrane.update((w) => ({ ...w, [lista]: przesunKod(w[lista], kod, o) }));
  }

  /** Plik trafia do załączników firmy; ustawienie zaczyna działać po zapisaniu formularza. */
  protected async wgrajLogo(zdarzenie: Event): Promise<void> {
    const pole = zdarzenie.target as HTMLInputElement;
    const plik = pole.files?.[0];
    const firma = this.sesja.kontekst()?.activeFirm?.id;
    if (!plik || !firma) {
      return;
    }
    await this.wykonaj(async () => {
      const wynik = await lastValueFrom(
        this.zalaczniki.wyslij('/api/v1/zalaczniki', 'firma', firma, plik),
      );
      if (wynik.rodzaj === 'gotowe') {
        this.logo.set(wynik.zalacznik.id);
        this.komunikat.set(
          $localize`Logo wgrane. Zapisz ustawienia, żeby pojawiło się na fakturach.`,
        );
      }
    });
    pole.value = '';
  }

  protected async zapisz(): Promise<void> {
    const dane = this.dane();
    if (dane) {
      await this.wykonaj(async () => {
        this.ustaw(await firstValueFrom(this.http.put<UstawieniaWydrukow>(URL_WYDRUKI, dane)));
        this.komunikat.set($localize`Ustawienia zapisane.`);
        await this.wczytajWersje();
      });
    }
  }

  /** Podgląd bieżących, także niezapisanych ustawień na przykładowej fakturze. */
  protected async podglad(): Promise<void> {
    const dane = this.dane();
    if (dane) {
      await this.wykonaj(() => this.pliki.pobierz(`${URL_WYDRUKI}/podglad`, 'podglad.pdf', dane));
    }
  }

  protected async przywroc(wersja: number): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Przywrócić wybrane ustawienia wydruków?`))) {
      return;
    }
    await this.wykonaj(async () => {
      this.ustaw(
        await firstValueFrom(
          this.http.post<UstawieniaWydrukow>(`${URL_WYDRUKI}/wersje/${wersja}/przywroc`, null),
        ),
      );
      this.komunikat.set($localize`Ustawienia przywrócone.`);
      await this.wczytajWersje();
    });
  }

  protected async wczytajMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(
        this.http.get<{ pola: MetadanePola[] }>(`${URL_WYDRUKI}/metadane-formularza`),
      ),
    );
  }

  private async wczytajWersje(): Promise<void> {
    this.wersje.set(
      await firstValueFrom(this.http.get<UstawieniaWydrukow[]>(`${URL_WYDRUKI}/wersje`)),
    );
  }

  private dane(): Record<string, unknown> | null {
    const pola = this.formularz()?.zbierz();
    return pola
      ? {
          ...pola,
          ...this.wybrane(),
          logoZalacznikId: this.logo(),
          wersja: this.ustawienia()?.wersja ?? 0,
        }
      : null;
  }

  private ustaw(u: UstawieniaWydrukow): void {
    this.ustawienia.set(u);
    this.logo.set(u.logoZalacznikId);
    this.wybrane.set({ sekcje: u.sekcje, kolumny: u.kolumny, polaWlasne: u.polaWlasne });
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
