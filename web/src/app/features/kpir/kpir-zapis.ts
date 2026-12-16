import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KpirService, TrescWpisu, WersjaTresciWpisu, WpisKpir } from '../../core/kpir/kpir.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola } from '../../core/ui-engine/models';
import { UkladModel } from '../../core/uklady/uklad-model';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

const POLE_UZASADNIENIA = 'uzasadnienie';

export function dzisiaj(): string {
  return new Date().toLocaleDateString('sv-SE');
}

/** Pola, które korekta treści może zmienić (kwoty, daty i rodzaj zapisu zmienia tylko storno). */
function poleTresci(nazwa: string): boolean {
  return (
    nazwa.startsWith('teksty.') ||
    nazwa.startsWith('daneDowoduWewnetrznego.') ||
    nazwa === 'kodKrajuIdentyfikatora' ||
    nazwa === 'podstawaDowoduWewnetrznego'
  );
}

/** Pola formularza korekty: tylko treść; warunki zależne od „zbiorczy” rozstrzygamy z zapisu (pola tego nie ma w korekcie). */
export function polaKorekty(pola: MetadanePola[], zbiorczy: boolean): MetadanePola[] {
  const tresc = pola
    .filter((p) => poleTresci(p.name))
    .map((p) =>
      p.visibleWhen?.field === 'zbiorczy'
        ? { ...p, visible: p.visible && !zbiorczy, visibleWhen: null }
        : p,
    )
    .map((p) => ({ ...p, editable: true }));
  const uzasadnienie: MetadanePola = {
    name: POLE_UZASADNIENIA,
    type: 'textarea',
    label: $localize`Uzasadnienie korekty`,
    order: 1_000_000,
    section: $localize`Korekta treści`,
    required: true,
    minLength: null,
    maxLength: 500,
    min: null,
    max: null,
    pattern: null,
    options: null,
    lookupSource: null,
    visible: true,
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
  };
  return [...tresc, uzasadnienie];
}

/** Payload zapisu: puste kwoty (`null`) są pomijane — API przyjmuje wyłącznie wartości liczbowe. */
export function payloadZapisu(dane: Record<string, unknown>): Record<string, unknown> {
  const kwoty = dane['kwoty'];
  if (kwoty && typeof kwoty === 'object') {
    const wypelnione = Object.fromEntries(
      Object.entries(kwoty as Record<string, unknown>).filter(([, v]) => v !== null && v !== ''),
    );
    return { ...dane, kwoty: wypelnione };
  }
  return { ...dane, kwoty: {} };
}

/**
 * Zapis księgi: nowy zapis do bufora i edycja zapisu roboczego (formularz z metadanych wzoru), a dla zaksięgowanego — podgląd,
 * korekta treści z historią wersji i storno. Dostępność operacji pochodzi z `_actions` serwera.
 */
