import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { formatujRozmiar } from '../../core/zalaczniki/zalaczniki.service';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { DataPipe } from '../pipes/data.pipe';
import { KwotaPipe } from '../pipes/kwota.pipe';
import { BladZSerwera, PREFIKS_POL_WLASNYCH, mapujProblem } from '../../core/ui-engine/engine';
import {
  MetadaneFiltra,
  MetadaneKolumny,
  MetadaneListy,
  StronaKursorowa,
} from '../../core/ui-engine/models';

type Wiersz = Record<string, unknown>;

const SUFIKS_OPERATORA = '#op';

/**
 * Operatory filtra pól własnych wg typu UI (zgodne z `IFieldType.FilterOperators`; pierwszy jest domyślny i nie trafia do zapytania).
 * Nieznany typ (np. z pluginu) = tylko operator domyślny.
 */
const OPERATORY_FILTRA: Record<string, string[]> = {
  text: ['eq', 'contains'],
  email: ['eq', 'contains'],
  url: ['eq', 'contains'],
  textarea: ['contains'],
  integer: ['eq', 'gt', 'lt'],
  decimal: ['eq', 'gt', 'lt'],
  date: ['eq', 'gt', 'lt'],
  money: ['gt', 'lt'],
  multienum: ['contains'],
};

const ETYKIETY_OPERATOROW: Record<string, string> = {
  eq: 'równa się',
  contains: 'zawiera',
  gt: 'większe niż',
  lt: 'mniejsze niż',
};

/** Wartość kolumny po ścieżce z kropką (`polaWlasne.klasa` → `wiersz.polaWlasne.klasa`); płaski klucz ma pierwszeństwo. */
export function wartoscKolumny(wiersz: Wiersz, nazwa: string): unknown {
  if (nazwa in wiersz) {
    return wiersz[nazwa];
  }
  let biezacy: unknown = wiersz;
  for (const czesc of nazwa.split('.')) {
    if (typeof biezacy !== 'object' || biezacy === null) {
      return undefined;
    }
    biezacy = (biezacy as Wiersz)[czesc];
  }
  return biezacy;
}

const KWOTA = new KwotaPipe();
const DATA = new DataPipe();

/**
 * Lista budowana z metadanych (kolumny, filtry, sortowania) z paginacją kursorową.
 * Filtry zapamiętywane per przeglądarka w `localStorage` — wyłącznie preferencje UI, nigdy dane biznesowe.
 */
