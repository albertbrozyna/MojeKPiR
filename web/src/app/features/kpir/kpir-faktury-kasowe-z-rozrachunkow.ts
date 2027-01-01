import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

export interface PropozycjaFakturyKasowej {
  fakturaId: string;
  numer: string;
  dataWystawienia: string;
  kontrahent: string | null;
  kwotaNaleznosci: string;
  uregulowano: string;
  ostatniaZaplata: string | null;
  stan: 'Nowa' | 'DoUzupelnienia' | 'Aktualna' | 'Pominieta';
  uwaga: string | null;
}

const URL = '/api/v1/kpir/faktury-kasowe/z-rozrachunkow';

/** Przepisanie wystawionych faktur z datami zapłaty z rozrachunków do ewidencji faktur kasowych; wybiera użytkownik (art. 14c ust. 4–6). */
@Component({
  selector: 'mkp-kpir-faktury-kasowe-z-rozrachunkow',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    DataPipe,
    KwotaPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Faktury kasowe z rozrachunków</h1>
      </mat-card-header>
      <mat-card-content>
        <p i18n>
          Odznacz faktury, których metoda kasowa nie obejmuje: dla podmiotów powiązanych (od 5%
          udziałów), dla firm z rajów podatkowych i za sprzedane środki trwałe.
        </p>
        <form class="pasek" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" name="rok" [(ngModel)]="rok" required />
          </mat-form-field>
          <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>Pokaż</button>
          <button
            mat-flat-button
            type="button"
            [disabled]="zaznaczone().size === 0 || trwa()"
            (click)="przepisz()"
            i18n
          >
            Przepisz zaznaczone
          </button>
        </form>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (faktury(); as lista) {
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Faktury roku"
            i18n-aria-label
          >
            <table>
              <caption class="sr-only" i18n>
                Faktury roku
              </caption>
              <thead>
                <tr>
                  <th scope="col">
                    <mat-checkbox
                      [checked]="wszystkie()"
                      [indeterminate]="zaznaczone().size > 0 && !wszystkie()"
                      [disabled]="doPrzepisania().length === 0"
                      (change)="zaznaczWszystkie($event.checked)"
                      aria-label="Zaznacz wszystkie"
                      i18n-aria-label
                    />
                  </th>
                  <th scope="col" i18n>Numer</th>
                  <th scope="col" i18n>Data wystawienia</th>
                  <th scope="col" i18n>Kontrahent</th>
                  <th scope="col" i18n>Kwota</th>
                  <th scope="col" i18n>Zapłacono</th>
                  <th scope="col" i18n>Ostatnia zapłata</th>
                  <th scope="col" i18n>Stan</th>
                </tr>
              </thead>
              <tbody>
                @for (f of lista; track f.fakturaId) {
                  <tr>
                    <td>
                      <mat-checkbox
                        [checked]="zaznaczone().has(f.fakturaId)"
                        [disabled]="!mozna(f)"
                        (change)="przelacz(f.fakturaId, $event.checked)"
                        [aria-label]="f.numer"
                      />
                    </td>
                    <td>
                      <a [routerLink]="['/faktury', f.fakturaId]">{{ f.numer }}</a>
                    </td>
                    <td>{{ f.dataWystawienia | data }}</td>
                    <td>{{ f.kontrahent }}</td>
                    <td>{{ f.kwotaNaleznosci | kwota }}</td>
                    <td>{{ f.uregulowano | kwota }}</td>
                    <td>{{ f.ostatniaZaplata | data }}</td>
                    <td>
                      @switch (f.stan) {
                        @case ('Nowa') {
                          <ng-container i18n>Do dodania</ng-container>
                        }
                        @case ('DoUzupelnienia') {
                          <ng-container i18n>Do uzupełnienia</ng-container>
                        }
                        @case ('Aktualna') {
                          <ng-container i18n>W ewidencji</ng-container>
                        }
                        @default {
                          {{ f.uwaga }}
                        }
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="8" i18n>W tym roku nie ma wystawionych faktur.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        <a mat-button routerLink="/kpir/faktury-kasowe" i18n>Wróć do faktur kasowych</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
      margin: 8px 0;
    }
    .przewijana {
      overflow-x: auto;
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
export class KpirFakturyKasoweZRozrachunkow implements OnInit {
  private readonly http = inject(HttpClient);

  protected rok = new Date().getFullYear();
  private zaladowany = this.rok;
  protected readonly faktury = signal<PropozycjaFakturyKasowej[] | null>(null);
  protected readonly zaznaczone = signal<ReadonlySet<string>>(new Set());
  protected readonly trwa = signal(false);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly doPrzepisania = computed(() =>
    (this.faktury() ?? []).filter((f) => this.mozna(f)).map((f) => f.fakturaId),
  );
  protected readonly wszystkie = computed(
    () => this.doPrzepisania().length > 0 && this.zaznaczone().size === this.doPrzepisania().length,
  );

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected mozna(f: PropozycjaFakturyKasowej): boolean {
    return f.stan === 'Nowa' || f.stan === 'DoUzupelnienia';
  }

  protected async zaladuj(): Promise<void> {
    this.komunikat.set(null);
    this.blad.set(null);
    await this.pobierz(this.rok);
  }

  private async pobierz(rok: number): Promise<void> {
    try {
      this.faktury.set(
        await firstValueFrom(
          this.http.get<PropozycjaFakturyKasowej[]>(URL, { params: { rok: String(rok) } }),
        ),
      );
      this.zaladowany = rok;
    } catch (e) {
      this.faktury.set(null);
      this.blad.set(mapujProblem(e, []));
    }
    this.zaznaczWszystkie(true);
  }

  protected przelacz(id: string, zaznaczony: boolean): void {
    const nowe = new Set(this.zaznaczone());
    if (zaznaczony) {
      nowe.add(id);
    } else {
      nowe.delete(id);
    }
    this.zaznaczone.set(nowe);
  }

  protected zaznaczWszystkie(zaznaczone: boolean): void {
    this.zaznaczone.set(new Set(zaznaczone ? this.doPrzepisania() : []));
  }

  protected async przepisz(): Promise<void> {
    this.trwa.set(true);
    this.komunikat.set(null);
    this.blad.set(null);
    try {
      const w = await firstValueFrom(
        this.http.post<{ dodano: number; uzupelniono: number }>(URL, {
          rok: this.zaladowany,
          faktury: [...this.zaznaczone()],
        }),
      );
      await this.pobierz(this.zaladowany);
      this.komunikat.set(
        $localize`Dodano faktur: ${w.dodano}:dodano:. Uzupełniono: ${w.uzupelniono}:uzupelniono:.`,
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
