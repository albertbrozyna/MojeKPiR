import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { problemZBledu } from '../../core/auth/problem';
import {
  KalendarzService,
  WpisKalendarza,
  ZrodloTerminow,
} from '../../core/kalendarz/kalendarz.service';
import { DataPipe } from '../../shared/pipes/data.pipe';

function iso(d: Date): string {
  const m = `${d.getMonth() + 1}`.padStart(2, '0');
  const dzien = `${d.getDate()}`.padStart(2, '0');
  return `${d.getFullYear()}-${m}-${dzien}`;
}

/**
 * Kalendarz terminów (ADR-057): lista wpisów z przedziału (terminy własne i ze źródeł) oraz włączanie źródeł.
 * Wpisy ze źródeł oznaczonych „Niezweryfikowane” są wyraźnie opisane — nie są terminami z przepisów.
 */
@Component({
  selector: 'mkp-kalendarz',
  imports: [
    DataPipe,
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Kalendarz</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="zakres" (ngSubmit)="odswiez()" class="zakres" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Od</mat-label>
            <input matInput type="date" formControlName="od" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Do</mat-label>
            <input matInput type="date" formControlName="do" />
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Pokaż</button>
          <a mat-button routerLink="/kalendarz/terminy" i18n>Terminy własne</a>
        </form>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Nadchodzące terminy"
          i18n-aria-label
        >
          <table>
            <thead>
              <tr>
                <th i18n>Data</th>
                <th i18n>Termin</th>
                <th i18n>Źródło</th>
              </tr>
            </thead>
            <tbody>
              @for (w of wpisy(); track $index) {
                <tr data-testid="wpis">
                  <td>{{ w.data | data }}</td>
                  <td>
                    {{ w.tytul }}
                    @if (w.opis) {
                      <div class="opis">{{ w.opis }}</div>
                    }
                  </td>
                  <td>
                    {{ w.zrodloNazwa }}
                    @if (w.status === 'Niezweryfikowane') {
                      <em class="niezweryfikowane" i18n>niezweryfikowane</em>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="3" i18n>Brak terminów w wybranym przedziale.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Źródła terminów</h2></mat-card-header>
      <mat-card-content>
        <p i18n>
          Terminy podatkowe nie są wbudowane w aplikację — wymagają weryfikacji przepisów. Źródła
          oznaczone jako niezweryfikowane służą wyłącznie demonstracji.
        </p>
        @for (z of zrodla(); track z.kod) {
          <div class="zrodlo" data-testid="zrodlo">
            <mat-checkbox [checked]="z.wlaczone" (change)="przelaczZrodlo(z, $event.checked)">{{
              z.nazwa
            }}</mat-checkbox>
            @if (z.status === 'Niezweryfikowane') {
              <em class="niezweryfikowane" i18n>niezweryfikowane</em>
            }
            @if (z.uwagi) {
              <div class="opis">{{ z.uwagi }}</div>
            }
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles:
    ':host { display: flex; flex-direction: column; gap: 16px; } .zakres { display: flex; gap: 12px; align-items: baseline; flex-wrap: wrap; } table { width: 100%; border-collapse: collapse; } th, td { text-align: left; padding: 4px 8px; vertical-align: top; } .opis { font-size: 0.85em; opacity: 0.8; } .niezweryfikowane { color: var(--mat-sys-error); } .blad { color: var(--mat-sys-error); }',
})
export class Kalendarz implements OnInit {
  private readonly api = inject(KalendarzService);

  protected readonly wpisy = signal<WpisKalendarza[]>([]);
  protected readonly zrodla = signal<ZrodloTerminow[]>([]);
  protected readonly blad = signal('');

  protected readonly zakres = new FormGroup({
    od: new FormControl(iso(new Date()), { nonNullable: true }),
    do: new FormControl(iso(new Date(Date.now() + 60 * 86_400_000)), { nonNullable: true }),
  });

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      this.zrodla.set(await this.api.zrodla());
      await this.pobierz();
    });
  }

  protected async odswiez(): Promise<void> {
    await this.wykonaj(() => this.pobierz());
  }

  protected async przelaczZrodlo(z: ZrodloTerminow, wlaczone: boolean): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.ustawZrodlo(z.kod, wlaczone);
      this.zrodla.set(await this.api.zrodla());
      await this.pobierz();
    });
  }

  private async pobierz(): Promise<void> {
    const v = this.zakres.getRawValue();
    this.wpisy.set(await this.api.widok(v.od, v.do));
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}
