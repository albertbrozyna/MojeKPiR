import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';
import type { ImportKsef, MetadaneZakupowKsef } from './ksef-model';

const URL = '/api/v1/ksef/zakupy';

/** Faktury zakupu z KSeF (06c-1): stan i ustawienia pobierania oraz lista wykrytych faktur (układ `ksef.zakupy`). */
@Component({
  selector: 'mkp-zakupy-ksef',
  imports: [MatButtonModule, MatCardModule, DostosujWidok, DynamicForm, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Zakupy z KSeF</h1></mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (stan(); as s) {
          @if (!s.wlaczone) {
            <p role="note" i18n>
              Pobieranie z KSeF jest wyłączone w konfiguracji programu. Włącza je osoba, która
              zarządza serwerem.
            </p>
          }
          @if (s.atrapa) {
            <p role="note" i18n>
              Program działa z symulatorem KSeF. Lista nie pochodzi z systemu ministerstwa.
            </p>
          }
          <dl>
            <dt i18n>Do rozpatrzenia</dt>
            <dd>{{ s.doRozpatrzenia }}</dd>
            <dt i18n>Komplet faktur do</dt>
            <dd>
              @if (s.kompletneDo) {
                {{ czas(s.kompletneDo) }}
              } @else {
                <ng-container i18n>jeszcze nie pobierano</ng-container>
              }
            </dd>
            <dt i18n>Pobieranie automatyczne</dt>
            <dd>
              @if (s.automatyczny) {
                <ng-container i18n>włączone, co {{ s.interwalMinut }} min</ng-container>
              } @else {
                <ng-container i18n>wyłączone</ng-container>
              }
            </dd>
            @if (s.nastepnyO) {
              <dt i18n>Następne pobranie</dt>
              <dd>{{ czas(s.nastepnyO) }}</dd>
            }
            @if (s.blad) {
              <dt i18n>Ostatni błąd</dt>
              <dd class="blad">{{ s.blad }}</dd>
            }
          </dl>
          <div class="pasek">
            @for (a of akcje(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.title]="a.disabledReason"
                (click)="wybierz(a)"
              >
                {{ a.label }}
              </button>
            }
            <button mat-button type="button" [disabled]="trwa()" (click)="odswiezWszystko()" i18n>
              Odśwież
            </button>
          </div>
          @if (edycja() && meta(); as m) {
            <mkp-dostosuj-widok zasob="ksef.zakupy_import" (zapisano)="wczytaj()" />
            <mkp-dynamic-form
              [pola]="m.ustawienia"
              [uklad]="m.ukladUstawien?.uklad ?? null"
              [wartosci]="wartosci()"
              [bledySerwera]="bladFormularza()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
          }
        }
        <h2 i18n>Faktury</h2>
        <mkp-dostosuj-widok zasob="ksef.zakupy" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ksef/zakupy/metadane-listy"
            daneUrl="/api/v1/ksef/zakupy"
            kluczPreferencji="ksef-zakupy"
            linkWiersza="/ksef/zakupy"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    dl {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
    }
    dd {
      margin: 0;
      overflow-wrap: anywhere;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class ZakupyKsef implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly stan = signal<ImportKsef | null>(null);
  protected readonly meta = signal<MetadaneZakupowKsef | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly edycja = signal(false);
  protected readonly odswiez = signal(0);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);

  protected readonly wartosci = computed(() => {
    const s = this.stan();
    return {
      automatyczny: s?.automatyczny ?? false,
      odDnia: s?.odDnia ?? '',
      interwalMinut: s?.interwalMinut ?? 60,
      domyslnaKategoria: s?.domyslnaKategoria ?? '',
    };
  });

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected czas(wartosc: string): string {
    return new Date(wartosc).toLocaleString('pl-PL');
  }

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }

  protected async odswiezWszystko(): Promise<void> {
    this.komunikat.set(null);
    await this.wczytaj();
    this.ponow();
  }

  protected async wczytaj(): Promise<void> {
    this.blad.set(null);
    try {
      const [meta, stan] = await Promise.all([
        firstValueFrom(this.http.get<MetadaneZakupowKsef>(`${URL}/metadane`)),
        firstValueFrom(this.http.get<OdpowiedzZAkcjami<ImportKsef>>(`${URL}/import`)),
      ]);
      this.meta.set(meta);
      this.stan.set(stan.data);
      this.akcje.set(stan._actions);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    if (a.id === 'ustaw') {
      this.bladFormularza.set(null);
      this.edycja.update((e) => !e);
      return;
    }
    await this.wykonaj(
      async () => {
        await firstValueFrom(
          this.http.request(a.method, a.href, {
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
        await this.wczytaj();
        this.komunikat.set(
          $localize`Pobieranie zlecone. Nowe faktury pojawią się na liście w ciągu kilku minut.`,
        );
      },
      (b) => this.blad.set(b),
    );
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    this.bladFormularza.set(null);
    await this.wykonaj(
      async () => {
        await firstValueFrom(this.http.put(`${URL}/import`, dane));
        this.edycja.set(false);
        await this.wczytaj();
        this.komunikat.set($localize`Ustawienia pobierania zapisane.`);
      },
      (b) => this.bladFormularza.set(b),
    );
  }

  private async wykonaj(f: () => Promise<void>, blad: (b: BladZSerwera) => void): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await f();
    } catch (err) {
      blad(mapujProblem(err, this.meta()?.ustawienia.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
