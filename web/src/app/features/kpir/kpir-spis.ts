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
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MetadaneFormularzaSpisu, Spis, SpisyService } from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  AKCJE_EKRANU_SPISU,
  PozycjaWEdycji,
  daneSpisu,
  etykietaStatusuSpisu,
  rozdzielBledy,
  tylkoDoOdczytu,
  wartosciNowegoSpisu,
  wartosciNowejPozycji,
  wartosciSpisu,
} from './spis-formularz';

const dzisiaj = (): string => new Date().toISOString().slice(0, 10);

/**
 * Formularz spisu z natury budowany z metadanych (`kpir/spisy/metadane-formularza`): nagłówek (zasób układu `kpir.spis.formularz`)
 * i powtarzalne pozycje (`kpir.spis.pozycja`) — słowniki przyczyn i metod wyceny oraz warunki pól pochodzą z serwera.
 * Przyciski operacji (zatwierdzenie, otwarcie, wpis do księgi, usunięcie) wynikają z `_actions` spisu.
 */
@Component({
  selector: 'mkp-kpir-spis',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    ActionBar,
    DostosujWidok,
    DynamicForm,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Spis z natury</h1>
        @if (spis(); as s) {
          <span class="status">{{ status(s) }}</span>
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
            <mkp-dostosuj-widok zasob="kpir.spis.formularz" (zapisano)="przeladujMetadane()" />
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
            <mkp-dostosuj-widok zasob="kpir.spis.pozycja" (zapisano)="przeladujMetadane()" />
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
                @if (edytowalny()) {
                  <button mat-button type="button" (click)="usunPozycje(p.klucz)" i18n>
                    Usuń pozycję
                  </button>
                }
              </mkp-dynamic-form>
            </section>
          } @empty {
            <p i18n>Spis nie ma pozycji.</p>
          }
          @if (edytowalny()) {
            <button mat-stroked-button type="button" (click)="dodajPozycje()" i18n>
              Dodaj pozycję
            </button>
          }

          @if (spis(); as s) {
            @if (s.ostrzezenieDaty) {
              <p role="status">{{ s.ostrzezenieDaty }}</p>
            }
            <p>
              <ng-container i18n>Wartość pozycji:</ng-container> {{ s.wartoscPozycji }},
              <ng-container i18n>wartość spisu:</ng-container> <strong>{{ s.wartoscSpisu }}</strong>
            </p>
            <p>{{ s.klauzula }}</p>
            @if (s.dataZakonczenia) {
              <p>
                <ng-container i18n>Zakończono:</ng-container> {{ s.dataZakonczenia }},
                <ng-container i18n>wyceniono:</ng-container> {{ s.dataWyceny }}
              </p>
            }
          }

          <div class="przyciski">
            @if (edytowalny()) {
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
            @if (spis()?.wpisKpirId; as wpis) {
              <a mat-button [routerLink]="['/kpir/zapis', wpis]" i18n>Zapis w księdze</a>
            }
            <a mat-button routerLink="/kpir/spisy" i18n>Wróć do listy</a>
          </div>

          @if (pokazZatwierdzenie()) {
            <form class="siatka" (ngSubmit)="zatwierdz()">
              <mat-form-field appearance="outline">
                <mat-label i18n>Data zakończenia spisu</mat-label>
                <input matInput type="date" name="dz" [(ngModel)]="dataZakonczenia" required />
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label i18n>Data wyceny</mat-label>
                <input matInput type="date" name="dw" [(ngModel)]="dataWyceny" required />
              </mat-form-field>
              <button
                mat-flat-button
                type="submit"
                [disabled]="trwa() || !dataZakonczenia || !dataWyceny"
                i18n
              >
                Zatwierdź spis
              </button>
              <button mat-button type="button" (click)="pokazZatwierdzenie.set(false)" i18n>
                Anuluj
              </button>
            </form>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek,
    .przyciski,
    .siatka {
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
export class KpirSpis implements OnInit {
  private readonly api = inject(SpisyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  private readonly naglowek = viewChild<DynamicForm>('naglowek');
  private readonly formularzePozycji = viewChildren<DynamicForm>('pozycja');

  protected readonly meta = signal<MetadaneFormularzaSpisu | null>(null);
  protected readonly spis = signal<Spis | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wartosciNaglowka = signal<Record<string, unknown>>({});
  protected readonly pozycje = signal<PozycjaWEdycji[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladNaglowka = signal<BladZSerwera | null>(null);
  protected readonly bledyPozycji = signal<Record<number, BladZSerwera>>({});
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly pokazZatwierdzenie = signal(false);
  protected dataZakonczenia = dzisiaj();
  protected dataWyceny = dzisiaj();
  private licznik = 0;

  /** Nowy spis edytuje każdy z prawem zapisu (pola edytowalne w metadanych); istniejący — tylko gdy serwer oferuje akcję `edytuj`. */
  protected readonly edytowalny = computed(() =>
    this.spis()
      ? this.akcje().some((a) => a.id === 'edytuj' && a.enabled)
      : (this.meta()?.pola.some((p) => p.editable) ?? false),
  );
  protected readonly polaNaglowka = computed(() => this.polaWgStanu(this.meta()?.pola ?? []));
  protected readonly polaPozycji = computed(() => this.polaWgStanu(this.meta()?.polaPozycji ?? []));
  protected readonly akcjeEkranu = computed(() =>
    this.akcje().filter((a) => AKCJE_EKRANU_SPISU.has(a.id) && a.id !== 'edytuj'),
  );
  protected readonly akcjeDodatkowe = computed(() =>
    this.akcje().filter((a) => !AKCJE_EKRANU_SPISU.has(a.id)),
  );

  async ngOnInit(): Promise<void> {
    await this.przeladuj();
  }

  protected status(s: Spis): string {
    return etykietaStatusuSpisu(s.status);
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

  /** Ponowne pobranie spisu, akcji i metadanych (słowniki na dzień spisu). */
  protected async przeladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    this.blad.set(null);
    try {
      if (id) {
        const odp = await this.api.zAkcjami(id);
        this.akcje.set(odp._actions);
        this.meta.set(await this.api.metadaneFormularza(odp.data.dataSpisu));
        this.ustaw(odp.data);
      } else {
        const meta = await this.api.metadaneFormularza(dzisiaj());
        this.meta.set(meta);
        this.wartosciNaglowka.set(wartosciNowegoSpisu(dzisiaj(), meta.pola));
        this.pozycje.set([{ klucz: ++this.licznik, wartosci: wartosciNowejPozycji() }]);
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  /** Po zapisie układu: nowe metadane z układem; wartości w formularzach są odtwarzane z ostatnio zapisanego stanu. */
  protected async przeladujMetadane(): Promise<void> {
    try {
      this.meta.set(await this.api.metadaneFormularza(this.spis()?.dataSpisu ?? dzisiaj()));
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
    if (pozycje.length === 0) {
      this.komunikat.set($localize`Dodaj co najmniej jedną pozycję spisu.`);
      return;
    }
    const dane = daneSpisu(naglowek, pozycje as Record<string, unknown>[]);
    const aktualny = this.spis();
    await this.wykonaj(true, async () => {
      if (aktualny) {
        await this.api.zmien(aktualny.id, dane);
        await this.przeladuj();
        this.komunikat.set($localize`Spis zapisany.`);
      } else {
        const nowy = await this.api.utworz(dane);
        await this.router.navigate(['/kpir/spisy', nowy.id]);
      }
    });
  }

  /** Akcje ekranu: zatwierdzenie wymaga dat (okno), pozostałe — potwierdzenia; etykiety i dostępność z `_actions`. */
  protected async wykonajAkcje(a: AkcjaZasobu): Promise<void> {
    const s = this.spis();
    if (!s) {
      return;
    }
    switch (a.id) {
      case 'zatwierdz':
        this.pokazZatwierdzenie.set(true);
        return;
      case 'usun':
        if (await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć spis`)) {
          await this.wykonaj(false, async () => {
            await this.api.usun(s.id);
            await this.router.navigate(['/kpir/spisy']);
          });
        }
        return;
      case 'otworz':
        if (
          await this.potwierdzenie.zapytaj(
            a.confirm ?? $localize`Otworzyć zatwierdzony spis do edycji`,
          )
        ) {
          await this.wykonaj(false, async () => {
            await this.api.otworz(s.id);
            await this.przeladuj();
            this.komunikat.set($localize`Spis otwarty do edycji.`);
          });
        }
        return;
      case 'wpisz-do-ksiegi':
        if (
          await this.potwierdzenie.zapytaj(
            a.confirm ?? $localize`Wpisać wartość spisu do księgi (bufor)`,
          )
        ) {
          await this.wykonaj(false, async () => {
            await this.api.wpiszDoKsiegi(s.id);
            await this.przeladuj();
            this.komunikat.set($localize`Wartość spisu wpisana do bufora księgi.`);
          });
        }
        return;
    }
  }

  protected async zatwierdz(): Promise<void> {
    const s = this.spis();
    if (!s) {
      return;
    }
    await this.wykonaj(false, async () => {
      await this.api.zatwierdz(s.id, this.dataZakonczenia, this.dataWyceny);
      this.pokazZatwierdzenie.set(false);
      await this.przeladuj();
      this.komunikat.set($localize`Spis zatwierdzony.`);
    });
  }

  private polaWgStanu(pola: MetadanePola[]): MetadanePola[] {
    return this.edytowalny() ? pola : tylkoDoOdczytu(pola);
  }

  private ustaw(s: Spis): void {
    this.spis.set(s);
    this.wartosciNaglowka.set(wartosciSpisu(s));
    this.pozycje.set(
      s.pozycje.map((p) => ({
        klucz: ++this.licznik,
        wartosci: { ...p } as Record<string, unknown>,
      })),
    );
    this.bladNaglowka.set(null);
    this.bledyPozycji.set({});
  }

  /** Operacja z obsługą błędów; przy zapisie błędy walidacji serwera trafiają do formularzy nagłówka i pozycji. */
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
      } else {
        this.blad.set(mapujProblem(err, []));
      }
    } finally {
      this.trwa.set(false);
    }
  }
}
