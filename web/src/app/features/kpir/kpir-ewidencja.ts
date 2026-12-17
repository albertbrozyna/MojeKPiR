import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
  viewChild,
  viewChildren,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import {
  Ewidencja,
  EwidencjeService,
  MetadaneFormularzaEwidencji,
} from '../../core/kpir/ewidencje.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { PozycjaWEdycji, rozdzielBledy, tylkoDoOdczytu } from './spis-formularz';

/** Akcje obsługiwane przez sam ekran ewidencji; pozostałe `_actions` (np. własne webhooki) renderuje pasek akcji. */
export const AKCJE_EKRANU_EWIDENCJI: ReadonlySet<string> = new Set([
  'edytuj',
  'usun',
  'wpisz-do-ksiegi',
]);

const koniecMiesiaca = (rok: number, miesiac: number): string =>
  new Date(Date.UTC(rok, miesiac, 0)).toISOString().slice(0, 10);

/**
 * Ewidencja sprzedaży miesiąca (zestawienie § 17 albo raporty fiskalne § 12; ADR-070) z metadanych
 * (`kpir/ewidencje/metadane-formularza`): nagłówek (`kpir.ewidencja.formularz`) i powtarzalne pozycje (`kpir.ewidencja.pozycja`)
 * — rodzaje pozycji i warunki pól (numer, korygowany raport, przyczyna) pochodzą z danych reguł na serwerze.
 */
