import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KontoService } from '../../core/auth/konto.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-reset-hasla',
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
      <mat-card-header><h1 mat-card-title i18n>Nowe hasło</h1></mat-card-header>
      <mat-card-content>
        @if (gotowe()) {
          <p role="status" i18n>Hasło zmienione. Zaloguj się nowym hasłem.</p>
          <a mat-flat-button routerLink="/logowanie" i18n>Zaloguj</a>
        } @else {
          <form [formGroup]="form" (ngSubmit)="wyslij()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label i18n>Nowe hasło</mat-label>
              <input
                matInput
                type="password"
                formControlName="haslo"
                autocomplete="new-password"
                required
              />
              <mat-hint i18n>Co najmniej 12 znaków.</mat-hint>
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Ustaw hasło</button>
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
export class ResetHasla {
  private readonly konto = inject(KontoService);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    haslo: ['', [Validators.required, Validators.minLength(12)]],
  });
  protected readonly gotowe = signal(false);
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async wyslij(): Promise<void> {
    const q = this.route.snapshot.queryParamMap;
    const email = q.get('email');
    const token = q.get('token');
    if (!email || !token) {
      this.blad.set($localize`Link jest nieprawidłowy lub wygasł.`);
      return;
    }
    if (this.form.invalid) {
      this.blad.set($localize`Hasło musi mieć co najmniej 12 znaków.`);
      return;
    }
    this.trwa.set(true);
    this.blad.set('');
    try {
      await this.konto.resetujHaslo(email, token, this.form.getRawValue().haslo);
      this.gotowe.set(true);
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 429
          ? $localize`Zbyt wiele prób. Spróbuj ponownie za chwilę.`
          : (p.detail ?? $localize`Nie udało się zmienić hasła. Link mógł wygasnąć.`),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
