import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KontoService, Sesja } from '../../core/auth/konto.service';
import { SessionService } from '../../core/auth/session.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

@Component({
  selector: 'mkp-konto',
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
      <mat-card-header><h1 mat-card-title i18n>Konto</h1></mat-card-header>
      <mat-card-content>
        <p>{{ sesja.kontekst()?.email }}</p>
        <a mat-button routerLink="/konto/mfa" i18n>Uwierzytelnianie dwuskładnikowe</a>
        @if (komunikat()) {
          <p role="status">{{ komunikat() }}</p>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Zmiana hasła</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="hasloForm" (ngSubmit)="zmienHaslo()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Obecne hasło</mat-label>
            <input
              matInput
              type="password"
              formControlName="obecne"
              autocomplete="current-password"
              required
            />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nowe hasło</mat-label>
            <input
              matInput
              type="password"
              formControlName="nowe"
              autocomplete="new-password"
              required
            />
            <mat-hint i18n>Co najmniej 12 znaków.</mat-hint>
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Zmień hasło</button>
        </form>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Zmiana e-maila</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="emailForm" (ngSubmit)="zmienEmail()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nowy e-mail</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="email" required />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Obecne hasło</mat-label>
            <input
              matInput
              type="password"
              formControlName="haslo"
              autocomplete="current-password"
              required
            />
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Zmień e-mail</button>
        </form>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Sesje</h2></mat-card-header>
      <mat-card-content>
        <ul>
          @for (s of sesje(); track s.id) {
            <li>
              {{ s.name ?? s.device }}
              @if (s.isCurrent) {
                <strong i18n>(ta sesja)</strong>
              } @else {
                <button mat-button type="button" (click)="odwolaj(s.id)" i18n>Odwołaj</button>
              }
            </li>
          }
        </ul>
        <button mat-button type="button" (click)="odwolajWszystkie()" i18n>
          Odwołaj wszystkie sesje
        </button>
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE + ' :host { display: flex; flex-direction: column; gap: 16px; }',
})
export class Konto implements OnInit {
  protected readonly sesja = inject(SessionService);
  private readonly konto = inject(KontoService);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly hasloForm = this.fb.group({
    obecne: ['', Validators.required],
    nowe: ['', [Validators.required, Validators.minLength(12)]],
  });
  protected readonly emailForm = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    haslo: ['', Validators.required],
  });
  protected readonly sesje = signal<Sesja[]>([]);
  protected readonly komunikat = signal('');
  protected readonly blad = signal('');

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => this.sesje.set(await this.konto.sesje()));
  }

  protected async zmienHaslo(): Promise<void> {
    if (this.hasloForm.invalid) {
      this.blad.set($localize`Podaj obecne hasło i nowe (min. 12 znaków).`);
      return;
    }
    const { obecne, nowe } = this.hasloForm.getRawValue();
    await this.wykonaj(async () => {
      await this.konto.zmienHaslo(obecne, nowe);
      this.hasloForm.reset();
      this.komunikat.set($localize`Hasło zmienione.`);
    });
  }

  protected async zmienEmail(): Promise<void> {
    if (this.emailForm.invalid) {
      this.blad.set($localize`Podaj nowy e-mail i obecne hasło.`);
      return;
    }
    const { email, haslo } = this.emailForm.getRawValue();
    await this.wykonaj(async () => {
      await this.konto.zmienEmail(email, haslo);
      this.emailForm.reset();
      this.komunikat.set($localize`Wysłaliśmy link potwierdzający na nowy adres.`);
    });
  }

  protected async odwolaj(id: string): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Odwołać tę sesję?`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.konto.odwolajSesje(id);
      this.sesje.set(await this.konto.sesje());
    });
  }

  protected async odwolajWszystkie(): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Odwołać wszystkie sesje (także bieżącą)?`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.konto.odwolajWszystkie();
      this.sesje.set(await this.konto.sesje());
    });
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.blad.set('');
    this.komunikat.set('');
    try {
      await akcja();
    } catch (err) {
      // 403 step-up obsługuje interceptor (dialog + ponowienie żądania).
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 429
          ? $localize`Zbyt wiele prób. Spróbuj ponownie za chwilę.`
          : (p.detail ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}
