import { Location } from '@angular/common';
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
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import type { PozycjaWEdycji, StronaFaktury } from '../faktury/faktura-formularz';
import type { ZakupZKsef } from '../ksef/ksef-model';
import { WczytajZKsef } from '../ksef/wczytaj-z-ksef';
import { AKCJE_ZALACZNIKOW, ZalacznikiPanel } from '../kontrahenci/zalaczniki-panel';
import { RozliczenieDokumentu } from '../rozrachunki/rozliczenie-dokumentu';
import { rozdzielBledy, tylkoDoOdczytu } from '../kpir/spis-formularz';
import {
  AKCJE_EKRANU_ZAKUPU,
  DokumentZakupu,
  MetadaneFormularzaZakupu,
  TYP_KOREKTY,
  daneZakupu,
  etykietaStatusuZakupu,
  komunikatOstrzezeniaZakupu,
  typZPlikuKsef,
  tytulZakupu,
  wartosciNowegoZakupu,
  wartosciZakupu,
  szablonZakupu,
} from './zakup-formularz';

const URL = '/api/v1/zakupy';
const dzisiaj = (): string => new Date().toISOString().slice(0, 10);

/**
 * Dokument zakupu (05c): nagłówek (`zakup.formularz`) i pozycje (`zakup.pozycja`) z metadanych, koszt i VAT do odliczenia liczone
 * na serwerze, ostrzeżenia o duplikatach oraz zatwierdzenie, anulowanie i usunięcie z `_actions`.
 */
