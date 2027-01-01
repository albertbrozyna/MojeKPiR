import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import {
  AKCJA_DODAJ_ZALACZNIK,
  AKCJA_LISTA_ZALACZNIKOW,
  ZalacznikiPanel,
} from '../kontrahenci/zalaczniki-panel';

/** Akcje obsługiwane przez sam formularz (zapis) — pozostałe `_actions` renderuje pasek akcji. */
const AKCJE_FORMULARZA = new Set(['edytuj']);
/** Akcje załączników obsługuje panel załączników (nie generyczny pasek akcji). */
const AKCJE_PANELU = new Set([AKCJA_LISTA_ZALACZNIKOW, AKCJA_DODAJ_ZALACZNIK]);

@Component({
  selector: 'mkp-katalog-formularz',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicForm, ActionBar, ZalacznikiPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (id()) {
            <ng-container i18n>Pozycja katalogu</ng-container>
          } @else {
            <ng-container i18n>Nowa pozycja katalogu</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (gotowy()) {
          <mkp-dynamic-form
            [pola]="pola()"
            [wartosci]="dane()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
          />
          @if (akcje().length > 0) {
            <mkp-action-bar [akcje]="akcje()" (wykonano)="poAkcji()" (blad)="blad.set($event)" />
          }
          @if (id(); as pozycjaId) {
            <mkp-zalaczniki-panel
              wlascicielTyp="pozycja-katalogu"
              [wlascicielId]="pozycjaId"
              [akcje]="wszystkieAkcje()"
            />
          }
        } @else if (blad()) {
          <p class="blad" role="alert">{{ blad()?.komunikat }}</p>
        }
        <a mat-button routerLink="/katalog" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KatalogFormularz implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly id = signal<string | null>(null);
  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly dane = signal<Record<string, unknown> | null>({ waluta: 'PLN' });
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wszystkieAkcje = signal<AkcjaZasobu[]>([]);
  protected readonly gotowy = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);

  async ngOnInit(): Promise<void> {
    this.id.set(this.route.snapshot.paramMap.get('id'));
    await this.zaladuj();
  }

  protected async zapisz(payload: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      const id = this.id();
      if (id) {
        await firstValueFrom(this.http.put(`/api/v1/katalog/${id}`, payload));
        await this.zaladuj();
      } else {
        const utworzony = await firstValueFrom(
          this.http.post<{ id: string }>('/api/v1/katalog', payload, {
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
        await this.router.navigate(['/katalog', utworzony.id]);
      }
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          this.pola().map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  protected async poAkcji(): Promise<void> {
    await this.zaladuj();
  }

  private async zaladuj(): Promise<void> {
    const id = this.id();
    try {
      const meta = await firstValueFrom(
        this.http.get<{ pola: MetadanePola[] }>('/api/v1/katalog/metadane-formularza', {
          params: id ? { id } : {},
        }),
      );
      if (id) {
        const odp = await firstValueFrom(
          this.http.get<OdpowiedzZAkcjami<Record<string, unknown>>>(`/api/v1/katalog/${id}`),
        );
        this.dane.set(odp.data);
        this.wszystkieAkcje.set(odp._actions);
        this.akcje.set(
          odp._actions.filter((a) => !AKCJE_FORMULARZA.has(a.id) && !AKCJE_PANELU.has(a.id)),
        );
      }
      this.pola.set(meta.pola);
      this.gotowy.set(true);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
