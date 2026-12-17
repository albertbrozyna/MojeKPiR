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
  EwidencjeService,
  FakturaKasowa,
  MetadaneFakturKasowych,
} from '../../core/kpir/ewidencje.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { PozycjaWEdycji, rozdzielBledy, tylkoDoOdczytu } from './spis-formularz';

const AKCJE_EKRANU: ReadonlySet<string> = new Set(['edytuj', 'usun']);

/**
 * Faktura w ewidencji faktur kasowych (art. 24a ust. 1da): dane faktury (`kpir.faktura_kasowa.formularz`) i powtarzalne
 * uregulowania (`kpir.faktura_kasowa.uregulowanie`, art. 14c ust. 3); data powstania przychodu liczona przez serwer z reguły.
 */
@Component({
  selector: 'mkp-kpir-faktura-kasowa',
  imports: [RouterLink, MatButtonModule, MatCardModule, ActionBar, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktura kasowa</h1></mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok
              zasob="kpir.faktura_kasowa.formularz"
              (zapisano)="przeladujMetadane()"
            />
          </div>
          <mkp-dynamic-form
            #naglowek
            [pola]="polaFaktury()"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="faktura()"
            [bledySerwera]="bladNaglowka()"
            [tylkoPola]="true"
          />
          <h2 i18n>Uregulowania</h2>
          <div class="pasek">
            <mkp-dostosuj-widok
              zasob="kpir.faktura_kasowa.uregulowanie"
              (zapisano)="przeladujMetadane()"
            />
          </div>
          @for (u of uregulowania(); track u.klucz; let i = $index) {
            <section class="pozycja" [attr.aria-label]="etykieta(i)">
              <h3>{{ etykieta(i) }}</h3>
              <mkp-dynamic-form
                #uregulowanie
                [pola]="polaUregulowania()"
                [uklad]="m.ukladUregulowania?.uklad ?? null"
                [wartosci]="u.wartosci"
                [bledySerwera]="bledyPozycji()[i] ?? null"
                [tylkoPola]="true"
              >
                @if (edytowalna()) {
                  <button mat-button type="button" (click)="usunUregulowanie(u.klucz)" i18n>
                    Usuń uregulowanie
                  </button>
                }
              </mkp-dynamic-form>
              @if (faktura()?.uregulowania?.[i]?.dataPrzychodu; as dp) {
                <p><ng-container i18n>Data powstania przychodu:</ng-container> {{ dp }}</p>
              }
            </section>
          }
          @if (edytowalna()) {
            <button mat-stroked-button type="button" (click)="dodajUregulowanie()" i18n>
              Dodaj uregulowanie
            </button>
          }
          @if (faktura(); as f) {
            <p>
              <ng-container i18n>Uregulowano:</ng-container> {{ f.uregulowano }} ·
              <ng-container i18n>pozostało:</ng-container> {{ f.pozostalo }}
              @if (f.terminPrzychodu) {
                · <ng-container i18n>przychód najpóźniej:</ng-container> {{ f.terminPrzychodu }}
              }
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
                (click)="usun(a)"
              >
                {{ a.label }}
              </button>
            }
            @if (akcjeDodatkowe().length > 0) {
              <mkp-action-bar
                [akcje]="akcjeDodatkowe()"
                (wykonano)="przeladuj()"
                (blad)="blad.set($event)"
              />
            }
            <a mat-button routerLink="/kpir/faktury-kasowe" i18n>Wróć do listy</a>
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
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KpirFakturaKasowa implements OnInit {
  private readonly api = inject(EwidencjeService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  private readonly naglowek = viewChild<DynamicForm>('naglowek');
  private readonly formularze = viewChildren<DynamicForm>('uregulowanie');

  protected readonly meta = signal<MetadaneFakturKasowych | null>(null);
  protected readonly faktura = signal<FakturaKasowa | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly uregulowania = signal<PozycjaWEdycji[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladNaglowka = signal<BladZSerwera | null>(null);
  protected readonly bledyPozycji = signal<Record<number, BladZSerwera>>({});
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  private licznik = 0;

  protected readonly edytowalna = computed(() =>
    this.faktura()
      ? this.akcje().some((a) => a.id === 'edytuj' && a.enabled)
      : (this.meta()?.pola.some((p) => p.editable) ?? false),
  );
  protected readonly polaFaktury = computed(() => this.wgStanu(this.meta()?.pola ?? []));
  protected readonly polaUregulowania = computed(() =>
    this.wgStanu(this.meta()?.polaUregulowania ?? []),
  );
  protected readonly akcjeEkranu = computed(() => this.akcje().filter((a) => a.id === 'usun'));
  protected readonly akcjeDodatkowe = computed(() =>
    this.akcje().filter((a) => !AKCJE_EKRANU.has(a.id)),
  );

  async ngOnInit(): Promise<void> {
    await this.przeladuj();
  }

  protected etykieta(i: number): string {
    const nr = i + 1;
    return $localize`Uregulowanie ${nr}`;
  }

  protected dodajUregulowanie(): void {
    this.uregulowania.update((u) => [...u, { klucz: ++this.licznik, wartosci: {} }]);
  }

  protected usunUregulowanie(klucz: number): void {
    this.uregulowania.update((u) => u.filter((x) => x.klucz !== klucz));
    this.bledyPozycji.set({});
  }

  protected async przeladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    this.blad.set(null);
    try {
      this.meta.set(await this.api.metadaneFaktur());
      if (id) {
        const odp = await this.api.fakturaZAkcjami(id);
        this.akcje.set(odp._actions);
        this.ustaw(odp.data);
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async przeladujMetadane(): Promise<void> {
    try {
      this.meta.set(await this.api.metadaneFaktur());
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapisz(): Promise<void> {
    const naglowek = this.naglowek()?.zbierz() ?? null;
    const uregulowania = this.formularze().map((f) => f.zbierz());
    if (naglowek === null || uregulowania.some((u) => u === null)) {
      this.komunikat.set($localize`Popraw zaznaczone pola.`);
      return;
    }
    const dane = { ...naglowek, uregulowania };
    const aktualna = this.faktura();
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      if (aktualna) {
        this.ustaw(await this.api.zmienFakture(aktualna.id, dane));
        this.komunikat.set($localize`Faktura zapisana.`);
      } else {
        const nowa = await this.api.utworzFakture(dane);
        await this.router.navigate(['/kpir/faktury-kasowe', nowa.id]);
      }
    } catch (err) {
      const m = this.meta();
      const b = rozdzielBledy(
        err,
        (m?.pola ?? []).map((p) => p.name),
        (m?.polaUregulowania ?? []).map((p) => p.name),
      );
      this.bladNaglowka.set(b.naglowek);
      this.bledyPozycji.set(b.pozycje);
      this.blad.set(b.naglowek);
    } finally {
      this.trwa.set(false);
    }
  }

  protected async usun(a: AkcjaZasobu): Promise<void> {
    const f = this.faktura();
    if (!f || !(await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć fakturę`))) {
      return;
    }
    try {
      await this.api.usunFakture(f.id);
      await this.router.navigate(['/kpir/faktury-kasowe']);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  private wgStanu(pola: MetadanePola[]): MetadanePola[] {
    return this.edytowalna() ? pola : tylkoDoOdczytu(pola);
  }

  private ustaw(f: FakturaKasowa): void {
    this.faktura.set(f);
    this.uregulowania.set(
      f.uregulowania.map((u) => ({
        klucz: ++this.licznik,
        wartosci: { ...u } as Record<string, unknown>,
      })),
    );
    this.bladNaglowka.set(null);
    this.bledyPozycji.set({});
  }
}
