import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { SpisPodsumowanie, SpisyService } from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { etykietaStatusuSpisu } from './spis-formularz';

/** Spisy z natury roku (§ 20 rozporządzenia): lista z wartością i statusem, przejście do formularza spisu i rozliczenia roku. */
@Component({
  selector: 'mkp-kpir-spisy',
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
      <mat-card-header><h1 mat-card-title i18n>Spisy z natury</h1></mat-card-header>
      <mat-card-content>
        <form class="pasek" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" name="rok" [(ngModel)]="rok" min="2000" max="2200" />
          </mat-form-field>
          <button mat-stroked-button type="submit" i18n>Pokaż</button>
          <a mat-flat-button routerLink="/kpir/spisy/nowy" i18n>Nowy spis</a>
          <a mat-stroked-button routerLink="/kpir/rok" i18n>Dochód roczny i zamknięcie roku</a>
        </form>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Spisy z natury"
          i18n-aria-label
        >
          <table>
            <caption class="sr-only" i18n>
              Spisy z natury
            </caption>
            <thead>
              <tr>
                <th scope="col" i18n>Data spisu</th>
                <th scope="col" i18n>Przyczyna</th>
                <th scope="col" i18n>Status</th>
                <th scope="col" i18n>Pozycje</th>
                <th scope="col" i18n>Wartość</th>
                <th scope="col" i18n>W księdze</th>
              </tr>
            </thead>
            <tbody>
              @for (s of spisy(); track s.id) {
                <tr>
                  <td>
                    <a [routerLink]="['/kpir/spisy', s.id]">{{ s.dataSpisu }}</a>
                  </td>
                  <td>{{ s.przyczynaEtykieta }}</td>
                  <td>{{ status(s) }}</td>
                  <td>{{ s.liczbaPozycji }}</td>
                  <td>{{ s.wartoscSpisu }}</td>
                  <td>
                    @if (s.wpisKpirId) {
                      <a [routerLink]="['/kpir/zapis', s.wpisKpirId]" i18n>Zapis</a>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="6" i18n>Brak spisów w wybranym roku.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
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
    td,
    th {
      text-align: left;
      padding: 4px 8px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class KpirSpisy implements OnInit {
  private readonly api = inject(SpisyService);

  protected rok = new Date().getFullYear();
  protected readonly spisy = signal<SpisPodsumowanie[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected status(s: SpisPodsumowanie): string {
    return etykietaStatusuSpisu(s.status);
  }

  protected async zaladuj(): Promise<void> {
    this.blad.set(null);
    try {
      this.spisy.set(await this.api.lista(this.rok));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
