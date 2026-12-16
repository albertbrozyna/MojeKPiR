import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KpirService, OkresKpir, StatusOkresu } from '../../core/kpir/kpir.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

export function etykietaStatusu(status: StatusOkresu): string {
  switch (status) {
    case 'Otwarty':
      return $localize`Otwarty`;
    case 'Zamkniety':
      return $localize`Zamknięty`;
    case 'Zablokowany':
      return $localize`Zablokowany`;
    default:
      return status;
  }
}

export function okresRrrrMm(rok: number, miesiac: number): string {
  return `${String(rok).padStart(4, '0')}-${String(miesiac).padStart(2, '0')}`;
}

/** Okresy księgi roku: zamykanie, blokowanie i odblokowanie miesięcy (odblokowanie: uzasadnienie + step-up); link do podsumowania miesiąca. */
@Component({
  selector: 'mkp-kpir-okresy',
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
      <mat-card-header><h1 mat-card-title i18n>Okresy księgi</h1></mat-card-header>
      <mat-card-content>
        <form class="rok" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" name="rok" [(ngModel)]="rok" min="2000" max="2200" />
          </mat-form-field>
          <button mat-stroked-button type="submit" i18n>Pokaż</button>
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
          aria-label="Okresy księgi"
          i18n-aria-label
        >
          <table>
            <caption class="sr-only" i18n>
              Okresy księgi
            </caption>
            <thead>
              <tr>
                <th scope="col" i18n>Miesiąc</th>
                <th scope="col" i18n>Status</th>
                <th scope="col" i18n>Bufor</th>
                <th scope="col" i18n>Zaksięgowane</th>
                <th scope="col" i18n>Uzasadnienie</th>
                <th scope="col" i18n>Operacje</th>
              </tr>
            </thead>
            <tbody>
              @for (o of okresy(); track o.miesiac) {
                <tr>
                  <td>{{ okres(o) }}</td>
                  <td>{{ status(o) }}</td>
                  <td>{{ o.robocze }}</td>
                  <td>{{ o.zaksiegowane }}</td>
                  <td>{{ o.uzasadnienie }}</td>
                  <td class="operacje">
                    <a mat-button [routerLink]="['/kpir/podsumowanie', okres(o)]" i18n
                      >Podsumowanie</a
                    >
                    @if (o.status === 'Otwarty') {
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="zamknij(o)"
                        i18n
                      >
                        Zamknij
                      </button>
                    }
                    @if (o.status === 'Zamkniety') {
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="zablokuj(o)"
                        i18n
                      >
                        Zablokuj
                      </button>
                    }
                    @if (o.status !== 'Otwarty') {
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="odblokowywany.set(o.miesiac)"
                        i18n
                      >
                        Odblokuj…
                      </button>
                    }
                  </td>
                </tr>
                @if (odblokowywany() === o.miesiac) {
                  <tr>
                    <td colspan="6">
                      <form class="odblokuj" (ngSubmit)="odblokuj(o)">
                        <mat-form-field appearance="outline">
                          <mat-label i18n>Uzasadnienie odblokowania</mat-label>
                          <input
                            matInput
                            name="uzasadnienie"
                            maxlength="500"
                            required
                            [(ngModel)]="uzasadnienie"
                          />
                        </mat-form-field>
                        <button
                          mat-flat-button
                          type="submit"
                          [disabled]="trwa() || uzasadnienie.trim().length === 0"
                          i18n
                        >
                          Odblokuj okres
                        </button>
                        <button mat-button type="button" (click)="odblokowywany.set(null)" i18n>
                          Anuluj
                        </button>
                      </form>
                    </td>
                  </tr>
                }
              }
            </tbody>
          </table>
        </div>
        <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .rok,
    .odblokuj {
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
export class KpirOkresy implements OnInit {
  private readonly kpir = inject(KpirService);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected rok = new Date().getFullYear();
  protected uzasadnienie = '';
  protected readonly okresy = signal<OkresKpir[]>([]);
  protected readonly odblokowywany = signal<number | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected okres(o: OkresKpir): string {
    return okresRrrrMm(o.rok, o.miesiac);
  }

  protected status(o: OkresKpir): string {
    return etykietaStatusu(o.status);
  }

  protected async zaladuj(): Promise<void> {
    this.blad.set(null);
    this.odblokowywany.set(null);
    try {
      this.okresy.set(await this.kpir.okresy(this.rok));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zamknij(o: OkresKpir): Promise<void> {
    const okres = this.okres(o);
    if (await this.potwierdzenie.zapytaj($localize`Zamknąć okres ${okres} księgi`)) {
      await this.wykonaj(
        () => this.kpir.zamknijOkres(o.rok, o.miesiac),
        $localize`Okres zamknięty.`,
      );
    }
  }

  protected async zablokuj(o: OkresKpir): Promise<void> {
    const okres = this.okres(o);
    if (await this.potwierdzenie.zapytaj($localize`Zablokować okres ${okres} księgi`)) {
      await this.wykonaj(
        () => this.kpir.zablokujOkres(o.rok, o.miesiac),
        $localize`Okres zablokowany.`,
      );
    }
  }

  protected async odblokuj(o: OkresKpir): Promise<void> {
    await this.wykonaj(
      () => this.kpir.odblokujOkres(o.rok, o.miesiac, this.uzasadnienie.trim()),
      $localize`Okres odblokowany.`,
    );
    if (this.blad() === null) {
      this.uzasadnienie = '';
    }
  }

  private async wykonaj(operacja: () => Promise<OkresKpir>, sukces: string): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
      this.komunikat.set(sukces);
      this.okresy.set(await this.kpir.okresy(this.rok));
      this.odblokowywany.set(null);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
