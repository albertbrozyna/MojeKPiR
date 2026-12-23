import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
  viewChildren,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { rozdzielBledy, tylkoDoOdczytu } from '../kpir/spis-formularz';
import {
  AKCJE_EKRANU_FAKTURY,
  Faktura,
  KorektaSkrot,
  MetadaneFormularzaFaktury,
  PozycjaWEdycji,
  daneFaktury,
  etykietaStatusuFaktury,
  etykietaStawki,
  komunikatOstrzezenia,
  wartosciFaktury,
  wartosciNowejFaktury,
  wartosciNowejPozycji,
} from './faktura-formularz';

const URL = '/api/v1/faktury';
const dzisiaj = (): string => new Date().toISOString().slice(0, 10);

/**
 * Faktura sprzedaży VAT (05a-2): nagłówek (zasób układu `faktura.formularz`) i powtarzalne pozycje (`faktura.pozycja`) z metadanych,
 * podgląd sum per stawka liczony na serwerze (`faktury/przelicz` — jedno źródło zaokrągleń), wystawienie i usunięcie szkicu z `_actions`.
 */
@Component({
  selector: 'mkp-faktura',
  imports: [RouterLink, MatButtonModule, MatCardModule, ActionBar, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (faktura(); as f) {
            @if (f.korekta) {
              <ng-container i18n>Faktura korygująca</ng-container>
            } @else {
              <ng-container i18n>Faktura</ng-container>
            }
            {{ f.numer ?? '' }}
            <span class="status">{{ status(f.status) }}</span>
          } @else {
            <ng-container i18n>Nowa faktura</ng-container>
          }
        </h1>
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
        @if (faktura()?.korekta; as k) {
          <p>
            <ng-container i18n>Korekta nr {{ k.nrKorekty }} do faktury</ng-container>
            <a [routerLink]="['/faktury', k.korygowanaFakturaId]">{{ k.korygowanyNumer }}</a>
            ({{ k.korygowanaDataWystawienia }}).
            <ng-container i18n>Pozycje poniżej to stan po korekcie, a sumy — różnica.</ng-container>
          </p>
        }
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok [zasob]="zasobUkladu()" (zapisano)="przeladujMetadane()" />
          </div>
          <mkp-dynamic-form
            #naglowek
            [pola]="polaNaglowka()"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosciNaglowka()"
            [bledySerwera]="bladNaglowka()"
            [tylkoPola]="true"
          />

          <h2 i18n>Pozycje</h2>
          <div class="pasek">
            <mkp-dostosuj-widok zasob="faktura.pozycja" (zapisano)="przeladujMetadane()" />
          </div>
          @for (p of pozycje(); track p.klucz; let i = $index) {
            <section class="pozycja" [attr.aria-label]="etykietaPozycji(i)">
              <h3>{{ etykietaPozycji(i) }}</h3>
              <mkp-dynamic-form
                #pozycja
                [pola]="polaPozycji()"
                [wartosci]="p.wartosci"
                [bledySerwera]="bledyPozycji()[i] ?? null"
                [tylkoPola]="true"
              >
                @if (edytowalna()) {
                  <button mat-button type="button" (click)="usunPozycje(p.klucz)" i18n>
                    Usuń pozycję
                  </button>
                }
              </mkp-dynamic-form>
            </section>
          } @empty {
            <p i18n>Faktura nie ma pozycji.</p>
          }
          @if (edytowalna()) {
            <button mat-stroked-button type="button" (click)="dodajPozycje()" i18n>
              Dodaj pozycję
            </button>
          }

          @if (faktura()?.korekta; as k) {
            <table class="sumy" aria-label="Pozycje przed korektą" i18n-aria-label>
              <caption i18n>
                Przed korektą
              </caption>
              <thead>
                <tr>
                  <th i18n>Nazwa</th>
                  <th i18n>Ilość</th>
                  <th i18n>Cena</th>
                  <th i18n>Stawka</th>
                  <th i18n>Wartość</th>
                </tr>
              </thead>
              <tbody>
                @for (p of k.pozycjePrzed; track p['lp']) {
                  <tr>
                    <td>{{ p['nazwa'] }}</td>
                    <td>{{ p['ilosc'] }}</td>
                    <td>{{ p['cenaJednostkowa'] }}</td>
                    <td>{{ stawka(tekst(p['stawkaVat'])) }}</td>
                    <td>{{ p['wartosc'] }}</td>
                  </tr>
                }
              </tbody>
            </table>
          }

          @if (podglad(); as f) {
            @if (f.korekta; as k) {
              <p i18n>Brutto przed: {{ k.bruttoPrzed }}, po korekcie: {{ k.bruttoPo }}</p>
            }
            <table class="sumy" aria-label="Podsumowanie stawek" i18n-aria-label>
              <thead>
                <tr>
                  <th i18n>Stawka</th>
                  <th i18n>Netto</th>
                  <th i18n>VAT</th>
                  <th i18n>Brutto</th>
                </tr>
              </thead>
              <tbody>
                @for (s of f.podsumowanie; track s.stawkaVat) {
                  <tr>
                    <td>{{ stawka(s.stawkaVat) }}</td>
                    <td>{{ s.netto }}</td>
                    <td>{{ s.vat }}</td>
                    <td>{{ s.brutto }}</td>
                  </tr>
                }
                <tr>
                  <th i18n>Razem</th>
                  <th>{{ f.nettoRazem }}</th>
                  <th>{{ f.vatRazem }}</th>
                  <th>{{ f.bruttoRazem }}</th>
                </tr>
              </tbody>
            </table>
            @if (f.waluta && f.waluta !== 'PLN') {
              @if (f.kurs; as k) {
                <p>
                  <ng-container i18n>Kwoty w {{ f.waluta }}, kurs {{ k.kurs }}</ng-container>
                  @if (k.numerTabeli) {
                    <ng-container i18n>(tabela {{ k.numerTabeli }} z {{ k.dataTabeli }})</ng-container>
                  }
                </p>
              }
              @if (f.podsumowaniePln; as pln) {
                <table class="sumy" aria-label="Podsumowanie w złotych" i18n-aria-label>
                  <thead>
                    <tr>
                      <th i18n>Stawka</th>
                      <th i18n>Netto PLN</th>
                      <th i18n>VAT PLN</th>
                      <th i18n>Brutto PLN</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (s of pln; track s.stawkaVat) {
                      <tr>
                        <td>{{ stawka(s.stawkaVat) }}</td>
                        <td>{{ s.netto }}</td>
                        <td>{{ s.vat }}</td>
                        <td>{{ s.brutto }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              }
            }
            @for (o of f.ostrzezenia; track o) {
              <p class="ostrzezenie" role="note">{{ ostrzezenie(o) }}</p>
            }
          }

          @if (korekty().length > 0) {
            <h2 i18n>Korekty</h2>
            <ul>
              @for (k of korekty(); track k.id) {
                <li>
                  <a [routerLink]="['/faktury', k.id]">{{ k.numer ?? status(k.status) }}</a>
                  — {{ k.dataWystawienia }}, {{ k.bruttoRazem }}
                </li>
              }
            </ul>
          }

          <div class="przyciski">
            @if (edytowalna()) {
              <button mat-flat-button type="button" [disabled]="trwa()" (click)="zapisz()" i18n>
                Zapisz szkic
              </button>
              <button
                mat-stroked-button
                type="button"
                [disabled]="trwa()"
                (click)="przelicz()"
                i18n
              >
                Przelicz
              </button>
            }
            @for (a of akcjeEkranu(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.aria-describedby]="a.enabled ? null : 'powod-' + a.id"
                (click)="wykonajAkcje(a)"
              >
                {{ a.label }}
              </button>
              @if (!a.enabled && a.disabledReason) {
                <span class="powod" [id]="'powod-' + a.id">{{ a.disabledReason }}</span>
              }
            }
            @if (akcjeDodatkowe().length > 0) {
              <mkp-action-bar
                [akcje]="akcjeDodatkowe()"
                (wykonano)="przeladuj()"
                (blad)="blad.set($event)"
              />
            }
            <a mat-button routerLink="/faktury" i18n>Wróć do listy</a>
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek,
    .przyciski {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
      margin: 8px 0;
    }
    .pozycja {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 4px;
      padding: 8px 12px;
      margin-bottom: 8px;
    }
    .pozycja h3 {
      margin: 0 0 8px;
      font: var(--mat-sys-title-small);
    }
    .sumy {
      border-collapse: collapse;
      margin: 12px 0;
    }
    .sumy th,
    .sumy td {
      padding: 4px 12px;
      text-align: right;
    }
    .powod,
    .ostrzezenie {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .status {
      margin-left: 12px;
      font: var(--mat-sys-body-medium);
    }
  `,
})
export class FakturaEkran {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  private readonly naglowek = viewChild<DynamicForm>('naglowek');
  private readonly formularzePozycji = viewChildren<DynamicForm>('pozycja');

  protected readonly meta = signal<MetadaneFormularzaFaktury | null>(null);
  protected readonly faktura = signal<Faktura | null>(null);
  protected readonly podglad = signal<Faktura | null>(null);
  protected readonly korekty = signal<KorektaSkrot[]>([]);
  protected readonly zasobUkladu = computed(() =>
    this.faktura()?.korekta ? 'faktura.korekta' : 'faktura.formularz',
  );
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wartosciNaglowka = signal<Record<string, unknown>>({});
  protected readonly pozycje = signal<PozycjaWEdycji[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladNaglowka = signal<BladZSerwera | null>(null);
  protected readonly bledyPozycji = signal<Record<number, BladZSerwera>>({});
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  private licznik = 0;

  /** Nowa faktura — edytowalna, gdy metadane pozwalają; istniejąca — tylko gdy serwer oferuje aktywną akcję `edytuj` (szkic). */
  protected readonly edytowalna = computed(() =>
    this.faktura()
      ? this.akcje().some((a) => a.id === 'edytuj' && a.enabled)
      : (this.meta()?.pola.some((p) => p.editable) ?? false),
  );
  protected readonly polaNaglowka = computed(() => this.polaWgStanu(this.meta()?.pola ?? []));
  protected readonly polaPozycji = computed(() => this.polaWgStanu(this.meta()?.polaPozycji ?? []));
  protected readonly akcjeEkranu = computed(() =>
    this.akcje().filter((a) => AKCJE_EKRANU_FAKTURY.has(a.id) && a.id !== 'edytuj'),
  );
  protected readonly akcjeDodatkowe = computed(() =>
    this.akcje().filter((a) => !AKCJE_EKRANU_FAKTURY.has(a.id)),
  );

  constructor() {
    // Przejście między fakturą a jej korektą nie tworzy komponentu od nowa — reagujemy na zmianę parametru trasy.
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe(() => {
      this.komunikat.set(null);
      void this.przeladuj();
    });
  }

  protected tekst(v: unknown): string {
    return typeof v === 'string' ? v : '';
  }

  protected status(s: string): string {
    return etykietaStatusuFaktury(s);
  }

  protected stawka(s: string): string {
    return etykietaStawki(s);
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezenia(kod);
  }

  protected etykietaPozycji(i: number): string {
    const nr = i + 1;
    return $localize`Pozycja ${nr}`;
  }

  protected dodajPozycje(): void {
    this.pozycje.update((p) => [...p, { klucz: ++this.licznik, wartosci: wartosciNowejPozycji() }]);
  }

  protected usunPozycje(klucz: number): void {
    this.pozycje.update((p) => p.filter((x) => x.klucz !== klucz));
    this.bledyPozycji.set({});
  }

  protected async przeladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    this.blad.set(null);
    try {
      if (id) {
        const odp = await firstValueFrom(this.http.get<OdpowiedzZAkcjami<Faktura>>(`${URL}/${id}`));
        this.akcje.set(odp._actions);
        this.meta.set(await this.metadane(id));
        this.ustaw(odp.data);
        this.korekty.set(
          odp.data.status === 'Szkic'
            ? []
            : await firstValueFrom(this.http.get<KorektaSkrot[]>(`${URL}/${id}/korekty`)),
        );
      } else {
        this.meta.set(await this.metadane(null));
        this.wartosciNaglowka.set(wartosciNowejFaktury(dzisiaj()));
        this.pozycje.set([{ klucz: ++this.licznik, wartosci: wartosciNowejPozycji() }]);
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async przeladujMetadane(): Promise<void> {
    try {
      this.meta.set(await this.metadane(this.faktura()?.id ?? null));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  /** Podgląd sum bez zapisu (serwer liczy wg reguł na dzień sprzedaży). */
  protected async przelicz(): Promise<void> {
    const dane = this.zbierz();
    if (dane) {
      await this.wykonaj(true, async () => {
        const id = this.faktura()?.id;
        this.podglad.set(
          await firstValueFrom(
            this.http.post<Faktura>(`${URL}/przelicz`, dane, { params: id ? { id } : {} }),
          ),
        );
      });
    }
  }

  protected async zapisz(): Promise<void> {
    const dane = this.zbierz();
    if (!dane) {
      return;
    }
    const aktualna = this.faktura();
    await this.wykonaj(true, async () => {
      if (aktualna) {
        await firstValueFrom(this.http.put(`${URL}/${aktualna.id}`, dane));
        await this.przeladuj();
        this.komunikat.set($localize`Szkic zapisany.`);
      } else {
        const nowa = await firstValueFrom(
          this.http.post<{ id: string }>(URL, dane, {
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
        await this.router.navigate(['/faktury', nowa.id]);
      }
    });
  }

  protected async wykonajAkcje(a: AkcjaZasobu): Promise<void> {
    const f = this.faktura();
    if (!f) {
      return;
    }
    if (a.id === 'wystaw') {
      if (
        await this.potwierdzenie.zapytaj(
          a.confirm ?? $localize`Wystawić fakturę (nadanie numeru, bez dalszej edycji)`,
        )
      ) {
        await this.wykonaj(false, async () => {
          await firstValueFrom(
            this.http.post(`${URL}/${f.id}/wystaw`, null, {
              headers: { 'Idempotency-Key': crypto.randomUUID() },
            }),
          );
          await this.przeladuj();
          this.komunikat.set($localize`Faktura wystawiona.`);
        });
      }
    } else if (a.id === 'koryguj') {
      await this.wykonaj(false, async () => {
        const nowa = await firstValueFrom(
          this.http.post<{ id: string }>(`${URL}/${f.id}/korekty`, null, {
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
        await this.router.navigate(['/faktury', nowa.id]);
      });
    } else if (a.id === 'usun') {
      if (await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć szkic faktury`)) {
        await this.wykonaj(false, async () => {
          await firstValueFrom(this.http.delete(`${URL}/${f.id}`));
          await this.router.navigate(['/faktury']);
        });
      }
    }
  }

  private metadane(id: string | null): Promise<MetadaneFormularzaFaktury> {
    return firstValueFrom(
      this.http.get<MetadaneFormularzaFaktury>(`${URL}/metadane-formularza`, {
        params: id ? { id } : {},
      }),
    );
  }

  private zbierz(): Record<string, unknown> | null {
    const naglowek = this.naglowek()?.zbierz() ?? null;
    const pozycje = this.formularzePozycji().map((f) => f.zbierz());
    if (naglowek === null || pozycje.some((p) => p === null)) {
      this.komunikat.set($localize`Popraw zaznaczone pola.`);
      return null;
    }
    return daneFaktury(naglowek, pozycje as Record<string, unknown>[]);
  }

  private polaWgStanu(pola: MetadanePola[]): MetadanePola[] {
    return this.edytowalna() ? pola : tylkoDoOdczytu(pola);
  }

  private ustaw(f: Faktura): void {
    this.faktura.set(f);
    this.podglad.set(f);
    this.wartosciNaglowka.set(wartosciFaktury(f));
    this.pozycje.set(f.pozycje.map((p) => ({ klucz: ++this.licznik, wartosci: { ...p } })));
    this.bladNaglowka.set(null);
    this.bledyPozycji.set({});
  }

  private async wykonaj(zapis: boolean, operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (err) {
      if (zapis) {
        const m = this.meta();
        const b = rozdzielBledy(
          err,
          (m?.pola ?? []).map((p) => p.name),
          (m?.polaPozycji ?? []).map((p) => p.name),
        );
        this.bladNaglowka.set(b.naglowek);
        this.bledyPozycji.set(b.pozycje);
        if (b.naglowek.bledyOgolne.length > 0 || Object.keys(b.naglowek.bledyPol).length === 0) {
          this.blad.set(b.naglowek);
        }
      } else {
        this.blad.set(mapujProblem(err, []));
      }
    } finally {
      this.trwa.set(false);
    }
  }
}
