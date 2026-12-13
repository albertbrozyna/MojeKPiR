import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';
import { problemZBledu } from '../../core/auth/problem';
import {
  Czestotliwosc,
  KalendarzService,
  Przesuniecie,
  TerminWlasny,
} from '../../core/kalendarz/kalendarz.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { PotwierdzenieDialog } from '../../shared/ui/potwierdzenie-dialog';
import { DataPipe } from '../../shared/pipes/data.pipe';

const CZESTOTLIWOSCI: { kod: Czestotliwosc; nazwa: string }[] = [
  { kod: 'Brak', nazwa: $localize`Jednorazowo` },
  { kod: 'Dziennie', nazwa: $localize`Codziennie` },
  { kod: 'Tygodniowo', nazwa: $localize`Co tydzień` },
  { kod: 'Miesiecznie', nazwa: $localize`Co miesiąc` },
  { kod: 'Rocznie', nazwa: $localize`Co rok` },
];

const PRZESUNIECIA: { kod: Przesuniecie; nazwa: string }[] = [
  { kod: 'Brak', nazwa: $localize`Bez przesuwania` },
  { kod: 'Nastepny', nazwa: $localize`Na następny dzień roboczy` },
  { kod: 'Poprzedni', nazwa: $localize`Na poprzedni dzień roboczy` },
];

/** Przypomnienia wpisane jako liczby dni oddzielone przecinkami lub spacjami (np. „7, 1”). */
export function parsujDni(tekst: string): number[] {
  return tekst
    .split(/[\s,;]+/)
    .filter((t) => t.length > 0)
    .map(Number)
    .filter((n) => Number.isInteger(n));
}

