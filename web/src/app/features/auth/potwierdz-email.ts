import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { KontoService } from '../../core/auth/konto.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-potwierdz-email',
  imports: [RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Potwierdzenie e-maila</h1></mat-card-header>
      <mat-card-content>
        @switch (stan()) {
          @case ('trwa') {
            <p role="status" i18n>Potwierdzam adres…</p>
          }
          @case ('ok') {
            <p role="status" i18n>Adres e-mail potwierdzony. Możesz się zalogować.</p>
            <a mat-flat-button routerLink="/logowanie" i18n>Zaloguj</a>
          }
          @default {
            <p class="blad" role="alert" i18n>Link jest nieprawidłowy lub wygasł.</p>
            <a mat-button routerLink="/logowanie" i18n>Wróć do logowania</a>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class PotwierdzEmail implements OnInit {
  private readonly konto = inject(KontoService);
  private readonly route = inject(ActivatedRoute);
  protected readonly stan = signal<'trwa' | 'ok' | 'blad'>('trwa');

  async ngOnInit(): Promise<void> {
    const q = this.route.snapshot.queryParamMap;
    const email = q.get('email');
    const token = q.get('token');
    if (!email || !token) {
      this.stan.set('blad');
      return;
    }
    try {
      await this.konto.potwierdzEmail(email, token);
      this.stan.set('ok');
    } catch {
      this.stan.set('blad');
    }
  }
}