@Component({
  selector: 'mkp-zakup',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    ActionBar,
    DostosujWidok,
    DynamicForm,
    DataPipe,
    KwotaPipe,
    ZalacznikiPanel,
    RozliczenieDokumentu,
    WczytajZKsef,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          {{ tytul() }} {{ dokument()?.numerObcy ?? '' }}
          @if (dokument(); as d) {
            <span class="status">{{ status(d.status) }}</span>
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
        @if (dokument()?.powodAnulowania; as p) {
          <p><ng-container i18n>Powód anulowania:</ng-container> {{ p }}</p>
        }
        @if (dokument()?.korekta; as k) {
          <p>
            <ng-container i18n>Koryguje dokument:</ng-container>
            @if (k.korygowanyId) {
              <a [routerLink]="['/zakupy', k.korygowanyId]">{{ k.korygowanyNumer }}</a>
            } @else {
              {{ k.korygowanyNumer }}
            }
          </p>
        }
        @if (korekty().length > 0) {
          <h2 i18n>Korekty</h2>
          <ul>
            @for (k of korekty(); track k.id) {
              <li>
                <a [routerLink]="['/zakupy', k.id]">{{ k.numerObcy }}</a>
                — {{ k.dataWystawienia | data }}, {{ k.bruttoRazem | kwota: dokument()?.waluta }},
                {{ status(k.status) }}
              </li>
            }
          </ul>
        }
        @if (!dokument() && edytowalny() && zPliku()) {
          <mkp-wczytaj-z-ksef (wczytano)="wypelnijZKsef($event)" />
        }
        @if (dostawcaBezKontrahenta(); as s) {
          <p><ng-container i18n>Dostawca:</ng-container> {{ s.nazwa }} {{ s.nip ?? '' }}</p>
        }
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="zakup.formularz" (zapisano)="przeladujMetadane()" />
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
          @if (korekta()) {
            <p class="ostrzezenie" i18n>
              Wpisz różnice: kwoty ze znakiem minus zmniejszają koszt i VAT, dodatnie zwiększają.
            </p>
          }
          <div class="pasek">
            <mkp-dostosuj-widok zasob="zakup.pozycja" (zapisano)="przeladujMetadane()" />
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
                @if (edytowalny()) {
                  <button mat-button type="button" (click)="usunPozycje(p.klucz)" i18n>
                    Usuń pozycję
                  </button>
                }
              </mkp-dynamic-form>
            </section>
          } @empty {
            <p i18n>Dokument nie ma pozycji.</p>
          }
          @if (edytowalny()) {
            <button mat-stroked-button type="button" (click)="dodajPozycje()" i18n>
              Dodaj pozycję
            </button>
          }

          @if (podglad(); as d) {
            <dl class="sumy" aria-label="Podsumowanie" i18n-aria-label>
              <dt i18n>Netto</dt>
              <dd>{{ d.nettoRazem | kwota: d.waluta }}</dd>
              <dt i18n>VAT</dt>
              <dd>{{ d.vatRazem | kwota: d.waluta }}</dd>
              <dt i18n>Brutto</dt>
              <dd>{{ d.bruttoRazem | kwota: d.waluta }}</dd>
              @if (d.kurs; as k) {
                <dt i18n>Kurs</dt>
                <dd>{{ k.kurs }} {{ k.numerTabeli ?? '' }}</dd>
              }
              @if (d.rodzajZagraniczny) {
                <dt i18n>VAT należny (rozlicza nabywca)</dt>
                <dd>{{ d.vatNalezny ?? '—' }} PLN</dd>
                <dt i18n>Dzień powstania obowiązku VAT</dt>
                <dd>{{ d.dzienObowiazkuVat ?? '—' }}</dd>
                @if (d.kursVat; as k) {
                  <dt i18n>Kurs do VAT</dt>
                  <dd>{{ k.kurs }} {{ k.numerTabeli ?? '' }}</dd>
                }
              }
              <dt i18n>VAT do odliczenia</dt>
              <dd>{{ d.vatOdliczony ?? '—' }} PLN</dd>
              <dt i18n>Koszt podatkowy</dt>
              <dd>{{ d.kosztRazem ?? '—' }} PLN</dd>
              @if (korekta() && d.dataKosztu) {
                <dt i18n>Dzień ujęcia w kosztach</dt>
                <dd>{{ d.dataKosztu }}</dd>
              }
            </dl>
            @for (o of d.ostrzezenia; track o) {
              <p class="ostrzezenie" role="note">{{ ostrzezenie(o) }}</p>
            }
            @if (d.duplikaty.length > 0) {
              <h2 i18n>Podobne dokumenty</h2>
              <ul>
                @for (x of d.duplikaty; track x.id) {
                  <li>
                    <a [routerLink]="['/zakupy', x.id]">{{ x.numerObcy }}</a>
                    — {{ x.dataWystawienia | data }}, {{ x.bruttoRazem | kwota: d.waluta }},
                    {{ status(x.status) }}
                    @if (x.twardy) {
                      <strong class="blad" i18n>ten sam dokument</strong>
                    } @else {
                      <span i18n>możliwy duplikat</span>
                    }
                  </li>
                }
              </ul>
            }
          }

          @if (dokument(); as d) {
            @if (d.status !== 'Szkic') {
              <mkp-rozliczenie-dokumentu [dokumentId]="d.id" />
            }
          }
          @if (anulowanie()) {
            <section class="pozycja" aria-label="Anulowanie dokumentu" i18n-aria-label>
              <label>
                <ng-container i18n>Powód anulowania</ng-container>
                <input
                  type="text"
                  maxlength="500"
                  [value]="powod()"
                  (input)="powod.set($any($event.target).value)"
                />
              </label>
              <button
                mat-flat-button
                type="button"
                [disabled]="trwa() || powod().trim() === ''"
                (click)="anuluj()"
                i18n
              >
                Potwierdź anulowanie
              </button>
              <button mat-button type="button" (click)="anulowanie.set(false)" i18n>Wróć</button>
            </section>
          }

          <div class="pasek">
            @if (edytowalny()) {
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
                <span class="ostrzezenie" [id]="'powod-' + a.id">{{ a.disabledReason }}</span>
              }
            }
            @if (akcjeDodatkowe().length > 0) {
              <mkp-action-bar
                [akcje]="akcjeDodatkowe()"
                (wykonano)="przeladuj()"
                (blad)="blad.set($event)"
              />
            }
            <a mat-button routerLink="/zakupy" i18n>Wróć do listy</a>
          </div>
        }
        @if (dokument(); as d) {
          <mkp-zalaczniki-panel
            wlascicielTyp="dokument-zakupu"
            [wlascicielId]="d.id"
            [akcje]="akcje()"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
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
      display: grid;
      grid-template-columns: max-content max-content;
      gap: 4px 16px;
    }
    .sumy dd {
      margin: 0;
      text-align: right;
    }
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
export class ZakupEkran {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  private readonly naglowek = viewChild<DynamicForm>('naglowek');
  private readonly formularzePozycji = viewChildren<DynamicForm>('pozycja');

