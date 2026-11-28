import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { KontoService } from '../../core/auth/konto.service';
import { SessionService } from '../../core/auth/session.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-potwierdz-zmiane-email',
  imports: [RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Zmiana e-maila</h1></mat-card-header>
      <mat-card-content>
        @switch (stan()) {
          @case ('trwa') {
            <p role="status" i18n>Potwierdzam zmianę…</p>
          }
          @case ('ok') {
            <p role="status" i18n>Adres e-mail został zmieniony.</p>
          }
          @default {
            <p class="blad" role="alert" i18n>Link jest nieprawidłowy lub wygasł.</p>
          }
        }
        <a mat-button routerLink="/konto" i18n>Przejdź do konta</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE,
})
export class PotwierdzZmianeEmail implements OnInit {
  private readonly konto = inject(KontoService);
  private readonly sesja = inject(SessionService);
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
      await this.konto.potwierdzZmianeEmaila(email, token);
      await this.sesja.zaladuj();
      this.stan.set('ok');
    } catch {
      this.stan.set('blad');
    }
  }
}
