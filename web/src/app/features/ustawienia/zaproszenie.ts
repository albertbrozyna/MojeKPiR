import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { AdminService } from '../../core/admin/admin.service';
import { SessionService } from '../../core/auth/session.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

/** Akceptacja/odrzucenie zaproszenia z linku e-mail (`/zaproszenie?token=…`); wymaga zalogowania. */
@Component({
  selector: 'mkp-zaproszenie',
  imports: [RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Zaproszenie do firmy</h1></mat-card-header>
      <mat-card-content>
        @if (wynik() === 'odrzucono') {
          <p role="status" i18n>Zaproszenie odrzucone.</p>
          <a mat-button routerLink="/" i18n>Strona główna</a>
        } @else {
          <p i18n>Czy chcesz dołączyć do firmy?</p>
          <button mat-flat-button type="button" (click)="akceptuj()" i18n>Akceptuj</button>
          <button mat-button type="button" (click)="odrzuc()" i18n>Odrzuć</button>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class Zaproszenie {
  private readonly api = inject(AdminService);
  private readonly sesja = inject(SessionService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly wynik = signal<'' | 'odrzucono'>('');
  protected readonly blad = signal('');

  protected async akceptuj(): Promise<void> {
    await this.wykonaj(async (token) => {
      await this.api.akceptujZaproszenie(token);
      await this.sesja.zaladuj();
      await this.router.navigateByUrl('/');
    });
  }

  protected async odrzuc(): Promise<void> {
    await this.wykonaj(async (token) => {
      await this.api.odrzucZaproszenie(token);
      this.wynik.set('odrzucono');
    });
  }

  private async wykonaj(akcja: (token: string) => Promise<void>): Promise<void> {
    const token = this.route.snapshot.queryParamMap.get('token');
    this.blad.set('');
    if (!token) {
      this.blad.set($localize`Link jest nieprawidłowy lub wygasł.`);
      return;
    }
    try {
      await akcja(token);
    } catch {
      this.blad.set($localize`Zaproszenie jest nieprawidłowe, wygasło lub jest dla innego adresu.`);
    }
  }
}
