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
  selector: 'mkp-zapomnialem-hasla',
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
      <mat-card-header><h1 mat-card-title i18n>Reset hasła</h1></mat-card-header>
      <mat-card-content>
        @if (wyslano()) {
          <p role="status" i18n>
            Jeśli konto istnieje, wysłaliśmy wiadomość z linkiem do ustawienia nowego hasła.
          </p>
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
            <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Wyślij link</button>
          </form>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <a mat-button routerLink="/logowanie" i18n>Wróć do logowania</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class ZapomnialemHasla {
  private readonly konto = inject(KontoService);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
  });
  protected readonly wyslano = signal(false);
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async wyslij(): Promise<void> {
    if (this.form.invalid) {
      this.blad.set($localize`Podaj poprawny e-mail.`);
      return;
    }
    this.trwa.set(true);
    this.blad.set('');
    try {
      await this.konto.zapomnialemHasla(this.form.getRawValue().email);
      this.wyslano.set(true);
    } catch (err) {
      this.blad.set(
        problemZBledu(err).status === 429
          ? $localize`Zbyt wiele prób. Spróbuj ponownie za chwilę.`
          : $localize`Nie udało się wysłać żądania. Spróbuj ponownie.`,
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
