import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KontoService } from '../../core/auth/konto.service';
import { SessionService } from '../../core/auth/session.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-nowa-firma',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Nowa firma</h1></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="utworz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa firmy</mat-label>
            <input matInput formControlName="nazwa" autocomplete="organization" required />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Utwórz firmę</button>
        </form>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class NowaFirma {
  private readonly konto = inject(KontoService);
  private readonly sesja = inject(SessionService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly form = this.fb.group({
    nazwa: ['', [Validators.required, Validators.maxLength(200)]],
  });
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async utworz(): Promise<void> {
    if (this.form.invalid) {
      this.blad.set($localize`Podaj nazwę firmy (do 200 znaków).`);
      return;
    }
    this.trwa.set(true);
    this.blad.set('');
    try {
      const firma = await this.konto.utworzFirme(this.form.getRawValue().nazwa.trim());
      // Nowa firma staje się aktywna: przełączenie odświeża token, CSRF i kontekst.
      await this.sesja.przelaczFirme(firma.id);
      await this.router.navigateByUrl('/');
    } catch (err) {
      this.blad.set(
        problemZBledu(err).detail ?? $localize`Nie udało się utworzyć firmy. Spróbuj ponownie.`,
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
