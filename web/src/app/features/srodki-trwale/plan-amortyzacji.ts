import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import {
  PlanAmortyzacjiRoku,
  SrodkiTrwaleService,
} from '../../core/srodki-trwale/srodki-trwale.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';

/** Plan amortyzacji roku: odpisy wszystkich środków w rozbiciu na miesiące (wg miesiąca księgowania). */
@Component({
  selector: 'mkp-plan-amortyzacji',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Plan amortyzacji roku</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <mat-form-field>
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" [ngModel]="rok()" (ngModelChange)="rok.set(+$event)" />
          </mat-form-field>
          <button mat-flat-button type="button" (click)="zaladuj()" i18n>Pokaż</button>
          <a mat-button routerLink="/srodki-trwale" i18n>Wróć do ewidencji</a>
        </div>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (plan(); as p) {
          <div class="przewijanie">
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Środek</th>
                  @for (m of miesiace; track m) {
                    <th scope="col">{{ m }}</th>
                  }
                  <th scope="col" i18n>Razem</th>
                </tr>
              </thead>
              <tbody>
                @for (poz of p.pozycje; track poz.id) {
                  <tr>
                    <th scope="row">
                      <a [routerLink]="['/srodki-trwale', poz.id]">
                        {{ poz.numerInwentarzowy }} {{ poz.nazwa }}
                      </a>
                    </th>
                    @for (k of poz.miesiace; track $index) {
                      <td>{{ k }}</td>
                    }
                    <td>{{ poz.suma }}</td>
                  </tr>
                }
              </tbody>
              <tfoot>
                <tr>
                  <th scope="row" i18n>Razem</th>
                  @for (k of p.razem; track $index) {
                    <td>{{ k }}</td>
                  }
                  <td>{{ p.suma }}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .przewijanie {
      overflow-x: auto;
    }
    td {
      text-align: right;
      padding: 2px 8px;
    }
    th {
      padding: 2px 8px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PlanAmortyzacji implements OnInit {
  private readonly api = inject(SrodkiTrwaleService);
  protected readonly rok = signal(new Date().getFullYear());
  protected readonly plan = signal<PlanAmortyzacjiRoku | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly miesiace = Array.from({ length: 12 }, (_, i) => i + 1);

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected async zaladuj(): Promise<void> {
    this.blad.set(null);
    try {
      this.plan.set(await this.api.planRoku(this.rok()));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
