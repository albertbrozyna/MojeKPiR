import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { toDataURL } from 'qrcode';
import { KontoService, MfaSetup } from '../../core/auth/konto.service';
import { SessionService } from '../../core/auth/session.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-mfa',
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
      <mat-card-header
        ><h1 mat-card-title i18n>Uwierzytelnianie dwuskładnikowe</h1></mat-card-header
      >
      <mat-card-content>
        @if (kody().length > 0) {
          <p role="status" i18n>
            MFA włączone. Zapisz kody odzyskiwania — każdy działa jednorazowo i nie zostanie
            pokazany ponownie.
          </p>
          <ul>
            @for (k of kody(); track k) {
              <li>
                <code>{{ k }}</code>
              </li>
            }
          </ul>
          <a mat-flat-button routerLink="/" i18n>Gotowe</a>
        } @else if (sesja.kontekst()?.mfaEnabled) {
          <p i18n>MFA jest już włączone na tym koncie.</p>
          <a mat-button routerLink="/" i18n>Wróć</a>
        } @else if (setup(); as s) {
          <p i18n>Zeskanuj kod w aplikacji uwierzytelniającej, a następnie wpisz podany kod.</p>
          @if (qr()) {
            <img class="qr" [src]="qr()" alt="Kod QR do konfiguracji MFA" i18n-alt />
          }
          <p i18n>
            Albo wpisz ręcznie klucz: <code>{{ s.secret }}</code>
          </p>
          <form [formGroup]="form" (ngSubmit)="potwierdz()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label i18n>Kod z aplikacji</mat-label>
              <input matInput formControlName="kod" autocomplete="one-time-code" required />
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Włącz MFA</button>
          </form>
        } @else {
          <button mat-flat-button type="button" [disabled]="trwa()" (click)="rozpocznij()" i18n>
            Skonfiguruj MFA
          </button>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class Mfa {
  protected readonly sesja = inject(SessionService);
  private readonly konto = inject(KontoService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly form = this.fb.group({ kod: ['', Validators.required] });
  protected readonly setup = signal<MfaSetup | null>(null);
  protected readonly qr = signal('');
  protected readonly kody = signal<string[]>([]);
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async rozpocznij(): Promise<void> {
    await this.wykonaj(async () => {
      const s = await this.konto.rozpocznijMfa();
      this.qr.set(await toDataURL(s.otpAuthUri, { margin: 1, width: 200 }));
      this.setup.set(s);
    });
  }

  protected async potwierdz(): Promise<void> {
    if (this.form.invalid) {
      return;
    }
    await this.wykonaj(async () => {
      const wynik = await this.konto.potwierdzMfa(this.form.getRawValue().kod.trim());
      this.kody.set(wynik.recoveryCodes);
      this.setup.set(null);
      await this.sesja.zaladuj();
    });
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      // 403 step-up obsługuje interceptor (dialog + ponowienie); tu tylko pozostałe błędy.
      this.blad.set(
        problemZBledu(err).status === 429
          ? $localize`Zbyt wiele prób. Spróbuj ponownie za chwilę.`
          : $localize`Operacja nie powiodła się. Sprawdź kod i spróbuj ponownie.`,
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