@Component({
  selector: 'mkp-dynamic-list',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (meta(); as m) {
      <form [formGroup]="filtry" (ngSubmit)="szukaj()" class="filtry" role="search">
        @for (f of m.filters; track f.name) {
          @if (f.type === 'boolean') {
            <mat-checkbox [formControlName]="f.name">{{ f.label }}</mat-checkbox>
          } @else if (f.type === 'enum' || f.type === 'multienum') {
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ f.label }}</mat-label>
              <mat-select [formControlName]="f.name">
                <mat-option value="">—</mat-option>
                @for (o of f.options ?? []; track o.value) {
                  <mat-option [value]="o.value">{{ o.label }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
          } @else {
            @if (operatory(f); as ops) {
              @if (ops.length > 1) {
                <mat-form-field appearance="outline" subscriptSizing="dynamic" class="operator">
                  <mat-label>{{ f.label }}: <ng-container i18n>operator</ng-container></mat-label>
                  <mat-select [formControlName]="f.name + '${SUFIKS_OPERATORA}'">
                    @for (op of ops; track op) {
                      <mat-option [value]="op">{{ etykietaOperatora(op) }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
              }
            }
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ f.label }}</mat-label>
              <input
                matInput
                [formControlName]="f.name"
                [type]="typWejsciaFiltra(f)"
                [attr.inputmode]="f.type === 'decimal' || f.type === 'money' ? 'decimal' : null"
              />
            </mat-form-field>
          }
        }
        <button mat-flat-button type="submit" i18n>Filtruj</button>
      </form>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
      }
      <div class="przewijana" role="region" tabindex="0" aria-label="Lista danych" i18n-aria-label>
        <table>
          <caption class="sr-only" i18n>
            Lista
          </caption>
          <thead>
            <tr>
              @for (c of m.columns; track c.name) {
                <th
                  scope="col"
                  [attr.aria-sort]="ariaSort(c)"
                  [style.width.px]="szerokosc(c)"
                  [style.text-align]="wyrownanie(c)"
                >
                  @if (c.sortable && c.sortKey) {
                    <button mat-button type="button" (click)="sortuj(c)">{{ c.label }}</button>
                  } @else {
                    {{ c.label }}
                  }
                </th>
              }
            </tr>
          </thead>
          <tbody>
            @for (w of wiersze(); track w['id'] ?? w[kluczWiersza()]) {
              <tr>
                @for (c of m.columns; track c.name; let pierwsza = $first) {
                  <td [style.text-align]="wyrownanie(c)">
                    @if (pierwsza && linkWiersza(); as link) {
                      <a [routerLink]="[link, w[kluczWiersza()]]">{{ komorka(w, c) || '—' }}</a>
                    } @else if (c.options && komorka(w, c); as etykieta) {
                      <span class="znaczek">{{ etykieta }}</span>
                    } @else {
                      {{ komorka(w, c) }}
                    }
                  </td>
                }
              </tr>
            } @empty {
              <tr>
                <td [attr.colspan]="m.columns.length" i18n>Brak wyników.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      @if (kursor() !== null) {
        <button mat-button type="button" (click)="wiecej()" i18n>Więcej</button>
      }
    }
  `,
  styles: `
    .filtry {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 16px;
    }
    .filtry button {
      min-height: 44px;
    }
    td,
    th {
      white-space: nowrap;
    }
    td:first-child {
      white-space: normal;
      min-width: 12em;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .operator {
      width: 200px;
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class DynamicList implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly metadaneUrl = input.required<string>();
  readonly daneUrl = input.required<string>();
  /** Klucz preferencji filtrów (np. `kontrahenci`); bez klucza filtry nie są zapamiętywane. */
  readonly kluczPreferencji = input<string | null>(null);
  readonly linkWiersza = input<string | null>(null);
  readonly kluczWiersza = input('id');
  /** Wartości początkowe filtrów (np. bieżący rok dla księgi), gdy użytkownik nie zapisał własnych preferencji. */
  readonly domyslneFiltry = input<Record<string, unknown>>({});

  protected readonly meta = signal<MetadaneListy | null>(null);
  protected readonly wiersze = signal<Wiersz[]>([]);
  protected readonly kursor = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly sortowanie = signal<{ klucz: string; malejaco: boolean } | null>(null);
  protected filtry = this.fb.group<Record<string, unknown>>({});

  async ngOnInit(): Promise<void> {
    try {
      // Księga KPiR oddaje listę razem z wersją wzoru, więc właściwe metadane są o poziom głębiej.
      const odpowiedz = await firstValueFrom(
        this.http.get<MetadaneListy | { lista: MetadaneListy }>(this.metadaneUrl()),
      );
      const m = 'lista' in odpowiedz ? odpowiedz.lista : odpowiedz;
      this.meta.set(m);
      const domyslne = m.uklad?.uklad.sortowanie;
      const kolumnaSortu = domyslne ? m.columns.find((c) => c.name === domyslne.klucz) : undefined;
      if (domyslne && kolumnaSortu?.sortKey) {
        this.sortowanie.set({
          klucz: kolumnaSortu.sortKey,
          malejaco: domyslne.kierunek === 'desc',
        });
      }
      const zapisane = this.odczytajPreferencje();
      for (const f of m.filters) {
        this.filtry.addControl(
          f.name,
          this.fb.control<unknown>(
            zapisane[f.name] ??
              this.domyslneFiltry()[f.name] ??
              (f.type === 'boolean' ? false : ''),
          ),
        );
        const ops = this.operatory(f);
        if (ops.length > 1) {
          this.filtry.addControl(
            f.name + SUFIKS_OPERATORA,
            this.fb.control<unknown>(zapisane[f.name + SUFIKS_OPERATORA] ?? ops[0]),
          );
        }
      }
      await this.laduj(false);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected operatory(f: MetadaneFiltra): string[] {
    return f.name.startsWith(PREFIKS_POL_WLASNYCH) ? (OPERATORY_FILTRA[f.type] ?? []) : [];
  }

  protected etykietaOperatora(op: string): string {
    return ETYKIETY_OPERATOROW[op] ?? op;
  }

  protected typWejsciaFiltra(f: MetadaneFiltra): string {
    return f.type === 'date' ? 'date' : f.type === 'integer' ? 'number' : 'text';
  }

  /** Szerokość i wyrównanie kolumny z układu użytkownika/firmy (ADR-062); brak układu = domyślne. */
  protected szerokosc(c: MetadaneKolumny): number | null {
    return this.kolumnaUkladu(c)?.szerokosc ?? null;
  }

  protected wyrownanie(c: MetadaneKolumny): string | null {
    return this.kolumnaUkladu(c)?.wyrownanie ?? null;
  }

  private kolumnaUkladu(c: MetadaneKolumny) {
    return this.meta()?.uklad?.uklad.kolumny?.find((k) => k.klucz === c.name);
  }

  protected komorka(w: Wiersz, c: MetadaneKolumny): string {
    const v = wartoscKolumny(w, c.name);
    if (v === null || v === undefined || v === '') {
      return '';
    }
    if (Array.isArray(v)) {
      return v.map(String).join(', ');
    }
    // Etykiety wartości z metadanych kolumny (np. status, cel złożenia) mają pierwszeństwo przed formatowaniem typu.
    const opcjaKolumny = c.options?.find((o) => o.value === String(v));
    if (opcjaKolumny) {
      return opcjaKolumny.label;
    }
    if (typeof v === 'object') {
      const m = v as { kwota?: unknown; waluta?: unknown };
      return m.kwota !== undefined
        ? KWOTA.transform(String(m.kwota), String(m.waluta || 'PLN'))
        : '';
    }
    if (c.format === 'bajty' && typeof v === 'number') {
      return formatujRozmiar(v);
    }
    if (c.type === 'boolean') {
      return v === true ? 'Tak' : 'Nie';
    }
    if (c.type === 'enum') {
      // Brak opcji kolumny: etykieta z opcji filtra o tej samej nazwie; bez opcji — wartość surowa.
      const opcja = this.meta()
        ?.filters.find((f) => f.name === c.name)
        ?.options?.find((o) => o.value === String(v));
      return opcja?.label ?? String(v);
    }
    if (c.type === 'money' && typeof v === 'string') {
      return KWOTA.transform(v);
    }
    if (c.type === 'date' && typeof v === 'string') {
      // DateOnly bez `Date`: parsowanie „RRRR-MM-DD” jako UTC przesuwało dzień w strefach na zachód od UTC.
      if (/^\d{4}-\d{2}-\d{2}$/.test(v)) {
        return DATA.transform(v);
      }
      const data = new Date(v);
      return Number.isNaN(data.getTime()) ? v : data.toLocaleString('pl-PL');
    }
    return String(v);
  }

  protected ariaSort(c: MetadaneKolumny): string | null {
    const s = this.sortowanie();
    return s && c.sortKey === s.klucz ? (s.malejaco ? 'descending' : 'ascending') : null;
  }

  protected async szukaj(): Promise<void> {
    this.zapiszPreferencje();
    await this.laduj(false);
  }

  protected async sortuj(c: MetadaneKolumny): Promise<void> {
    if (!c.sortKey) {
      return;
    }
    const s = this.sortowanie();
    this.sortowanie.set({
      klucz: c.sortKey,
      malejaco: s?.klucz === c.sortKey ? !s.malejaco : false,
    });
    await this.laduj(false);
  }

  protected async wiecej(): Promise<void> {
    await this.laduj(true);
  }

  private async laduj(dolacz: boolean): Promise<void> {
    this.blad.set(null);
    let params = new HttpParams();
    const surowe = this.filtry.getRawValue();
    for (const [nazwa, wartosc] of Object.entries(surowe)) {
      if (nazwa.endsWith(SUFIKS_OPERATORA)) {
        continue;
      }
      if (wartosc !== '' && wartosc !== false && wartosc !== null && wartosc !== undefined) {
        // Filtr pola własnego: operator inny niż domyślny (pierwszy) dopisujemy do nazwy parametru (`polaWlasne.waga.gt`).
        const op = surowe[nazwa + SUFIKS_OPERATORA];
        const domyslny = this.meta()?.filters.find((f) => f.name === nazwa);
        const pierwszy = domyslny ? this.operatory(domyslny)[0] : undefined;
        const sufiks = typeof op === 'string' && op !== pierwszy ? `.${op}` : '';
        params = params.set(nazwa + sufiks, String(wartosc));
      }
    }
    const s = this.sortowanie();
    if (s) {
      params = params.set('sort', (s.malejaco ? '-' : '') + s.klucz);
    }
    if (dolacz && this.kursor()) {
      params = params.set('cursor', this.kursor()!);
    }
    try {
      const odp = await firstValueFrom(
        this.http.get<StronaKursorowa<Wiersz> | Wiersz[]>(this.daneUrl(), { params }),
      );
      // Zasoby bez paginacji (np. spisy roku, pliki JPK) zwracają zwykłą tablicę — traktujemy ją jak jedyną stronę.
      const strona = Array.isArray(odp) ? { items: odp, nextCursor: null } : odp;
      this.wiersze.update((w) => (dolacz ? [...w, ...strona.items] : strona.items));
      this.kursor.set(strona.nextCursor);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  private klucz(): string | null {
    const k = this.kluczPreferencji();
    return k ? `mkp.lista.${k}` : null;
  }

  private odczytajPreferencje(): Record<string, unknown> {
    try {
      const k = this.klucz();
      return k ? (JSON.parse(localStorage.getItem(k) ?? '{}') as Record<string, unknown>) : {};
    } catch {
      return {};
    }
  }

  private zapiszPreferencje(): void {
    try {
      const k = this.klucz();
      if (k) {
        localStorage.setItem(k, JSON.stringify(this.filtry.getRawValue()));
      }
    } catch {
      // Brak dostępu do storage (tryb prywatny) — preferencje są opcjonalne.
    }
  }
}
