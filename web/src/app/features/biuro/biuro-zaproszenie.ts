import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { BiuroService } from '../../core/biuro/biuro.service';
import { komunikatBledu } from './komunikat';

/** Akceptacja zaproszenia do biura z linku w e-mailu (token jednorazowy, związany z adresem e-mail zalogowanego konta). */
@Component({
  selector: 'mkp-biuro-zaproszenie',
  imports: [RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Zaproszenie do biura</h1></mat-card-header>
      <mat-card-content>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
          <a mat-button routerLink="/biuro" i18n>Wróć</a>
        } @else {
          <p i18n>Akceptowanie zaproszenia…</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: ':host { display: block; } .blad { color: var(--mat-sys-error); }',
})
export class BiuroZaproszenie implements OnInit {
  private readonly api = inject(BiuroService);
  private readonly router = inject(Router);
  private readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token');

  protected readonly blad = signal('');

  async ngOnInit(): Promise<void> {
    if (!this.token) {
      this.blad.set($localize`Brak tokenu zaproszenia w adresie.`);
      return;
    }
    try {
      const biuro = await this.api.akceptujZaproszenie(this.token);
      await this.router.navigate(['/biuro', biuro.id]);
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }
}