  protected readonly meta = signal<MetadaneFormularzaZakupu | null>(null);
  protected readonly dokument = signal<DokumentZakupu | null>(null);
  protected readonly podglad = signal<DokumentZakupu | null>(null);
  protected readonly typ = signal<string | null>(null);
  /** Dostawca z wczytanego pliku, którego nie ma w kartotece. */
  private readonly dostawcaZPliku = signal<StronaFaktury | null>(null);
  protected readonly zPliku = computed(() => typZPlikuKsef(this.typ()));
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wartosciNaglowka = signal<Record<string, unknown>>({});
  protected readonly pozycje = signal<PozycjaWEdycji[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladNaglowka = signal<BladZSerwera | null>(null);
  protected readonly bledyPozycji = signal<Record<number, BladZSerwera>>({});
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly anulowanie = signal(false);
  protected readonly powod = signal('');
  private licznik = 0;

  protected readonly tytul = computed(() =>
    tytulZakupu(this.dokument()?.typDokumentu ?? this.typ()),
  );
  protected readonly korekta = computed(
    () => (this.dokument()?.typDokumentu ?? this.typ()) === TYP_KOREKTY,
  );
  protected readonly korekty = computed(() => this.dokument()?.korekty ?? []);
  protected readonly dostawcaBezKontrahenta = computed(() => {
    const d = this.dokument();
    return d ? (d.kontrahentId ? null : d.dostawca) : this.dostawcaZPliku();
  });
  /** Nowy dokument — edytowalny, gdy pozwalają metadane; istniejący — gdy serwer oferuje aktywną akcję `edytuj`. */
  protected readonly edytowalny = computed(() =>
    this.dokument()
      ? this.akcje().some((a) => a.id === 'edytuj' && a.enabled)
      : (this.meta()?.pola.some((p) => p.editable) ?? false),
  );
  protected readonly polaNaglowka = computed(() => {
    // Dostawca spoza kartoteki (np. z importu) już jest na dokumencie — wybór kontrahenta nie może być wtedy wymagany.
    const pola = this.wgStanu(this.meta()?.pola ?? []);
    return this.dostawcaBezKontrahenta()
      ? pola.map((p) => (p.name === 'kontrahentId' ? { ...p, required: false } : p))
      : pola;
  });
  protected readonly polaPozycji = computed(() => this.wgStanu(this.meta()?.polaPozycji ?? []));
  protected readonly akcjeEkranu = computed(() =>
    this.akcje().filter((a) => AKCJE_EKRANU_ZAKUPU.has(a.id) && a.id !== 'edytuj'),
  );
  protected readonly akcjeDodatkowe = computed(() =>
    this.akcje().filter((a) => !AKCJE_EKRANU_ZAKUPU.has(a.id) && !AKCJE_ZALACZNIKOW.has(a.id)),
  );

  constructor() {
    // Przejście do podobnego dokumentu nie tworzy komponentu od nowa — reagujemy na zmianę parametru trasy.
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe(() => {
      this.komunikat.set(null);
      void this.przeladuj();
    });
  }

  protected status(s: string): string {
    return etykietaStatusuZakupu(s);
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezeniaZakupu(kod);
  }

  protected etykietaPozycji(i: number): string {
    const nr = i + 1;
    return $localize`Pozycja ${nr}`;
  }

  protected dodajPozycje(): void {
    this.pozycje.update((p) => [...p, { klucz: ++this.licznik, wartosci: {} }]);
  }

  protected usunPozycje(klucz: number): void {
    this.pozycje.update((p) => p.filter((x) => x.klucz !== klucz));
    this.bledyPozycji.set({});
  }

  protected async przeladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    this.blad.set(null);
    this.anulowanie.set(false);
    this.powod.set('');
    this.dostawcaZPliku.set(null);
    this.typ.set(id ? null : this.route.snapshot.queryParamMap.get('typ'));
    try {
      if (id) {
        const odp = await firstValueFrom(
          this.http.get<OdpowiedzZAkcjami<DokumentZakupu>>(`${URL}/${id}`),
        );
        this.akcje.set(odp._actions);
        this.meta.set(await this.metadane(id));
        this.ustaw(odp.data);
      } else {
        this.dokument.set(null);
        this.podglad.set(null);
        this.akcje.set([]);
        this.meta.set(await this.metadane(null));
        const szablon = szablonZakupu(this.location.getState());
        this.wartosciNaglowka.set({
          ...wartosciNowegoZakupu(dzisiaj(), this.route.snapshot.queryParamMap.get('koryguje')),
          ...szablon?.naglowek,
        });
        this.pozycje.set(
          (szablon?.pozycje ?? [{}]).map((p) => ({ klucz: ++this.licznik, wartosci: { ...p } })),
        );
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async przeladujMetadane(): Promise<void> {
    try {
      this.meta.set(await this.metadane(this.dokument()?.id ?? null));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  /** Dane z pliku KSeF zastępują treść nowego dokumentu; korekta zmienia też jego typ, a z nim pola formularza. */
  protected async wypelnijZKsef(w: ZakupZKsef): Promise<void> {
    if (w.typ !== (this.typ() ?? 'FZ')) {
      this.typ.set(w.typ);
      await this.przeladujMetadane();
    }
    const { pozycje, dostawca, ...naglowek } = w.dane;
    this.dostawcaZPliku.set(
      naglowek['kontrahentId'] ? null : ((dostawca as StronaFaktury | null) ?? null),
    );
    this.podglad.set(null);
    this.bladNaglowka.set(null);
    this.bledyPozycji.set({});
    this.wartosciNaglowka.set({ dataWplywu: dzisiaj(), ...naglowek });
    this.pozycje.set((pozycje ?? []).map((p) => ({ klucz: ++this.licznik, wartosci: { ...p } })));
  }

  protected async przelicz(): Promise<void> {
    const dane = this.zbierz();
    if (!dane) {
      return;
    }
    await this.wykonaj(true, async () => {
      const id = this.dokument()?.id;
      const typ = this.typ();
      this.podglad.set(
        await firstValueFrom(
          this.http.post<DokumentZakupu>(`${URL}/przelicz`, dane, {
            params: id ? { id } : typ ? { typ } : {},
          }),
        ),
      );
    });
  }

  protected async zapisz(): Promise<void> {
    const dane = this.zbierz();
    if (!dane) {
      return;
    }
    const aktualny = this.dokument();
    await this.wykonaj(true, async () => {
      if (aktualny) {
        await firstValueFrom(this.http.put(`${URL}/${aktualny.id}`, dane));
        await this.przeladuj();
        this.komunikat.set($localize`Szkic zapisany.`);
      } else {
        const typ = this.typ();
        const nowy = await firstValueFrom(
          this.http.post<{ id: string }>(URL, dane, {
            params: typ ? { typ } : {},
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
        await this.router.navigate(['/zakupy', nowy.id]);
      }
    });
  }

  protected async wykonajAkcje(a: AkcjaZasobu): Promise<void> {
    const d = this.dokument();
    if (!d) {
      return;
    }
    switch (a.id) {
      case 'zatwierdz':
        if (
          await this.potwierdzenie.zapytaj(
            a.confirm ?? $localize`Zatwierdzić dokument (księgowanie w KPiR, bez dalszej edycji)`,
          )
        ) {
          await this.wyslij(`${URL}/${d.id}/zatwierdz`, null, $localize`Dokument zatwierdzony.`);
        }
        break;
      case 'nie_duplikat':
        await this.wyslij(
          `${URL}/${d.id}/nie-duplikat`,
          null,
          $localize`Potwierdzono, że to nie duplikat.`,
        );
        break;
      case 'koryguj':
        await this.router.navigate(['/zakupy/nowy'], {
          queryParams: { typ: TYP_KOREKTY, koryguje: d.id },
        });
        break;
      case 'anuluj':
        this.anulowanie.set(true);
        break;
      case 'usun':
        if (await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć szkic dokumentu`)) {
          await this.wykonaj(false, async () => {
            await firstValueFrom(this.http.delete(`${URL}/${d.id}`));
            await this.router.navigate(['/zakupy']);
          });
        }
        break;
    }
  }

  protected async anuluj(): Promise<void> {
    const d = this.dokument();
    if (d) {
      await this.wyslij(
        `${URL}/${d.id}/anuluj`,
        { powod: this.powod().trim() },
        $localize`Dokument anulowany.`,
      );
    }
  }

  private wyslij(url: string, body: unknown, komunikat: string): Promise<void> {
    return this.wykonaj(false, async () => {
      await firstValueFrom(
        this.http.post(url, body, { headers: { 'Idempotency-Key': crypto.randomUUID() } }),
      );
      await this.przeladuj();
      this.komunikat.set(komunikat);
    });
  }

  private metadane(id: string | null): Promise<MetadaneFormularzaZakupu> {
    const typ = this.typ();
    return firstValueFrom(
      this.http.get<MetadaneFormularzaZakupu>(`${URL}/metadane-formularza`, {
        params: id ? { id } : typ ? { typ } : {},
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
    return daneZakupu(
      naglowek,
      pozycje as Record<string, unknown>[],
      this.dokument()?.dostawca ?? this.dostawcaZPliku(),
    );
  }

  private wgStanu(pola: MetadanePola[]): MetadanePola[] {
    return this.edytowalny() ? pola : tylkoDoOdczytu(pola);
  }

  private ustaw(d: DokumentZakupu): void {
    this.dokument.set(d);
    this.podglad.set(d);
    this.wartosciNaglowka.set(wartosciZakupu(d));
    this.pozycje.set(d.pozycje.map((p) => ({ klucz: ++this.licznik, wartosci: { ...p } })));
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
