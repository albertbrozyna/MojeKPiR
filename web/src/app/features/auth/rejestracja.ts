import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KontoService } from '../../core/auth/konto.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-rejestracja',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Rejestracja</h1></mat-card-header>
      <mat-card-content>
        @if (wyslano()) {
          <p role="status" i18n>
            Jeśli adres może zostać zarejestrowany, wysłaliśmy na niego wiadomość z linkiem
            potwierdzającym.
          </p>
          <a mat-button routerLink="/logowanie" i18n>Przejdź do logowania</a>
        } @else {
          <form [formGroup]="form" (ngSubmit)="wyslij()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label i18n>E-mail</mat-label>
              <input
                matInput
                type="email"
                formControlName="email"
                autocomplete="username"
                required
              />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Hasło</mat-label>
              <input
                matInput
                type="password"
                formControlName="haslo"
                autocomplete="new-password"
                required
              />
              <mat-hint i18n>Co najmniej 12 znaków.</mat-hint>
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Zarejestruj</button>
            <a mat-button routerLink="/logowanie" i18n>Mam już konto</a>
          </form>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class Rejestracja {
  private readonly konto = inject(KontoService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    haslo: ['', [Validators.required, Validators.minLength(12)]],
  });
  protected readonly wyslano = signal(false);
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async wyslij(): Promise<void> {
    if (this.form.invalid) {
      this.blad.set($localize`Podaj poprawny e-mail i hasło (min. 12 znaków).`);
      return;
    }
    this.trwa.set(true);
    this.blad.set('');
    try {
      const { email, haslo } = this.form.getRawValue();
      await this.konto.zarejestruj(email, haslo);
      // Anty-enumeracja: ta sama odpowiedź niezależnie od istnienia konta.
      this.wyslano.set(true);
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 429
          ? $localize`Zbyt wiele prób. Spróbuj ponownie za chwilę.`
          : p.status === 400 || p.status === 422
            ? (p.detail ?? $localize`Hasło nie spełnia wymagań.`)
            : $localize`Rejestracja nie powiodła się. Spróbuj ponownie.`,
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
