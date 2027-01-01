import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import {
  Autoksiegowanie,
  AutoksiegowanieService,
  StatusAutoksiegowania,
} from '../../core/kpir/autoksiegowanie.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';

export function etykietaStatusuAutoksiegowania(status: StatusAutoksiegowania | string): string {
  switch (status) {
    case 'WpisUtworzony':
      return $localize`Wpis utworzony`;
    case 'Pominiety':
      return $localize`Pominięty`;
    case 'Odrzucony':
      return $localize`Odrzucony`;
    default:
      return status;
  }
}

/** Rejestr auto-księgowania dokumentów do KPiR (ADR-074): filtr statusu i ręczne ponowienie odrzuconych wpisów. */
@Component({
  selector: 'mkp-kpir-autoksiegowanie',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Auto-księgowanie</h1></mat-card-header>
      <mat-card-content>
        <form class="filtr" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Status</mat-label>
            <mat-select name="status" [(ngModel)]="filtr">
              <mat-option value="" i18n>Wszystkie</mat-option>
              @for (s of statusy; track s) {
                <mat-option [value]="s">{{ etykieta(s) }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>Pokaż</button>
        </form>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Rejestr auto-księgowania"
          i18n-aria-label
        >
          <table>
            <caption class="sr-only" i18n>
              Rejestr auto-księgowania
            </caption>
            <thead>
              <tr>
                <th scope="col" i18n>Data zdarzenia</th>
                <th scope="col" i18n>Dokument</th>
                <th scope="col" i18n>Reguła</th>
                <th scope="col" i18n>Status</th>
                <th scope="col" i18n>Powód</th>
                <th scope="col" i18n>Próby</th>
                <th scope="col" i18n>Zmieniono</th>
                <th scope="col" i18n>Operacje</th>
              </tr>
            </thead>
            <tbody>
              @for (w of wpisy(); track w.id) {
                <tr>
                  <td>{{ w.dataZdarzenia }}</td>
                  <td>
                    @if (w.linkDokumentu) {
                      <a [routerLink]="w.linkDokumentu">{{ w.dokument }}</a>
                    }
                  </td>
                  <td>{{ w.regula }}</td>
                  <td>{{ etykieta(w.status) }}</td>
                  <td>{{ w.powod ?? w.kodPowodu }}</td>
                  <td>{{ w.liczbaProb }}</td>
                  <td>{{ w.zmienionoO }}</td>
                  <td class="operacje">
                    @if (w.link) {
                      <a mat-button [routerLink]="w.link" i18n>Zapis</a>
                    }
                    @if (w.status === 'Odrzucony') {
                      <button mat-button type="button" [disabled]="trwa()" (click)="ponow(w)" i18n>
                        Ponów
                      </button>
                    }
                    @if (w.wyborMetodyKasowej) {
                      <button mat-button type="button" [disabled]="trwa()" (click)="zmienMetode(w)">
                        @if (w.bezMetodyKasowej) {
                          <ng-container i18n>Księguj w dniu zapłaty</ng-container>
                        } @else {
                          <ng-container i18n>Księguj od razu</ng-container>
                        }
                      </button>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="8" i18n>Brak wpisów.</td>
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
    .filtr {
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
export class KpirAutoksiegowanie implements OnInit {
  private readonly api = inject(AutoksiegowanieService);

  protected readonly statusy: StatusAutoksiegowania[] = ['WpisUtworzony', 'Pominiety', 'Odrzucony'];
  protected filtr: StatusAutoksiegowania | '' = '';
  protected readonly wpisy = signal<Autoksiegowanie[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected etykieta(status: string): string {
    return etykietaStatusuAutoksiegowania(status);
  }

  protected async zaladuj(): Promise<void> {
    this.blad.set(null);
    try {
      this.wpisy.set(await this.api.lista(this.filtr));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected ponow(w: Autoksiegowanie): Promise<void> {
    return this.wykonaj(() => this.api.ponow(w.id), $localize`Ponowiono auto-księgowanie.`);
  }

  /** Dokument z podmiotem powiązanym, z raju podatkowego albo sprzedaż środka trwałego nie podlega metodzie kasowej. */
  protected zmienMetode(w: Autoksiegowanie): Promise<void> {
    return this.wykonaj(
      () => this.api.ustawMetodeKasowa(w.id, w.bezMetodyKasowej),
      w.bezMetodyKasowej
        ? $localize`Dokument zostanie zapisany w dniu zapłaty.`
        : $localize`Dokument zapisano z pominięciem metody kasowej.`,
    );
  }

  private async wykonaj(akcja: () => Promise<unknown>, komunikat: string): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await akcja();
      this.komunikat.set(komunikat);
      this.wpisy.set(await this.api.lista(this.filtr));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
