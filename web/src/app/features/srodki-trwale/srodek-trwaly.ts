import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import {
  MetadaneSrodkowTrwalych,
  MetodaAmortyzacji,
  Oswiadczenie,
  SrodekTrwaly,
  SrodkiTrwaleService,
} from '../../core/srodki-trwale/srodki-trwale.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola } from '../../core/ui-engine/models';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

type Operacja = 'zwieksz-wartosc' | 'likwidacja' | 'sprzedaz' | 'dane-ewidencji';

const OPERACJE: ReadonlySet<string> = new Set([
  'zwieksz-wartosc',
  'likwidacja',
  'sprzedaz',
  'dane-ewidencji',
]);

/** Przyczyna sprzedaży wynika z operacji, więc pole jest tylko przy likwidacji. */
const POLE_PRZYCZYNY = 'przyczyna';

/**
 * Karta środka trwałego / WNiP (art. 22n ust. 3): dane karty z metadanych (`st.karta`), oświadczenia wymagane przez
 * metodę (z reguł), plan amortyzacji liczony przez serwer i operacje z `_actions` (zwiększenie wartości, likwidacja, sprzedaż, dane do JPK_ST).
 */
@Component({
  selector: 'mkp-srodek-trwaly',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    DostosujWidok,
    DynamicForm,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (srodek(); as s) {
            {{ s.numerInwentarzowy }} · {{ s.nazwa }}
          } @else {
            <ng-container i18n>Przyjęcie środka trwałego</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="st.karta" (zapisano)="przeladuj()" />
          </div>
          <mkp-dynamic-form
            #karta
            [pola]="polaKarty()"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="blad()"
            [tylkoPola]="true"
          />
          @if (oswiadczenia().length > 0) {
            <fieldset>
              <legend i18n>Oświadczenia podatnika (wymagane przez wybraną metodę)</legend>
              @for (o of oswiadczenia(); track o.kod) {
                <mat-checkbox
                  [checked]="zaznaczone().has(o.kod)"
                  [disabled]="!edytowalna()"
                  (change)="przelacz(o.kod, $event.checked)"
                >
                  {{ o.etykieta }}
                </mat-checkbox>
              }
            </fieldset>
          }
          <div class="przyciski">
            @if (edytowalna()) {
              <button mat-flat-button type="button" [disabled]="trwa()" (click)="zapisz()" i18n>
                Zapisz
              </button>
            }
            @for (a of akcjeOperacji(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.title]="a.disabledReason"
                (click)="operacja.set($any(a.id))"
              >
                {{ a.label }}
              </button>
            }
            @if (akcjaKosztu(); as a) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.title]="a.disabledReason"
                (click)="kosztZbycia(a)"
              >
                {{ a.label }}
              </button>
            }
            @if (akcjaUsun(); as a) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.title]="a.disabledReason"
                (click)="usun(a)"
              >
                {{ a.label }}
              </button>
            }
            <a mat-button routerLink="/srodki-trwale" i18n>Wróć do ewidencji</a>
          </div>
          @if (formularzOperacji(); as f) {
            <section class="operacja" [attr.aria-label]="f.etykieta">
              <h2>{{ f.etykieta }}</h2>
              <div class="pasek">
                <mkp-dostosuj-widok [zasob]="f.zasob" (zapisano)="przeladuj()" />
              </div>
              <mkp-dynamic-form
                [pola]="f.pola"
                [uklad]="f.uklad"
                [wartosci]="f.wartosci"
                [bledySerwera]="bladOperacji()"
                [trwa]="trwa()"
                (zapisz)="wykonaj(f.operacja, $event)"
              />
              <button mat-button type="button" (click)="operacja.set(null)" i18n>Anuluj</button>
            </section>
          }
        }
        @if (srodek(); as s) {
          <p>
            <ng-container i18n>Wartość:</ng-container> {{ s.wartosc }} ·
            <ng-container i18n>umorzenie:</ng-container> {{ s.umorzenie }} ·
            <ng-container i18n>netto:</ng-container> {{ s.wartoscNetto }} ·
            <ng-container i18n>stawka:</ng-container> {{ s.stawkaProc }}% ·
            <ng-container i18n>pierwszy odpis:</ng-container> {{ s.pierwszyOdpis }}
          </p>
          @if (s.otwarcieDo) {
            <p data-testid="st-otwarcie">
              <ng-container i18n>Odpisy sprzed przejścia na MojeKPiR:</ng-container>
              {{ s.otwarcieUmorzenie }}
              <ng-container i18n>(do {{ s.otwarcieDo.slice(0, 7) }})</ng-container>
            </p>
          }
          @if (s.kosztZbycia) {
            <p>
              <ng-container i18n>Koszt ujęty w księdze po zbyciu:</ng-container>
              <a [routerLink]="['/kpir/zapis', s.wpisKpirZbyciaId]">{{ s.kosztZbycia }}</a>
            </p>
          }
          @if (s.zmiany.length > 0) {
            <h2 i18n>Zmiany wartości</h2>
            <ul>
              @for (z of s.zmiany; track z.lp) {
                <li>{{ z.data }}: {{ z.kwota }} ({{ z.opis }})</li>
              }
            </ul>
          }
          <h2 i18n>Plan amortyzacji</h2>
          <table class="plan">
            <thead>
              <tr>
                <th scope="col" i18n>Miesiąc</th>
                <th scope="col" i18n>Odpis</th>
                <th scope="col" i18n>Umorzenie</th>
                <th scope="col" i18n>Wartość netto</th>
                <th scope="col" i18n>Księgowanie</th>
              </tr>
            </thead>
            <tbody>
              @for (p of s.plan; track p.rok * 100 + p.miesiac) {
                <tr>
                  <td>{{ p.miesiac }}/{{ p.rok }}</td>
                  <td class="kwota">{{ p.kwota }}</td>
                  <td class="kwota">{{ p.umorzenie }}</td>
                  <td class="kwota">{{ p.wartoscNetto }}</td>
                  <td>
                    {{ p.miesiacKsiegowania }}/{{ p.rokKsiegowania }}
                    @if (p.zaksiegowano) {
                      <ng-container i18n>(zaksięgowano)</ng-container>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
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
    fieldset {
      display: flex;
      flex-direction: column;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 4px;
      margin: 8px 0;
    }
    .operacja {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 4px;
      padding: 8px 12px;
    }
    .plan {
      border-collapse: collapse;
    }
    .plan th,
    .plan td {
      padding: 2px 12px;
      text-align: left;
    }
    .plan .kwota {
      text-align: right;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class SrodekTrwalyKarta implements OnInit {
  private readonly api = inject(SrodkiTrwaleService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly karta = viewChild<DynamicForm>('karta');

  protected readonly meta = signal<MetadaneSrodkowTrwalych | null>(null);
  protected readonly metody = signal<MetodaAmortyzacji[]>([]);
  protected readonly srodek = signal<SrodekTrwaly | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly zaznaczone = signal<ReadonlySet<string>>(new Set());
  protected readonly operacja = signal<Operacja | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladOperacji = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  private readonly kluczPrzyjecia = crypto.randomUUID();

  protected readonly edytowalna = computed(() =>
    this.srodek()
      ? this.akcje().some((a) => a.id === 'edytuj' && a.enabled)
      : (this.meta()?.pola.some((p) => p.editable) ?? false),
  );
  protected readonly polaKarty = computed<MetadanePola[]>(() => {
    const pola = this.meta()?.pola ?? [];
    return this.edytowalna() ? pola : pola.map((p) => ({ ...p, editable: false }));
  });
  /** Wszystkie oświadczenia znane z reguł; serwer sprawdza, czy wybrana metoda ma komplet. */
  protected readonly oswiadczenia = computed<Oswiadczenie[]>(() => {
    const mapa = new Map<string, Oswiadczenie>();
    for (const m of this.metody()) {
      for (const o of m.wymaganeOswiadczenia) {
        mapa.set(o.kod, o);
      }
    }
    return [...mapa.values()];
  });
  protected readonly wartosci = computed<Record<string, unknown>>(() => {
    const s = this.srodek();
    return s
      ? ({ ...s } as unknown as Record<string, unknown>)
      : { rodzaj: 'SrodekTrwaly', okresOdpisow: 'Miesieczny', wspolczynnik: '1' };
  });
  protected readonly akcjeOperacji = computed(() => this.akcje().filter((a) => OPERACJE.has(a.id)));
  /** Tylko po sprzedaży albo likwidacji — wcześniej przycisk nic by nie mówił. */
  protected readonly akcjaKosztu = computed(() =>
    this.srodek()?.dataZbycia ? (this.akcje().find((a) => a.id === 'koszt-zbycia') ?? null) : null,
  );
  protected readonly akcjaUsun = computed(() => this.akcje().find((a) => a.id === 'usun') ?? null);

  protected readonly formularzOperacji = computed(() => {
    const operacja = this.operacja();
    const m = this.meta();
    if (!operacja || !m) {
      return null;
    }
    const etykieta = this.akcje().find((a) => a.id === operacja)?.label ?? operacja;
    const wspolne = { operacja, etykieta, wartosci: {} as Record<string, unknown> };
    switch (operacja) {
      case 'zwieksz-wartosc':
        return {
          ...wspolne,
          zasob: 'st.zwiekszenie',
          pola: m.polaZwiekszenia,
          uklad: m.ukladZwiekszenia?.uklad ?? null,
        };
      case 'dane-ewidencji': {
        const s = this.srodek();
        return {
          ...wspolne,
          zasob: 'st.dane_ewidencji',
          pola: m.polaDanychEwidencji,
          uklad: m.ukladDanychEwidencji?.uklad ?? null,
          wartosci: {
            sposobNabycia: s?.sposobNabycia ?? null,
            przyczyna: s?.przyczynaWykreslenia ?? null,
            numerKsef: s?.numerKsefZbycia ?? null,
          },
        };
      }
      default:
        return {
          ...wspolne,
          zasob: 'st.zbycie',
          pola:
            operacja === 'sprzedaz'
              ? m.polaZbycia.filter((p) => p.name !== POLE_PRZYCZYNY)
              : m.polaZbycia,
          uklad: m.ukladZbycia?.uklad ?? null,
        };
    }
  });

  async ngOnInit(): Promise<void> {
    await this.przeladuj();
  }

  protected przelacz(kod: string, wlaczone: boolean): void {
    this.zaznaczone.update((z) => {
      const nowe = new Set(z);
      if (wlaczone) {
        nowe.add(kod);
      } else {
        nowe.delete(kod);
      }
      return nowe;
    });
  }

  protected async przeladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    this.blad.set(null);
    try {
      const [meta, metody] = await Promise.all([this.api.metadane(), this.api.metody()]);
      this.meta.set(meta);
      this.metody.set(metody);
      if (id) {
        const odp = await this.api.zAkcjami(id);
        this.ustaw(odp.data, odp._actions);
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapisz(): Promise<void> {
    const dane = this.karta()?.zbierz() ?? null;
    if (dane === null) {
      this.komunikat.set($localize`Popraw zaznaczone pola.`);
      return;
    }
    const payload = { ...dane, oswiadczenia: [...this.zaznaczone()] };
    const aktualny = this.srodek();
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      if (aktualny) {
        await this.api.zmien(aktualny.id, payload);
        await this.przeladuj();
        this.komunikat.set($localize`Karta zapisana.`);
      } else {
        const nowy = await this.api.przyjmij(payload, this.kluczPrzyjecia);
        await this.router.navigate(['/srodki-trwale', nowy.id]);
      }
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          (this.meta()?.pola ?? []).map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  protected async wykonaj(op: Operacja, dane: Record<string, unknown>): Promise<void> {
    const s = this.srodek();
    if (!s) {
      return;
    }
    const akcja = this.akcje().find((a) => a.id === op);
    if (akcja?.confirm && !(await this.potwierdzenie.zapytaj(akcja.confirm))) {
      return;
    }
    this.trwa.set(true);
    this.bladOperacji.set(null);
    try {
      if (op === 'zwieksz-wartosc') {
        await this.api.zwiekszWartosc(s.id, dane);
      } else if (op === 'dane-ewidencji') {
        await this.api.daneEwidencji(s.id, dane);
      } else {
        await this.api.zbyj(s.id, op === 'sprzedaz', dane);
      }
      this.operacja.set(null);
      await this.przeladuj();
    } catch (err) {
      this.bladOperacji.set(mapujProblem(err, Object.keys(dane)));
    } finally {
      this.trwa.set(false);
    }
  }

  /** Warunki kosztu są w treści pytania, więc zgoda użytkownika jest ich potwierdzeniem. */
  protected async kosztZbycia(a: AkcjaZasobu): Promise<void> {
    const s = this.srodek();
    if (!s || (a.confirm && !(await this.potwierdzenie.zapytaj(a.confirm)))) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await this.api.kosztZbycia(s.id);
      await this.przeladuj();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async usun(a: AkcjaZasobu): Promise<void> {
    const s = this.srodek();
    if (!s || !(await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć środek?`))) {
      return;
    }
    try {
      await this.api.usun(s.id);
      await this.router.navigate(['/srodki-trwale']);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  private ustaw(s: SrodekTrwaly, akcje: AkcjaZasobu[]): void {
    this.srodek.set(s);
    this.akcje.set(akcje);
    this.zaznaczone.set(new Set(s.oswiadczenia));
  }
}
