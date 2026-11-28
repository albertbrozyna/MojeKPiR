import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { mapujProblem } from '../../core/ui-engine/engine';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

interface Seria {
  id: string;
  kod: string;
  nazwa: string;
  typyDokumentow: string[];
  wzorzec: string;
  reset: string;
  aktywna: boolean;
}

@Component({
  selector: 'mkp-numeracja',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Numeracja dokumentów</h1></mat-card-header>
      <mat-card-content>
        <ul>
          @for (s of serie(); track s.id) {
            <li>
              <strong>{{ s.kod }}</strong> — {{ s.nazwa }} ({{ s.typyDokumentow.join(', ') }}),
              wzorzec <code>{{ s.wzorzec }}</code>, reset: {{ s.reset }}
              @if (s.aktywna) {
                <button mat-button type="button" (click)="dezaktywuj(s)" i18n>Dezaktywuj</button>
              } @else {
                <em i18n>nieaktywna</em>
              }
              @if (podglady()[s.id]; as p) {
                <span>następny: {{ p }}</span>
              }
              <button mat-button type="button" (click)="podglad(s)" i18n>Podgląd numeru</button>
            </li>
          } @empty {
            <li i18n>Brak serii numeracji.</li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Nowa seria</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="utworz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Kod</mat-label>
            <input matInput formControlName="kod" maxlength="16" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa</mat-label>
            <input matInput formControlName="nazwa" maxlength="100" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Typy dokumentów (po przecinku)</mat-label>
            <input matInput formControlName="typy" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Wzorzec</mat-label>
            <input matInput formControlName="wzorzec" />
            <mat-hint>{{ '{NR}, {NR:000}, {MM}, {RRRR}, {RR}, {KW}' }}</mat-hint>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Reset numeracji</mat-label>
            <mat-select formControlName="reset">
              <mat-option value="brak" i18n>Brak</mat-option>
              <mat-option value="roczny" i18n>Roczny</mat-option>
              <mat-option value="miesieczny" i18n>Miesięczny</mat-option>
            </mat-select>
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Utwórz serię</button>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE + ' :host { display: flex; flex-direction: column; gap: 16px; }',
})
export class Numeracja implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly serie = signal<Seria[]>([]);
  protected readonly podglady = signal<Record<string, string>>({});
  protected readonly blad = signal('');
  protected readonly form = this.fb.group({
    kod: ['', Validators.required],
    nazwa: ['', Validators.required],
    typy: ['', Validators.required],
    wzorzec: ['', Validators.required],
    reset: ['roczny'],
  });

  ngOnInit(): Promise<void> {
    return this.wykonaj(() => this.odswiez());
  }

  protected async utworz(): Promise<void> {
    if (this.form.invalid) {
      this.blad.set($localize`Uzupełnij kod, nazwę, typy dokumentów i wzorzec.`);
      return;
    }
    const { kod, nazwa, typy, wzorzec, reset } = this.form.getRawValue();
    await this.wykonaj(async () => {
      await firstValueFrom(
        this.http.post(
          '/api/v1/serie-numeracji',
          {
            kod,
            nazwa,
            typyDokumentow: typy
              .split(',')
              .map((t) => t.trim())
              .filter((t) => t.length > 0),
            wzorzec,
            reset,
          },
          { headers: { 'Idempotency-Key': crypto.randomUUID() } },
        ),
      );
      this.form.reset({ reset: 'roczny' });
      await this.odswiez();
    });
  }

  protected async dezaktywuj(s: Seria): Promise<void> {
    await this.wykonaj(async () => {
      await firstValueFrom(this.http.post(`/api/v1/serie-numeracji/${s.id}/dezaktywuj`, {}));
      await this.odswiez();
    });
  }

  protected async podglad(s: Seria): Promise<void> {
    await this.wykonaj(async () => {
      const p = await firstValueFrom(
        this.http.get<{ numer: string }>(`/api/v1/serie-numeracji/${s.id}/nastepny-numer`),
      );
      this.podglady.update((x) => ({ ...x, [s.id]: p.numer }));
    });
  }

  private async odswiez(): Promise<void> {
    this.serie.set(await firstValueFrom(this.http.get<Seria[]>('/api/v1/serie-numeracji')));
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
  }
}
