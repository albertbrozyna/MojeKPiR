import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadanePola, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { UkladModel } from '../../core/uklady/uklad-model';
import {
  AKCJA_DODAJ_ZALACZNIK,
  AKCJA_LISTA_ZALACZNIKOW,
  ZalacznikiPanel,
} from './zalaczniki-panel';

interface Szczegoly {
  kontrahent: Record<string, unknown>;
  rachunki: { id: string; numer: string; waluta: string; statusWeryfikacji: string }[];
}

/** Akcje obsługiwane przez sam formularz (zapis) — pozostałe `_actions` renderuje pasek akcji. */
const AKCJE_FORMULARZA = new Set(['edytuj', 'dodaj-rachunek']);
/** Akcje załączników obsługuje panel załączników (nie generyczny pasek akcji). */
const AKCJE_PANELU = new Set([AKCJA_LISTA_ZALACZNIKOW, AKCJA_DODAJ_ZALACZNIK]);

@Component({
  selector: 'mkp-kontrahent-formularz',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    DynamicForm,
    DostosujWidok,
    ActionBar,
    ZalacznikiPanel,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (id()) {
            <ng-container i18n>Kontrahent</ng-container>
          } @else {
            <ng-container i18n>Nowy kontrahent</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (gotowy()) {
          <mkp-dostosuj-widok zasob="kontrahent.formularz" (zapisano)="poAkcji()" />
          <mkp-dynamic-form
            [pola]="pola()"
            [uklad]="uklad()"
            [wartosci]="dane()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
          />
          @if (akcje().length > 0) {
            <mkp-action-bar [akcje]="akcje()" (wykonano)="poAkcji()" (blad)="blad.set($event)" />
          }
          @if (rachunki().length > 0) {
            <h2 i18n>Rachunki bankowe</h2>
            <ul>
              @for (r of rachunki(); track r.id) {
                <li>{{ r.numer }} ({{ r.waluta }}, {{ r.statusWeryfikacji }})</li>
              }
            </ul>
          }
          @if (id(); as kontrahentId) {
            <mkp-zalaczniki-panel
              wlascicielTyp="kontrahent"
              [wlascicielId]="kontrahentId"
              [akcje]="wszystkieAkcje()"
            />
          }
        } @else if (blad()) {
          <p class="blad" role="alert">{{ blad()?.komunikat }}</p>
        }
        <a mat-button routerLink="/kontrahenci" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KontrahentFormularz implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly id = signal<string | null>(null);
  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly uklad = signal<UkladModel | null>(null);
  protected readonly dane = signal<Record<string, unknown> | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wszystkieAkcje = signal<AkcjaZasobu[]>([]);
  protected readonly rachunki = signal<Szczegoly['rachunki']>([]);
  protected readonly gotowy = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);

  async ngOnInit(): Promise<void> {
    this.id.set(this.route.snapshot.paramMap.get('id'));
    await this.zaladuj();
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    // Formularz ma jedno pole „Kraj” (kraj kontrahenta), a API wymaga też kraju w adresie — używamy tego samego (błąd z e2e: 400 kraj.nieznany).
    const adres = dane['adres'];
    const payload =
      adres && typeof adres === 'object'
        ? { ...dane, adres: { kraj: dane['kraj'] || 'PL', ...(adres as Record<string, unknown>) } }
        : dane;
    try {
      const id = this.id();
      if (id) {
        await firstValueFrom(this.http.put(`/api/v1/kontrahenci/${id}`, payload));
        await this.zaladuj();
      } else {
        const utworzony = await firstValueFrom(
          this.http.post<{ id: string }>('/api/v1/kontrahenci', payload, {
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
        await this.router.navigate(['/kontrahenci', utworzony.id]);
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
        this.http.get<{ pola: MetadanePola[]; uklad?: { uklad: UkladModel } | null }>(
          '/api/v1/kontrahenci/metadane-formularza',
          {
            params: id ? { id } : {},
          },
        ),
      );
      if (id) {
        const odp = await firstValueFrom(
          this.http.get<OdpowiedzZAkcjami<Szczegoly>>(`/api/v1/kontrahenci/${id}`),
        );
        this.dane.set(odp.data.kontrahent);
        this.rachunki.set(odp.data.rachunki);
        this.wszystkieAkcje.set(odp._actions);
        this.akcje.set(
          odp._actions.filter((a) => !AKCJE_FORMULARZA.has(a.id) && !AKCJE_PANELU.has(a.id)),
        );
      } else {
        // Nowy kontrahent: kraj jest wymagany, a serwer i tak przyjmuje PL — nie każemy go wpisywać (błąd znaleziony w e2e).
        this.dane.set({ kraj: 'PL' });
      }
      this.pola.set(meta.pola);
      this.uklad.set(meta.uklad?.uklad ?? null);
      this.gotowy.set(true);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
