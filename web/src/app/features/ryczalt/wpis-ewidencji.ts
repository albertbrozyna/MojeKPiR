import { HttpClient, HttpHeaders } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  EWIDENCJA_URL,
  MetadaneFormularzaRyczaltu,
  WpisEwidencji,
  WpisZAkcjami,
  daneWpisu,
  etykietaStopy,
} from './ryczalt-modele';

function dzisiaj(): string {
  return new Date().toLocaleDateString('sv-SE');
}

/** Zapis ewidencji przychodów: szkic do edycji i księgowania, a po zaksięgowaniu podgląd ze stornem. */
@Component({
  selector: 'mkp-wpis-ewidencji',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DynamicForm,
    DostosujWidok,
    DataPipe,
    KwotaPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (wpis(); as w) {
            @if (w.status === 'Zaksiegowany') {
              <ng-container i18n>Zapis ewidencji</ng-container> {{ w.lp }}/{{ w.rok }}
            } @else {
              <ng-container i18n>Szkic zapisu ewidencji</ng-container>
            }
          } @else {
            <ng-container i18n>Nowy zapis ewidencji</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (meta(); as m) {
          @if (wpis()?.status !== 'Zaksiegowany') {
            <mkp-dostosuj-widok zasob="ryczalt.ewidencja.wpis" (zapisano)="wczytaj()" />
            <mkp-dynamic-form
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="dane()"
              [bledySerwera]="blad()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
            @if (wpis(); as w) {
              <div class="pasek">
                @if (moze('zaksieguj')) {
                  <button
                    mat-flat-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="zaksieguj(w)"
                    i18n
                  >
                    Zaksięguj
                  </button>
                }
                @if (moze('usun')) {
                  <button
                    mat-stroked-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="usun(w)"
                    i18n
                  >
                    Usuń szkic
                  </button>
                }
              </div>
            }
          } @else if (wpis(); as w) {
            <dl>
              <dt i18n>Data wpisu</dt>
              <dd>{{ w.dataWpisu | data }}</dd>
              <dt i18n>Data uzyskania przychodu</dt>
              <dd>{{ w.dataPrzychodu | data }}</dd>
              <dt i18n>Numer dowodu</dt>
              <dd>{{ w.numerDowodu }}</dd>
              @if (w.numerKsef) {
                <dt i18n>Numer KSeF</dt>
                <dd>{{ w.numerKsef }}</dd>
              }
              @if (w.identyfikatorKontrahenta) {
                <dt i18n>Identyfikator kontrahenta</dt>
                <dd>{{ w.identyfikatorKontrahenta }}</dd>
              }
              @for (k of kolumny(w); track k.stopa) {
                <dt><ng-container i18n>Przychód wg stawki</ng-container> {{ k.stopa }}</dt>
                <dd>{{ k.kwota | kwota }}</dd>
              }
              <dt i18n>Ogółem przychody</dt>
              <dd>{{ w.razem | kwota }}</dd>
              @if (w.uwagi) {
                <dt i18n>Uwagi</dt>
                <dd>{{ w.uwagi }}</dd>
              }
              @if (w.powiazanyWpisId; as powiazany) {
                <dt i18n>Powiązany zapis</dt>
                <dd>
                  <a [routerLink]="['/ewidencja-przychodow', powiazany]">
                    @if (w.rodzaj === 'Storno') {
                      <ng-container i18n>Zapis wystornowany</ng-container>
                    } @else {
                      <ng-container i18n>Storno</ng-container>
                    }
                  </a>
                </dd>
              }
              @if (w.uzasadnienie) {
                <dt i18n>Uzasadnienie</dt>
                <dd>{{ w.uzasadnienie }}</dd>
              }
            </dl>
            @if (moze('storno')) {
              <section aria-labelledby="storno-naglowek">
                <h2 id="storno-naglowek" i18n>Storno</h2>
                <p i18n>
                  Storno dodaje zapis z kwotami o przeciwnym znaku. Ten zapis zostaje w ewidencji.
                </p>
                <form class="pasek" (ngSubmit)="storno(w)">
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Data storna</mat-label>
                    <input
                      matInput
                      type="date"
                      name="dataStorna"
                      required
                      [(ngModel)]="dataStorna"
                    />
                  </mat-form-field>
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Uzasadnienie</mat-label>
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
                    [disabled]="trwa() || !dataStorna || uzasadnienie.trim().length < 5"
                    i18n
                  >
                    Wystornuj zapis
                  </button>
                </form>
              </section>
            }
          }
        }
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
      gap: 8px;
      align-items: center;
    }
    dl {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
    }
    dt {
      font-weight: 600;
    }
    dd {
      margin: 0;
    }
  `,
})
export class WpisEwidencjiStrona {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly wpis = signal<WpisEwidencji | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly meta = signal<MetadaneFormularzaRyczaltu | null>(null);
  protected readonly dane = signal<unknown>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected dataStorna = dzisiaj();
  protected uzasadnienie = '';
  private id: string | null = null;
  /** Ten sam klucz przy ponowieniu nieudanego dodania — serwer nie utworzy dwóch szkiców. */
  private klucz = crypto.randomUUID();

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.id = p.get('id');
        void this.wczytaj();
      });
  }

  protected moze(akcja: string): boolean {
    return this.akcje().some((a) => a.id === akcja && a.enabled);
  }

  protected kolumny(w: WpisEwidencji): { stopa: string; kwota: string }[] {
    return Object.entries(w.kolumny).map(([k, kwota]) => ({ stopa: etykietaStopy(k), kwota }));
  }

  protected async wczytaj(): Promise<void> {
    const id = this.id;
    this.blad.set(null);
    try {
      const odp =
        id === null
          ? null
          : await firstValueFrom(this.http.get<WpisZAkcjami>(`${EWIDENCJA_URL}/${id}`));
      const dzien = odp?.data.dataPrzychodu ?? dzisiaj();
      const meta = await firstValueFrom(
        this.http.get<MetadaneFormularzaRyczaltu>(`${EWIDENCJA_URL}/metadane-formularza`, {
          params: { naDzien: dzien },
        }),
      );
      if (id !== this.id) {
        return;
      }
      this.wpis.set(odp?.data ?? null);
      this.akcje.set(odp?._actions ?? []);
      this.dane.set(odp?.data ?? { dataPrzychodu: dzien, zbiorczy: false });
      this.dataStorna = dzien > dzisiaj() ? dzien : dzisiaj();
      this.uzasadnienie = '';
      this.meta.set(meta);
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected zapisz(formularz: Record<string, unknown>): Promise<void> {
    return this.wykonaj(async () => {
      const dane = daneWpisu(formularz);
      if (this.id === null) {
        const headers = new HttpHeaders({ 'Idempotency-Key': this.klucz });
        const nowy = await firstValueFrom(
          this.http.post<WpisEwidencji>(EWIDENCJA_URL, dane, { headers }),
        );
        this.klucz = crypto.randomUUID();
        await this.router.navigate(['/ewidencja-przychodow', nowy.id]);
      } else {
        await firstValueFrom(this.http.put(`${EWIDENCJA_URL}/${this.id}`, dane));
        await this.wczytaj();
      }
    });
  }

  protected async zaksieguj(w: WpisEwidencji): Promise<void> {
    if (
      await this.potwierdzenie.zapytaj(
        $localize`Zaksięgować zapis? Potem zmienisz go tylko przez storno.`,
      )
    ) {
      await this.wykonaj(async () => {
        await firstValueFrom(this.http.post(`${EWIDENCJA_URL}/zaksieguj`, { ids: [w.id] }));
        await this.wczytaj();
      });
    }
  }

  protected async usun(w: WpisEwidencji): Promise<void> {
    if (await this.potwierdzenie.zapytaj($localize`Usunąć szkic zapisu?`)) {
      await this.wykonaj(async () => {
        await firstValueFrom(this.http.delete(`${EWIDENCJA_URL}/${w.id}`));
        await this.router.navigate(['/ewidencja-przychodow']);
      });
    }
  }

  protected async storno(w: WpisEwidencji): Promise<void> {
    if (await this.potwierdzenie.zapytaj($localize`Wystornować zapis Lp ${w.lp}?`)) {
      await this.wykonaj(async () => {
        const storno = await firstValueFrom(
          this.http.post<WpisEwidencji>(`${EWIDENCJA_URL}/${w.id}/storno`, {
            data: this.dataStorna,
            uzasadnienie: this.uzasadnienie.trim(),
          }),
        );
        await this.router.navigate(['/ewidencja-przychodow', storno.id]);
      });
    }
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await operacja();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
