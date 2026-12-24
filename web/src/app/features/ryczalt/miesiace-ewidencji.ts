import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadaneKolumny, MetadaneListy } from '../../core/ui-engine/models';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { EWIDENCJA_URL, MiesiacEwidencji, okresMiesiaca } from './ryczalt-modele';

const KWOTA = new KwotaPipe();

/** Miesiące ewidencji przychodów (układ `ryczalt.miesiace.lista`): księgowanie szkiców, zamykanie i otwieranie z uzasadnieniem. */
@Component({
  selector: 'mkp-miesiace-ewidencji',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DostosujWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Miesiące ewidencji przychodów</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <button mat-stroked-button type="button" (click)="wczytaj(rok() - 1)" i18n>
            Poprzedni rok
          </button>
          <strong aria-live="polite">{{ rok() }}</strong>
          <button mat-stroked-button type="button" (click)="wczytaj(rok() + 1)" i18n>
            Następny rok
          </button>
          <mkp-dostosuj-widok zasob="ryczalt.miesiace.lista" (zapisano)="wczytajMetadane()" />
        </div>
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
          aria-label="Miesiące ewidencji"
          i18n-aria-label
        >
          <table>
            <thead>
              <tr>
                @for (c of kolumny(); track c.name) {
                  <th
                    scope="col"
                    [style.width.px]="ukladKolumny(c)?.szerokosc ?? null"
                    [style.text-align]="wyrownanie(c)"
                  >
                    {{ c.label }}
                  </th>
                }
                <th scope="col" i18n>Operacje</th>
              </tr>
            </thead>
            <tbody>
              @for (m of miesiace(); track m.miesiac) {
                <tr>
                  @for (c of kolumny(); track c.name; let pierwsza = $first) {
                    @if (pierwsza) {
                      <th scope="row" [style.text-align]="wyrownanie(c)">{{ komorka(m, c) }}</th>
                    } @else {
                      <td [style.text-align]="wyrownanie(c)">{{ komorka(m, c) }}</td>
                    }
                  }
                  <td>
                    @if (m.zamkniety) {
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="otwierany.set(m.miesiac)"
                        i18n
                      >
                        Otwórz…
                      </button>
                    } @else {
                      @if (m.szkice > 0) {
                        <button
                          mat-button
                          type="button"
                          [disabled]="trwa()"
                          (click)="zaksieguj(m)"
                          i18n
                        >
                          Zaksięguj szkice
                        </button>
                      }
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="zamknij(m)"
                        i18n
                      >
                        Zamknij
                      </button>
                    }
                  </td>
                </tr>
                @if (otwierany() === m.miesiac) {
                  <tr>
                    <td [attr.colspan]="kolumny().length + 1">
                      <form class="pasek" (ngSubmit)="otworz(m)">
                        <mat-form-field appearance="outline">
                          <mat-label i18n>Uzasadnienie otwarcia</mat-label>
                          <input
                            matInput
                            name="uzasadnienie"
                            minlength="5"
                            maxlength="500"
                            required
                            [(ngModel)]="uzasadnienie"
                          />
                        </mat-form-field>
                        <button
                          mat-flat-button
                          type="submit"
                          [disabled]="trwa() || uzasadnienie.trim().length < 5"
                          i18n
                        >
                          Otwórz miesiąc
                        </button>
                        <button mat-button type="button" (click)="otwierany.set(null)" i18n>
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
        <a mat-button routerLink="/ewidencja-przychodow" i18n>Wróć do ewidencji</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .przewijana {
      overflow-x: auto;
    }
    th,
    td {
      padding: 4px 12px 4px 0;
      text-align: left;
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class MiesiaceEwidencji {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly rok = signal(new Date().getFullYear());
  protected readonly miesiace = signal<MiesiacEwidencji[]>([]);
  protected readonly meta = signal<MetadaneListy | null>(null);
  protected readonly kolumny = computed(() => this.meta()?.columns ?? []);
  protected readonly otwierany = signal<number | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected uzasadnienie = '';

  constructor() {
    void this.wczytajMetadane();
    void this.wczytaj(this.rok());
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(
          this.http.get<MetadaneListy>(`${EWIDENCJA_URL}/okresy/metadane-listy`),
        ),
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected ukladKolumny(c: MetadaneKolumny) {
    return this.meta()?.uklad?.uklad.kolumny?.find((k) => k.klucz === c.name);
  }

  protected wyrownanie(c: MetadaneKolumny): string | null {
    return (
      this.ukladKolumny(c)?.wyrownanie ??
      (c.type === 'money' || c.type === 'integer' ? 'right' : null)
    );
  }

  protected komorka(m: MiesiacEwidencji, c: MetadaneKolumny): string {
    if (c.name === 'miesiac') {
      return okresMiesiaca(m);
    }
    const v = String((m as unknown as Record<string, unknown>)[c.name] ?? '');
    const opcja = c.options?.find((o) => o.value === v);
    return opcja ? opcja.label : c.type === 'money' ? KWOTA.transform(v) : v;
  }

  protected async wczytaj(rok: number): Promise<void> {
    this.rok.set(rok);
    this.otwierany.set(null);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await this.pobierz(rok);
    } catch (e) {
      this.miesiace.set([]);
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected async zaksieguj(m: MiesiacEwidencji): Promise<void> {
    const okres = okresMiesiaca(m);
    if (await this.potwierdzenie.zapytaj($localize`Zaksięgować wszystkie szkice za ${okres}?`)) {
      await this.wykonaj('/zaksieguj', { okres }, $localize`Szkice zaksięgowane.`);
    }
  }

  protected async zamknij(m: MiesiacEwidencji): Promise<void> {
    if (await this.potwierdzenie.zapytaj($localize`Zamknąć miesiąc ${okresMiesiaca(m)}?`)) {
      await this.wykonaj(
        `/okresy/${m.rok}/${m.miesiac}/zamknij`,
        null,
        $localize`Miesiąc zamknięty.`,
      );
    }
  }

  protected async otworz(m: MiesiacEwidencji): Promise<void> {
    await this.wykonaj(
      `/okresy/${m.rok}/${m.miesiac}/otworz`,
      { uzasadnienie: this.uzasadnienie.trim() },
      $localize`Miesiąc otwarty.`,
    );
    if (this.blad() === null) {
      this.uzasadnienie = '';
      this.otwierany.set(null);
    }
  }

  private async pobierz(rok: number): Promise<void> {
    const miesiace = await firstValueFrom(
      this.http.get<MiesiacEwidencji[]>(`${EWIDENCJA_URL}/okresy`, { params: { rok } }),
    );
    if (this.rok() === rok) {
      this.miesiace.set(miesiace);
    }
  }

  private async wykonaj(sciezka: string, dane: unknown, sukces: string): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await firstValueFrom(this.http.post(`${EWIDENCJA_URL}${sciezka}`, dane));
      await this.pobierz(this.rok());
      this.komunikat.set(sukces);
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
