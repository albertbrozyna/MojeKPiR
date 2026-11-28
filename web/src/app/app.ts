import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { MatToolbarModule } from '@angular/material/toolbar';

@Component({
  imports: [RouterOutlet, MatToolbarModule],
  selector: 'mkp-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './app.scss',
  template: `
    <a class="skip-link" href="#tresc" i18n>Przejdź do treści</a>
    <mat-toolbar color="primary" role="banner">
      <span i18n>MojeKPiR</span>
    </mat-toolbar>
    <main id="tresc" tabindex="-1">
      <router-outlet />
    </main>
  `,
})
export class App {}
