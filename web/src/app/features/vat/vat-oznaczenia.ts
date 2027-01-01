import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

export interface ZapisDoOznaczenia {
  id: string;
  numer: string;
  dataVat: string;
  kontrahent: string | null;
  netto: string;
  typDokumentu: string | null;
  kody: string[];
}

const URL = '/api/v1/vat/oznaczenia';

/** Masowe oznaczanie sprzedaży miesiąca jednym kodem JPK (GTU albo procedura); pozostałe oznaczenia zapisów zostają. */
@Component({
  selector: 'mkp-vat-oznaczenia',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    DataPipe,
    KwotaPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Oznacz wiele zapisów</h1></mat-card-header>
      <mat-card-content>
        <form class="pasek" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Miesiąc</mat-label>
            <input matInput type="month" name="miesiac" [(ngModel)]="miesiac" required />
          </mat-form-field>
          <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>Pokaż</button>
        </form>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of bledyPol(b); track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (kody().length > 0) {
          <div class="pasek">
            <mat-form-field appearance="outline" class="kod">
              <mat-label i18n>Kod</mat-label>
              <mat-select name="kod" [ngModel]="kod()" (ngModelChange)="kod.set($event)">
                @for (k of kody(); track k.kod) {
                  <mat-option [value]="k.kod">{{ k.etykieta }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <button
              mat-flat-button
              type="button"
              [disabled]="!gotowe()"
              (click)="oznacz(true)"
              i18n
            >
              Dodaj kod do zaznaczonych
            </button>
            <button
              mat-stroked-button
              type="button"
              [disabled]="!gotowe()"
              (click)="oznacz(false)"
              i18n
            >
              Usuń kod z zaznaczonych
            </button>
          </div>
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Zapisy sprzedaży"
            i18n-aria-label
          >
            <table>
              <caption class="sr-only" i18n>
                Zapisy sprzedaży
              </caption>
              <thead>
                <tr>
                  <th scope="col">
                    <mat-checkbox
                      [checked]="wszystkie()"
                      [indeterminate]="zaznaczone().size > 0 && !wszystkie()"
                      (change)="zaznaczWszystkie($event.checked)"
                      aria-label="Zaznacz wszystkie"
                      i18n-aria-label
                    />
                  </th>
                  <th scope="col" i18n>Numer</th>
                  <th scope="col" i18n>Data</th>
                  <th scope="col" i18n>Kontrahent</th>
                  <th scope="col" i18n>Netto</th>
                  <th scope="col" i18n>Oznaczenia</th>
                </tr>
              </thead>
              <tbody>
                @for (z of zapisy(); track z.id) {
                  <tr>
                    <td>
                      <mat-checkbox
                        [checked]="zaznaczone().has(z.id)"
                        (change)="przelacz(z.id, $event.checked)"
                        [aria-label]="z.numer"
                      />
                    </td>
                    <td>
                      <a [routerLink]="['/vat/ewidencja', z.id]">{{ z.numer }}</a>
                    </td>
                    <td>{{ z.dataVat | data }}</td>
                    <td>{{ z.kontrahent }}</td>
                    <td>{{ z.netto | kwota }}</td>
                    <td>{{ oznaczenia(z) }}</td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="6" i18n>W tym miesiącu nie ma zapisów sprzedaży.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        <a mat-button routerLink="/vat/ewidencja" i18n>Wróć do ewidencji</a>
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
    .kod {
      flex: 1 1 320px;
      max-width: 640px;
    }
    .przewijana {
      overflow-x: auto;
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
export class VatOznaczenia implements OnInit {
  private readonly http = inject(HttpClient);

  protected miesiac = new Date().toISOString().slice(0, 7);
  private zaladowany = '';
  protected readonly kody = signal<{ kod: string; etykieta: string }[]>([]);
  protected readonly zapisy = signal<ZapisDoOznaczenia[]>([]);
  protected readonly zaznaczone = signal<ReadonlySet<string>>(new Set());
  protected readonly kod = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly wszystkie = computed(
    () => this.zapisy().length > 0 && this.zaznaczone().size === this.zapisy().length,
  );
  protected readonly gotowe = computed(
    () => this.kod() !== null && this.zaznaczone().size > 0 && !this.trwa(),
  );

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected async zaladuj(): Promise<void> {
    this.komunikat.set(null);
    this.blad.set(null);
    await this.pobierz(this.miesiac);
  }

  private async pobierz(miesiac: string): Promise<void> {
    try {
      const w = await firstValueFrom(
        this.http.get<{ kody: { kod: string; etykieta: string }[]; zapisy: ZapisDoOznaczenia[] }>(
          `${URL}/${encodeURIComponent(miesiac)}`,
        ),
      );
      this.zaladowany = miesiac;
      this.kody.set(w.kody);
      this.zapisy.set(w.zapisy);
      if (!w.kody.some((k) => k.kod === this.kod())) {
        this.kod.set(null);
      }
    } catch (e) {
      this.kody.set([]);
      this.zapisy.set([]);
      this.blad.set(mapujProblem(e, []));
    }
    this.zaznaczone.set(new Set());
  }

  protected bledyPol(b: BladZSerwera): string[] {
    return [...Object.values(b.bledyPol).flat(), ...b.bledyOgolne];
  }

  protected oznaczenia(z: ZapisDoOznaczenia): string {
    return [z.typDokumentu, ...z.kody].filter((k) => k).join(', ');
  }

  protected przelacz(id: string, zaznaczony: boolean): void {
    const nowe = new Set(this.zaznaczone());
    if (zaznaczony) {
      nowe.add(id);
    } else {
      nowe.delete(id);
    }
    this.zaznaczone.set(nowe);
  }

  protected zaznaczWszystkie(zaznaczone: boolean): void {
    this.zaznaczone.set(zaznaczone ? new Set(this.zapisy().map((z) => z.id)) : new Set());
  }

  protected async oznacz(zaznacz: boolean): Promise<void> {
    this.trwa.set(true);
    this.komunikat.set(null);
    this.blad.set(null);
    try {
      const w = await firstValueFrom(
        this.http.post<{ zmieniono: number }>(URL, {
          zapisy: [...this.zaznaczone()],
          kod: this.kod(),
          zaznacz,
        }),
      );
      await this.pobierz(this.zaladowany);
      this.komunikat.set($localize`Zmieniono zapisów: ${w.zmieniono}:liczba:.`);
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
