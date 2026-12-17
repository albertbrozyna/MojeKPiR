import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import {
  DochodRoczny,
  SpisyService,
  ZamkniecieRoku,
  czyPoprawnaLiczba,
  liczbaJakoTekst,
} from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/** Ostrzeżenia dochodu rocznego (brak spisu początkowego/końcowego) jako komunikaty do wyświetlenia. */
export function ostrzezeniaDochodu(d: DochodRoczny): string[] {
  const o: string[] = [];
  if (d.brakSpisuPoczatkowego) {
    o.push(
      $localize`Brak zatwierdzonego spisu na początek roku — remanent początkowy przyjęto jako 0.`,
    );
  }
  if (d.brakSpisuKoncowego) {
    o.push($localize`Brak zatwierdzonego spisu na koniec roku — remanent końcowy przyjęto jako 0.`);
  }
  return o;
}

/** Dochód roczny (objaśnienie 22 wzoru księgi) i zamknięcie roku księgi. */
@Component({
  selector: 'mkp-kpir-rok',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header
        ><h1 mat-card-title i18n>Dochód roczny i zamknięcie roku</h1></mat-card-header
      >
      <mat-card-content>
        <form class="pasek" (ngSubmit)="oblicz()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" name="rok" [(ngModel)]="rok" min="2000" max="2200" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Wynagrodzenia w naturze</mat-label>
            <input matInput name="natura" inputmode="decimal" [(ngModel)]="natura" />
          </mat-form-field>
          <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>Oblicz dochód</button>
        </form>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @for (o of ostrzezenia(); track o) {
          <p class="ostrzezenie" role="status">{{ o }}</p>
        }
        @if (dochod(); as d) {
          <table>
            <caption class="sr-only" i18n>
              Dochód roczny
            </caption>
            <tbody>
              <tr>
                <th scope="row" i18n>Liczba zapisów</th>
                <td>{{ d.liczbaZapisow }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Przychód</th>
                <td>{{ d.przychod }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Remanent początkowy</th>
                <td>{{ d.remanentPoczatkowy.wartosc }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Zakup towarów</th>
                <td>{{ d.zakupTowarow }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Koszty uboczne</th>
                <td>{{ d.kosztyUboczne }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Remanent końcowy</th>
                <td>{{ d.remanentKoncowy.wartosc }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Wydatki</th>
                <td>{{ d.wydatki }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Wynagrodzenia w naturze</th>
                <td>{{ d.wynagrodzeniaWNaturze }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Koszty uzyskania przychodu</th>
                <td>{{ d.kosztyUzyskaniaPrzychodu }}</td>
              </tr>
              <tr>
                <th scope="row" i18n>Dochód</th>
                <td>
                  <strong>{{ d.dochod }}</strong>
                </td>
              </tr>
            </tbody>
          </table>
        }
        <h2 i18n>Zamknięcie roku</h2>
        <p i18n>Zamknięcie zamyka wszystkie miesiące roku księgi i wylicza dochód roczny.</p>
        <mat-checkbox name="bezSpisu" [(ngModel)]="bezSpisu" i18n
          >Zamknij bez spisu z natury</mat-checkbox
        >
        <div class="pasek">
          <button mat-flat-button type="button" [disabled]="trwa()" (click)="zamknij()" i18n>
            Zamknij rok
          </button>
          <a mat-button routerLink="/kpir/spisy" i18n>Spisy z natury</a>
          <a mat-button routerLink="/kpir/jpk" i18n>JPK_PKPIR</a>
          <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
        </div>
        @if (zamkniecie(); as z) {
          <ul>
            @for (o of z.okresy; track o.miesiac) {
              <li>{{ o.rok }}-{{ o.miesiac < 10 ? '0' : '' }}{{ o.miesiac }}: {{ o.status }}</li>
            }
          </ul>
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
export class KpirRok {
  private readonly api = inject(SpisyService);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected rok = new Date().getFullYear();
  protected natura = '';
  protected bezSpisu = false;
  protected readonly dochod = signal<DochodRoczny | null>(null);
  protected readonly zamkniecie = signal<ZamkniecieRoku | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  protected ostrzezenia(): string[] {
    const d = this.dochod();
    return d ? ostrzezeniaDochodu(d) : [];
  }

  protected async oblicz(): Promise<void> {
    if (!czyPoprawnaLiczba(this.natura)) {
      this.blad.set({
        status: 0,
        komunikat: $localize`Wynagrodzenia w naturze muszą być liczbą.`,
        kod: null,
        traceId: null,
        bledyPol: {},
        bledyOgolne: [],
      });
      return;
    }
    await this.wykonaj(async () => {
      this.zamkniecie.set(null);
      this.dochod.set(await this.api.dochod(this.rok, liczbaJakoTekst(this.natura)));
    });
  }

  protected async zamknij(): Promise<void> {
    const rok = this.rok;
    if (!czyPoprawnaLiczba(this.natura)) {
      return this.oblicz();
    }
    if (!(await this.potwierdzenie.zapytaj($localize`Zamknąć rok ${rok} księgi`))) {
      return;
    }
    await this.wykonaj(async () => {
      const z = await this.api.zamknijRok(this.rok, this.bezSpisu, liczbaJakoTekst(this.natura));
      this.zamkniecie.set(z);
      this.dochod.set(z.dochod);
      this.komunikat.set($localize`Rok zamknięty.`);
    });
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
