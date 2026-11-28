import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { SessionService } from '../../core/auth/session.service';
import { problemZBledu } from '../../core/auth/problem';

@Component({
  selector: 'mkp-login',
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
      <mat-card-header>
        <h1 mat-card-title i18n>Logowanie</h1>
      </mat-card-header>
      <mat-card-content>
        @if (mfaToken() === null) {
          <form [formGroup]="hasloForm" (ngSubmit)="zaloguj()" novalidate>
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
                autocomplete="current-password"
                required
              />
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Zaloguj</button>
            <a mat-button routerLink="/nie-pamietam-hasla" i18n>Nie pamiętam hasła</a>
            <a mat-button routerLink="/rejestracja" i18n>Załóż konto</a>
          </form>
        } @else {
          <form [formGroup]="mfaForm" (ngSubmit)="zalogujMfa()" novalidate>
            <p i18n>Podaj kod z aplikacji uwierzytelniającej lub kod odzyskiwania.</p>
            <mat-form-field appearance="outline">
              <mat-label i18n>Kod</mat-label>
              <input matInput formControlName="kod" autocomplete="one-time-code" required />
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Potwierdź</button>
          </form>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    form {
      display: flex;
      flex-direction: column;
      gap: 8px;
      max-width: 360px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class Login {
  private readonly sesja = inject(SessionService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly hasloForm = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    haslo: ['', Validators.required],
  });
  protected readonly mfaForm = this.fb.group({ kod: ['', Validators.required] });
  protected readonly mfaToken = signal<string | null>(null);
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async zaloguj(): Promise<void> {
    if (this.hasloForm.invalid) {
      this.blad.set($localize`Podaj poprawny e-mail i hasło.`);
      return;
    }
    const { email, haslo } = this.hasloForm.getRawValue();
    await this.wykonaj(async () => {
      const wynik = await this.sesja.zaloguj(email, haslo);
      if (wynik.authenticated) {
        await this.wroc();
      } else {
        this.mfaToken.set(wynik.mfaToken);
      }
    });
  }

  protected async zalogujMfa(): Promise<void> {
    const token = this.mfaToken();
    if (token === null || this.mfaForm.invalid) {
      return;
    }
    await this.wykonaj(async () => {
      await this.sesja.zalogujMfa(token, this.mfaForm.getRawValue().kod.trim());
      await this.wroc();
    });
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      // Anty-enumeracja: komunikat zależy od statusu, nie od przyczyny (konto/hasło).
      const status = problemZBledu(err).status;
      this.blad.set(
        status === 429
          ? $localize`Zbyt wiele prób. Spróbuj ponownie za chwilę.`
          : $localize`Logowanie nie powiodło się. Sprawdź dane i spróbuj ponownie.`,
      );
    } finally {
      this.trwa.set(false);
    }
  }

  private async wroc(): Promise<void> {
    const powrot = this.route.snapshot.queryParamMap.get('powrot');
    // Tylko ścieżki względne w obrębie aplikacji (brak open redirect).
    await this.router.navigateByUrl(
      powrot?.startsWith('/') && !powrot.startsWith('//') ? powrot : '/',
    );
  }
}
