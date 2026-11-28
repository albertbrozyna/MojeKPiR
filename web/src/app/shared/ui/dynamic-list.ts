import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadaneKolumny, MetadaneListy, StronaKursorowa } from '../../core/ui-engine/models';

type Wiersz = Record<string, unknown>;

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
          } @else if (f.type === 'enum') {
            <mat-form-field appearance="outline">
              <mat-label>{{ f.label }}</mat-label>
              <mat-select [formControlName]="f.name">
                <mat-option value="">—</mat-option>
                @for (o of f.options ?? []; track o.value) {
                  <mat-option [value]="o.value">{{ o.label }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
          } @else {
            <mat-form-field appearance="outline">
              <mat-label>{{ f.label }}</mat-label>
              <input matInput [formControlName]="f.name" />
            </mat-form-field>
          }
        }
        <button mat-flat-button type="submit" i18n>Filtruj</button>
      </form>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
      }
      <table>
        <caption class="sr-only" i18n>
          Lista
        </caption>
        <thead>
          <tr>
            @for (c of m.columns; track c.name) {
              <th scope="col" [attr.aria-sort]="ariaSort(c)">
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
          @for (w of wiersze(); track w[kluczWiersza()]) {
            <tr>
              @for (c of m.columns; track c.name; let pierwsza = $first) {
                <td>
                  @if (pierwsza && linkWiersza(); as link) {
                    <a [routerLink]="[link, w[kluczWiersza()]]">{{ komorka(w, c) }}</a>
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
      @if (kursor() !== null) {
        <button mat-button type="button" (click)="wiecej()" i18n>Więcej</button>
      }
    }
  `,
  styles: `
    .filtry {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    td,
    th {
      text-align: left;
      padding: 4px 8px;
    }
    .blad {
      color: var(--mat-sys-error);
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

  protected readonly meta = signal<MetadaneListy | null>(null);
  protected readonly wiersze = signal<Wiersz[]>([]);
  protected readonly kursor = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly sortowanie = signal<{ klucz: string; malejaco: boolean } | null>(null);
  protected filtry = this.fb.group<Record<string, unknown>>({});

  async ngOnInit(): Promise<void> {
    try {
      const m = await firstValueFrom(this.http.get<MetadaneListy>(this.metadaneUrl()));
      this.meta.set(m);
      const zapisane = this.odczytajPreferencje();
      for (const f of m.filters) {
        this.filtry.addControl(
          f.name,
          this.fb.control<unknown>(zapisane[f.name] ?? (f.type === 'boolean' ? false : '')),
        );
      }
      await this.laduj(false);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected komorka(w: Wiersz, c: MetadaneKolumny): string {
    const v = w[c.name];
    if (v === null || v === undefined || v === '') {
      return '';
    }
    if (c.type === 'boolean') {
      return v === true ? 'Tak' : 'Nie';
    }
    if (c.type === 'date' && typeof v === 'string') {
      const data = new Date(v);
      return Number.isNaN(data.getTime()) ? v : data.toLocaleDateString('pl-PL');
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
    for (const [nazwa, wartosc] of Object.entries(this.filtry.getRawValue())) {
      if (wartosc !== '' && wartosc !== false && wartosc !== null && wartosc !== undefined) {
        params = params.set(nazwa, String(wartosc));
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
      const strona = await firstValueFrom(
        this.http.get<StronaKursorowa<Wiersz>>(this.daneUrl(), { params }),
      );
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