@Component({
  selector: 'mkp-kpir-zapis',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DynamicForm,
    DostosujWidok,
    DataPipe,
    KwotaPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (!wpis()) {
            <ng-container i18n>Nowy zapis w buforze</ng-container>
          } @else if (wpis()?.status === 'Roboczy') {
            <ng-container i18n>Zapis w buforze</ng-container>
          } @else {
            <ng-container i18n>Zapis księgi</ng-container> {{ wpis()?.lp }}/{{ wpis()?.rok }}
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (gotowy()) {
          @if (!zaksiegowany()) {
            <mkp-dostosuj-widok zasob="kpir.formularz" (zapisano)="przeladuj()" />
            <mkp-dynamic-form
              [pola]="pola()"
              [uklad]="uklad()"
              [wartosci]="dane()"
              [bledySerwera]="blad()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
            @if (wpis(); as w) {
              <div class="akcje">
                @if (moze('zaksieguj')) {
                  <button mat-flat-button type="button" (click)="zaksieguj(w)" i18n>
                    Zaksięguj
                  </button>
                }
                @if (moze('usun')) {
                  <button mat-stroked-button type="button" (click)="usun(w)" i18n>
                    Usuń z bufora
                  </button>
                }
              </div>
            }
          } @else if (wpis(); as w) {
            <dl class="podglad">
              <dt i18n>Liczba porządkowa</dt>
              <dd>{{ w.lp }}/{{ w.rok }} ({{ w.lpMiesiac }}/{{ w.miesiac }})</dd>
              <dt i18n>Data zdarzenia</dt>
              <dd>{{ w.dataZdarzenia | data }}</dd>
              <dt i18n>Rodzaj</dt>
              <dd>
                @if (w.rodzaj === 'Storno') {
                  <ng-container i18n>Storno</ng-container>
                } @else {
                  <ng-container i18n>Zapis zwykły</ng-container>
                }
                @if (w.powiazanyWpisId; as powiazany) {
                  — <a [routerLink]="['/kpir/zapis', powiazany]" i18n>powiązany zapis</a>
                }
              </dd>
              <dt i18n>Wersja treści</dt>
              <dd>{{ w.wersjaTresci }}</dd>
              @for (t of teksty(w); track t.kod) {
                <dt>{{ t.etykieta }}</dt>
                <dd>{{ t.wartosc }}</dd>
              }
              @for (k of kwotyZapisu(w); track k.kod) {
                <dt>{{ k.etykieta }}</dt>
                <dd>{{ k.wartosc | kwota }}</dd>
              }
              @if (w.uzasadnienie) {
                <dt i18n>Uzasadnienie</dt>
                <dd>{{ w.uzasadnienie }}</dd>
              }
            </dl>
            @if (moze('koryguj-tresc')) {
              <section aria-labelledby="korekta-naglowek">
                <h2 id="korekta-naglowek" i18n>Korekta treści</h2>
                <p i18n>
                  Korekta zmienia wyłącznie treść zapisu (kwoty i datę zmienia storno); poprzednia
                  wersja zostaje w historii.
                </p>
                <mkp-dynamic-form
                  [pola]="polaKorekty()"
                  [uklad]="uklad()"
                  [wartosci]="dane()"
                  [bledySerwera]="blad()"
                  [trwa]="trwa()"
                  etykieta="Zapisz korektę"
                  i18n-etykieta
                  (zapisz)="korygujTresc($event)"
                />
              </section>
            }
            @if (moze('storno')) {
              <section aria-labelledby="storno-naglowek">
                <h2 id="storno-naglowek" i18n>Storno</h2>
                <p i18n>
                  Storno zapisuje nowy zapis z kwotami o przeciwnym znaku; oryginał pozostaje w
                  księdze.
                </p>
                <div class="storno">
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Data storna</mat-label>
                    <input matInput type="date" name="dataStorna" [(ngModel)]="dataStorna" />
                  </mat-form-field>
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Uzasadnienie</mat-label>
                    <input
                      matInput
                      name="uzasadnienieStorna"
                      maxlength="500"
                      [(ngModel)]="uzasadnienieStorna"
                    />
                  </mat-form-field>
                  <button
                    mat-flat-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="storno(w)"
                    i18n
                  >
                    Wystornuj zapis
                  </button>
                </div>
              </section>
            }
            <section aria-labelledby="wersje-naglowek">
              <h2 id="wersje-naglowek" i18n>Historia wersji treści</h2>
              @if (wersje().length === 0) {
                <p i18n>Treść zapisu nie była korygowana.</p>
              } @else {
                <ol class="wersje">
                  @for (v of wersje(); track v.wersja) {
                    <li>
                      <strong i18n>Wersja {{ v.wersja }}</strong>
                      — {{ czas(v.zastapionoO) }} — {{ v.uzasadnienie }}
                      <ul>
                        @for (t of tekstyWersji(v); track t.kod) {
                          <li>{{ t.etykieta }}: {{ t.wartosc }}</li>
                        }
                      </ul>
                    </li>
                  }
                </ol>
              }
            </section>
          }
        }
        <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .akcje,
    .storno {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .podglad {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
    }
    .podglad dt {
      font-weight: 600;
    }
  `,
})
export class KpirZapis {
  private readonly kpir = inject(KpirService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly wpis = signal<WpisKpir | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly polaKorekty = signal<MetadanePola[]>([]);
  protected readonly uklad = signal<UkladModel | null>(null);
  protected readonly dane = signal<Record<string, unknown> | null>(null);
  protected readonly wersje = signal<WersjaTresciWpisu[]>([]);
  protected readonly gotowy = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly zaksiegowany = signal(false);
  private readonly etykiety = signal<ReadonlyMap<string, string>>(new Map());
  protected dataStorna = dzisiaj();
  protected uzasadnienieStorna = '';

  constructor() {
    this.route.paramMap
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((p) => void this.zaladuj(p.get('id')));
  }

  protected czas(iso: string): string {
    const data = new Date(iso);
    return Number.isNaN(data.getTime()) ? iso : data.toLocaleString('pl-PL');
  }

  protected moze(akcja: string): boolean {
    return this.akcje().some((a) => a.id === akcja && a.enabled);
  }

  protected przeladuj(): Promise<void> {
    return this.zaladuj(this.wpis()?.id ?? null);
  }

  protected teksty(w: WpisKpir): { kod: string; etykieta: string; wartosc: string }[] {
    return this.listaTekstow(w.teksty);
  }

  protected tekstyWersji(
    v: WersjaTresciWpisu,
  ): { kod: string; etykieta: string; wartosc: string }[] {
    return this.listaTekstow(v.teksty);
  }

  protected kwotyZapisu(w: WpisKpir): { kod: string; etykieta: string; wartosc: string }[] {
    return Object.entries(w.kwoty).map(([kod, wartosc]) => ({
      kod,
      etykieta: this.etykiety().get(kod) ?? kod,
      wartosc,
    }));
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    await this.wykonaj(async () => {
      const payload = payloadZapisu(dane);
      const w = this.wpis();
      if (w) {
        await this.kpir.zmien(w.id, payload);
        await this.zaladuj(w.id);
      } else {
        const utworzony = await this.kpir.utworz(payload);
        await this.router.navigate(['/kpir/zapis', utworzony.id]);
      }
    });
  }

  protected async korygujTresc(dane: Record<string, unknown>): Promise<void> {
    const w = this.wpis();
    if (!w) {
      return;
    }
    const { [POLE_UZASADNIENIA]: uzasadnienie, ...tresc } = dane;
    await this.wykonaj(async () => {
      await this.kpir.korygujTresc(w.id, tresc as TrescWpisu, String(uzasadnienie ?? ''));
      await this.zaladuj(w.id);
    });
  }

  protected async storno(w: WpisKpir): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Wystornować zapis Lp ${w.lp}`))) {
      return;
    }
    await this.wykonaj(async () => {
      const storno = await this.kpir.storno(
        w.id,
        this.dataStorna,
        this.uzasadnienieStorna.trim() || null,
      );
      await this.router.navigate(['/kpir/zapis', storno.id]);
    });
  }

  protected async zaksieguj(w: WpisKpir): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Zaksięgować ten zapis`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.kpir.zaksieguj({ ids: [w.id] });
      await this.zaladuj(w.id);
    });
  }

  protected async usun(w: WpisKpir): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Usunąć zapis z bufora`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.kpir.usun(w.id);
      await this.router.navigate(['/kpir/bufor']);
    });
  }

  private listaTekstow(
    teksty: Record<string, string>,
  ): { kod: string; etykieta: string; wartosc: string }[] {
    return Object.entries(teksty).map(([kod, wartosc]) => ({
      kod,
      etykieta: this.etykiety().get(kod) ?? kod,
      wartosc,
    }));
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await operacja();
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          [...this.pola(), ...this.polaKorekty()].map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  private async zaladuj(id: string | null): Promise<void> {
    this.gotowy.set(false);
    this.blad.set(null);
    try {
      if (id === null) {
        const meta = await this.kpir.metadaneFormularza();
        this.wpis.set(null);
        this.akcje.set([]);
        this.wersje.set([]);
        this.zaksiegowany.set(false);
        this.pola.set(meta.pola);
        this.uklad.set(meta.uklad?.uklad ?? null);
        this.dane.set({ dataZdarzenia: dzisiaj(), zbiorczy: false });
      } else {
        const odp = await this.kpir.pobierz(id);
        const w = odp.data;
        const [meta, wzor, wersje] = await Promise.all([
          this.kpir.metadaneFormularza(w.dataZdarzenia),
          this.kpir.wzor(w.dataZdarzenia),
          w.status === 'Zaksiegowany' ? this.kpir.wersje(id) : Promise.resolve([]),
        ]);
        this.etykiety.set(new Map(wzor.pola.map((p) => [p.kod, p.etykieta])));
        this.wpis.set(w);
        this.akcje.set(odp._actions);
        this.wersje.set(wersje);
        this.zaksiegowany.set(w.status === 'Zaksiegowany');
        this.pola.set(meta.pola);
        this.polaKorekty.set(polaKorekty(meta.pola, w.zbiorczy));
        this.uklad.set(meta.uklad?.uklad ?? null);
        this.dane.set({ ...w, [POLE_UZASADNIENIA]: '' });
        this.dataStorna = w.dataZdarzenia > dzisiaj() ? w.dataZdarzenia : dzisiaj();
      }
      this.gotowy.set(true);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