/** Terminy własne firmy (ADR-057): tworzenie, edycja, oznaczanie jako wykonane i usuwanie. Reguły i uprawnienia egzekwuje serwer. */
@Component({
  selector: 'mkp-terminy-wlasne',
  imports: [
    DataPipe,
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Terminy własne</h1></mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/kalendarz" i18n>Wróć do kalendarza</a>
        <ul>
          @for (t of terminy(); track t.id) {
            <li data-testid="termin">
              <strong>{{ t.tytul }}</strong> {{ t.data | data }}
              @if (t.czestotliwosc !== 'Brak') {
                <em>({{ t.czestotliwosc }})</em>
              }
              @if (t.ukonczony) {
                <em i18n>wykonany</em>
              }
              @if (!t.aktywny) {
                <em i18n>wyłączony</em>
              }
              <button mat-button type="button" (click)="edytuj(t)" i18n>Edytuj</button>
              @if (t.czestotliwosc === 'Brak' && !t.ukonczony) {
                <button mat-button type="button" (click)="ukoncz(t)" i18n>Wykonany</button>
              }
              <button mat-button type="button" (click)="usun(t)" i18n>Usuń</button>
            </li>
          } @empty {
            <li i18n>Brak terminów własnych.</li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header>
        <h2 mat-card-title>
          @if (edytowany(); as e) {
            <ng-container i18n>Edycja terminu:</ng-container> {{ e.tytul }}
          } @else {
            <ng-container i18n>Nowy termin</ng-container>
          }
        </h2>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Tytuł</mat-label>
            <input matInput formControlName="tytul" maxlength="120" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Data</mat-label>
            <input matInput type="date" formControlName="data" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Powtarzanie</mat-label>
            <mat-select formControlName="czestotliwosc">
              @for (c of czestotliwosci; track c.kod) {
                <mat-option [value]="c.kod">{{ c.nazwa }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          @if (form.controls.czestotliwosc.value !== 'Brak') {
            <mat-form-field appearance="outline">
              <mat-label i18n>Co ile okresów</mat-label>
              <input matInput type="number" min="1" max="366" formControlName="interwal" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Powtarzaj do (opcjonalnie)</mat-label>
              <input matInput type="date" formControlName="powtarzajDo" />
            </mat-form-field>
          }
          <mat-form-field appearance="outline">
            <mat-label i18n>Dzień wolny od pracy</mat-label>
            <mat-select formControlName="przesuniecie">
              @for (p of przesuniecia; track p.kod) {
                <mat-option [value]="p.kod">{{ p.nazwa }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Przypomnij dni wcześniej (np. 7, 1)</mat-label>
            <input matInput formControlName="przypomnienia" />
          </mat-form-field>
          <mat-checkbox formControlName="aktywny" i18n>Aktywny</mat-checkbox>
          <button mat-flat-button type="submit" [disabled]="form.invalid" i18n>Zapisz</button>
          @if (edytowany()) {
            <button mat-button type="button" (click)="anuluj()" i18n>Anuluj edycję</button>
          }
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE + ' :host { display: flex; flex-direction: column; gap: 16px; }',
})
export class TerminyWlasne implements OnInit {
  private readonly api = inject(KalendarzService);
  private readonly dialog = inject(MatDialog);

  protected readonly czestotliwosci = CZESTOTLIWOSCI;
  protected readonly przesuniecia = PRZESUNIECIA;
  protected readonly terminy = signal<TerminWlasny[]>([]);
  protected readonly edytowany = signal<TerminWlasny | null>(null);
  protected readonly blad = signal('');

  protected readonly form = new FormGroup({
    tytul: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    data: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    czestotliwosc: new FormControl<Czestotliwosc>('Brak', { nonNullable: true }),
    interwal: new FormControl(1, {
      nonNullable: true,
      validators: [Validators.min(1), Validators.max(366)],
    }),
    powtarzajDo: new FormControl('', { nonNullable: true }),
    przesuniecie: new FormControl<Przesuniecie>('Brak', { nonNullable: true }),
    przypomnienia: new FormControl('7, 1', { nonNullable: true }),
    aktywny: new FormControl(true, { nonNullable: true }),
  });

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => this.terminy.set(await this.api.terminy()));
  }

  protected edytuj(t: TerminWlasny): void {
    this.edytowany.set(t);
    this.form.patchValue({
      tytul: t.tytul,
      data: t.data,
      czestotliwosc: t.czestotliwosc,
      interwal: t.interwal,
      powtarzajDo: t.powtarzajDo ?? '',
      przesuniecie: t.przesuniecie,
      przypomnienia: t.przypomnijDniWczesniej.join(', '),
      aktywny: t.aktywny,
    });
  }

  protected anuluj(): void {
    this.edytowany.set(null);
    this.form.reset({
      tytul: '',
      data: '',
      czestotliwosc: 'Brak',
      interwal: 1,
      powtarzajDo: '',
      przesuniecie: 'Brak',
      przypomnienia: '7, 1',
      aktywny: true,
    });
  }

  protected async zapisz(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const cykliczny = v.czestotliwosc !== 'Brak';
    const dane = {
      tytul: v.tytul.trim(),
      data: v.data,
      czestotliwosc: v.czestotliwosc,
      interwal: cykliczny ? v.interwal : 1,
      powtarzajDo: cykliczny && v.powtarzajDo ? v.powtarzajDo : null,
      przesuniecie: v.przesuniecie,
      przypomnijDniWczesniej: parsujDni(v.przypomnienia),
      aktywny: v.aktywny,
    };
    const e = this.edytowany();
    await this.wykonaj(async () => {
      if (e) {
        await this.api.zmien(e.id, dane);
      } else {
        await this.api.utworz(dane);
      }
      this.anuluj();
      this.terminy.set(await this.api.terminy());
    });
  }

  protected async ukoncz(t: TerminWlasny): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.ukoncz(t.id);
      this.terminy.set(await this.api.terminy());
    });
  }

  protected async usun(t: TerminWlasny): Promise<void> {
    const ok = await firstValueFrom(
      this.dialog
        .open(PotwierdzenieDialog, { data: { komunikat: $localize`Usunąć termin „${t.tytul}”?` } })
        .afterClosed(),
    );
    if (ok !== true) {
      return;
    }
    await this.wykonaj(async () => {
      await this.api.usun(t.id);
      this.terminy.set(await this.api.terminy());
    });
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
