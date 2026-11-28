import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { SessionService } from '../../core/auth/session.service';
import { MatCardModule } from '@angular/material/card';

@Component({
  selector: 'mkp-start',
  imports: [RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Witaj w MojeKPiR</h1>
      </mat-card-header>
      <mat-card-content>
        <p i18n>Księga przychodów i rozchodów — aplikacja w przygotowaniu.</p>
        @if (sesja.kontekst()?.firms?.length === 0) {
          <a mat-flat-button routerLink="/firma/nowa" i18n>Utwórz firmę</a>
        }
        <a mat-button routerLink="/konto" i18n>Konto</a>
        @if (!sesja.kontekst()?.mfaEnabled) {
          <a mat-button routerLink="/konto/mfa" i18n>Włącz MFA</a>
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class Start {
  protected readonly sesja = inject(SessionService);
}
