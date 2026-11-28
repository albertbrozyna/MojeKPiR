import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatCardModule } from '@angular/material/card';

@Component({
  selector: 'mkp-start',
  imports: [MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Witaj w MojeKPiR</h1>
      </mat-card-header>
      <mat-card-content>
        <p i18n>Księga przychodów i rozchodów — aplikacja w przygotowaniu.</p>
      </mat-card-content>
    </mat-card>
  `,
})
export class Start {}