@Component({
  selector: 'mkp-kpir-ewidencja',
  imports: [RouterLink, MatButtonModule, MatCardModule, ActionBar, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Ewidencja sprzedaży</h1>
        @if (ewidencja(); as e) {
          <span class="status">{{ e.rok }}-{{ e.miesiac }} · {{ status(e) }}</span>
        }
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
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="kpir.ewidencja.formularz" (zapisano)="przeladujMetadane()" />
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
            <mkp-dostosuj-widok zasob="kpir.ewidencja.pozycja" (zapisano)="przeladujMetadane()" />
          </div>
          @for (p of pozycje(); track p.klucz; let i = $index) {
            <section class="pozycja" [attr.aria-label]="etykietaPozycji(i)">
              <h3>{{ etykietaPozycji(i) }}</h3>
              <mkp-dynamic-form
                #pozycja
                [pola]="polaPozycji()"
                [uklad]="m.ukladPozycji?.uklad ?? null"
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
            <p i18n>Ewidencja nie ma pozycji.</p>
          }
          @if (edytowalna()) {
            <button mat-stroked-button type="button" (click)="dodajPozycje()" i18n>
              Dodaj pozycję
            </button>
          }
          @if (ewidencja(); as e) {
            <p>
              <ng-container i18n>Suma do księgi:</ng-container> <strong>{{ e.suma }}</strong>
            </p>
          }

          <div class="przyciski">
            @if (edytowalna()) {
              <button mat-flat-button type="button" [disabled]="trwa()" (click)="zapisz()" i18n>
                Zapisz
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
            @if (ewidencja()?.wpisyKpir?.length) {
              <a mat-button routerLink="/kpir/bufor" i18n>Zapisy w buforze księgi</a>
            }
            <a mat-button routerLink="/kpir/ewidencje" i18n>Wróć do listy</a>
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
    .powod {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .status {
      margin-left: 12px;
    }
  `,
})
export class KpirEwidencja implements OnInit {
  private readonly api = inject(EwidencjeService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  private readonly naglowek = viewChild<DynamicForm>('naglowek');
  private readonly formularzePozycji = viewChildren<DynamicForm>('pozycja');

  protected readonly meta = signal<MetadaneFormularzaEwidencji | null>(null);
  protected readonly ewidencja = signal<Ewidencja | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wartosciNaglowka = signal<Record<string, unknown>>({});
  protected readonly pozycje = signal<PozycjaWEdycji[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladNaglowka = signal<BladZSerwera | null>(null);
  protected readonly bledyPozycji = signal<Record<number, BladZSerwera>>({});
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  private licznik = 0;

  protected readonly edytowalna = computed(() =>
    this.ewidencja()
      ? this.akcje().some((a) => a.id === 'edytuj' && a.enabled)
      : (this.meta()?.pola.some((p) => p.editable) ?? false),
  );
  /** Rodzaj, rok i miesiąc istniejącej ewidencji są stałe (serwer odrzuca ich zmianę). */
  protected readonly polaNaglowka = computed(() => {
    const pola = this.polaWgStanu(this.meta()?.pola ?? []);
    return this.ewidencja()
      ? pola.map((p) => (p.name === 'uwagi' ? p : { ...p, editable: false }))
      : pola;
  });
  protected readonly polaPozycji = computed(() => this.polaWgStanu(this.meta()?.polaPozycji ?? []));
  protected readonly akcjeEkranu = computed(() =>
    this.akcje().filter((a) => AKCJE_EKRANU_EWIDENCJI.has(a.id) && a.id !== 'edytuj'),
  );
  protected readonly akcjeDodatkowe = computed(() =>
    this.akcje().filter((a) => !AKCJE_EKRANU_EWIDENCJI.has(a.id)),
  );

  async ngOnInit(): Promise<void> {
    await this.przeladuj();
  }

  protected status(e: Ewidencja): string {
    return e.status === 'Wpisana' ? $localize`Wpisana do księgi` : $localize`Otwarta`;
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
    try {
      if (id) {
        const odp = await this.api.ewidencjaZAkcjami(id);
        this.akcje.set(odp._actions);
        this.meta.set(
          await this.api.metadaneEwidencji(koniecMiesiaca(odp.data.rok, odp.data.miesiac)),
        );
        this.ustaw(odp.data);
      } else {
        const teraz = new Date();
        this.meta.set(await this.api.metadaneEwidencji(null));
        this.wartosciNaglowka.set({
          rodzaj: 'ZestawienieSprzedazy',
          rok: teraz.getFullYear(),
          miesiac: teraz.getMonth() + 1,
        });
        this.pozycje.set([]);
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async przeladujMetadane(): Promise<void> {
    const e = this.ewidencja();
    try {
      this.meta.set(await this.api.metadaneEwidencji(e ? koniecMiesiaca(e.rok, e.miesiac) : null));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapisz(): Promise<void> {
    const naglowek = this.naglowek()?.zbierz() ?? null;
    const pozycje = this.formularzePozycji().map((f) => f.zbierz());
    if (naglowek === null || pozycje.some((p) => p === null)) {
      this.komunikat.set($localize`Popraw zaznaczone pola.`);
      return;
    }
    const aktualna = this.ewidencja();
    const dane = {
      ...naglowek,
      ...(aktualna
        ? { rodzaj: aktualna.rodzaj, rok: aktualna.rok, miesiac: aktualna.miesiac }
        : {}),
      pozycje,
    };
    await this.wykonaj(true, async () => {
      if (aktualna) {
        await this.api.zmienEwidencje(aktualna.id, dane);
        await this.przeladuj();
        this.komunikat.set($localize`Ewidencja zapisana.`);
      } else {
        const nowa = await this.api.utworzEwidencje(dane);
        await this.router.navigate(['/kpir/ewidencje', nowa.id]);
      }
    });
  }

  protected async wykonajAkcje(a: AkcjaZasobu): Promise<void> {
    const e = this.ewidencja();
    if (!e) {
      return;
    }
    if (a.id === 'usun') {
      if (await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć ewidencję`)) {
        await this.wykonaj(false, async () => {
          await this.api.usunEwidencje(e.id);
          await this.router.navigate(['/kpir/ewidencje']);
        });
      }
      return;
    }
    if (
      a.id === 'wpisz-do-ksiegi' &&
      (await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Wpisać ewidencję do księgi (bufor)`))
    ) {
      await this.wykonaj(false, async () => {
        await this.api.wpiszDoKsiegi(e.id);
        await this.przeladuj();
        this.komunikat.set($localize`Ewidencja wpisana do bufora księgi.`);
      });
    }
  }

  private polaWgStanu(pola: MetadanePola[]): MetadanePola[] {
    return this.edytowalna() ? pola : tylkoDoOdczytu(pola);
  }

  private ustaw(e: Ewidencja): void {
    this.ewidencja.set(e);
    this.wartosciNaglowka.set({ rodzaj: e.rodzaj, rok: e.rok, miesiac: e.miesiac, uwagi: e.uwagi });
    this.pozycje.set(
      e.pozycje.map((p) => ({
        klucz: ++this.licznik,
        wartosci: { ...p } as Record<string, unknown>,
      })),
    );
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
        if (b.naglowek.bledyOgolne.length || Object.keys(b.naglowek.bledyPol).length === 0) {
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
