import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import type { MetadaneKsef, PolaczenieKsef, WynikZbiorczyKsef } from './ksef-model';

const URL = '/api/v1/ksef/polaczenie';

/** Połączenie firmy z KSeF: środowisko i poświadczenie. Token i certyfikat tylko się zapisuje — serwer ich nie zwraca. */
@Component({
  selector: 'mkp-polaczenie-ksef',
  imports: [FormsModule, RouterLink, MatButtonModule, DataPipe, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section aria-labelledby="ksef-polaczenie">
      <h2 id="ksef-polaczenie" i18n>Połączenie</h2>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
      }
      @if (komunikat(); as k) {
        <p role="status">{{ k }}</p>
      }
      @if (stan(); as s) {
        @if (!s.wlaczona) {
          <p role="note" i18n>
            Wysyłanie do KSeF jest wyłączone w konfiguracji programu. Włącza je osoba, która
            zarządza serwerem.
          </p>
        }
        @if (s.atrapa) {
          <p role="note" i18n>
            Program działa z symulatorem KSeF. Żadna faktura nie trafia do systemu ministerstwa.
          </p>
        }
        @if (s.skonfigurowane) {
          <dl>
            <dt i18n>Środowisko</dt>
            <dd>{{ etykieta('srodowisko', s.srodowisko) }}</dd>
            <dt i18n>Uwierzytelnianie</dt>
            <dd>
              {{ etykieta('metoda', s.metoda) }}
              @if (s.podmiot) {
                · {{ s.podmiot }}
              }
              @if (s.wazneDo) {
                · <ng-container i18n>ważne do {{ s.wazneDo.slice(0, 10) | data }}</ng-container>
              }
            </dd>
            <dt i18n>Stan</dt>
            <dd>
              @switch (s.status) {
                @case ('Dziala') {
                  <ng-container i18n>Działa</ng-container>
                }
                @case ('Blad') {
                  <strong class="blad">
                    <ng-container i18n>Błąd</ng-container>: {{ s.opisBledu }}
                  </strong>
                }
                @default {
                  <ng-container i18n>Niesprawdzone</ng-container>
                }
              }
            </dd>
          </dl>
          @if (s.srodowisko !== 'Produkcja') {
            <p role="note" i18n>
              To środowisko testowe: faktury nie mają skutków prawnych. Nie wysyłaj do niego
              prawdziwych danych.
            </p>
          }
        } @else {
          <p i18n>Firma nie ma jeszcze połączenia z KSeF.</p>
        }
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
        </div>
        @if (zbiorcza(); as a) {
          <form class="zakres" (ngSubmit)="wyslijZakres(a)">
            <label>
              <span i18n>Faktury wystawione od</span>
              <input type="date" name="od" required [(ngModel)]="od" />
            </label>
            <label>
              <span i18n>do</span>
              <input type="date" name="do" required [(ngModel)]="do" />
            </label>
            <button mat-flat-button type="submit" [disabled]="trwa() || !od() || !do()">
              {{ a.label }}
            </button>
            <button mat-button type="button" (click)="zbiorcza.set(null)" i18n>Anuluj</button>
          </form>
        }
        @if (wynik(); as w) {
          <div role="status">
            <p i18n>Zlecono wysłanie faktur: {{ w.zlecone }}.</p>
            @if (w.wiecej) {
              <p i18n>Zostały kolejne faktury z tego zakresu — wyślij ponownie.</p>
            }
            @if (w.pominiete.length > 0) {
              <p i18n>Pominięte:</p>
              <ul>
                @for (p of w.pominiete; track p.fakturaId) {
                  <li>
                    <a [routerLink]="['/faktury', p.fakturaId]">{{ p.numer }}</a> — {{ p.powod }}
                  </li>
                }
              </ul>
            }
          </div>
        }
        @if (edycja() && meta(); as m) {
          <mkp-dostosuj-widok zasob="ksef.polaczenie" (zapisano)="wczytaj()" />
          <mkp-dynamic-form
            [pola]="m.polaczenie"
            [uklad]="m.ukladPolaczenia?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="bladFormularza()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
          />
        }
      }
    </section>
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
    .zakres {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: end;
    }
    .zakres label {
      display: grid;
      gap: 4px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PolaczenieKsefPanel implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);

  /** Zlecono wysyłkę — lista wysyłek powinna się odświeżyć. */
  readonly zlecono = output();

  protected readonly stan = signal<PolaczenieKsef | null>(null);
  protected readonly meta = signal<MetadaneKsef | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly edycja = signal(false);
  protected readonly zbiorcza = signal<AkcjaZasobu | null>(null);
  protected readonly wynik = signal<WynikZbiorczyKsef | null>(null);
  protected readonly od = signal('');
  protected readonly do = signal('');
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);

  protected readonly wartosci = computed(() => {
    const s = this.stan();
    return {
      srodowisko: s?.srodowisko ?? s?.dozwoloneSrodowiska[0] ?? '',
      metoda: s?.metoda ?? 'Token',
    };
  });

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected async wczytaj(): Promise<void> {
    try {
      const [meta, stan] = await Promise.all([
        firstValueFrom(this.http.get<MetadaneKsef>('/api/v1/ksef/metadane')),
        firstValueFrom(this.http.get<OdpowiedzZAkcjami<PolaczenieKsef>>(URL)),
      ]);
      this.meta.set(meta);
      this.stan.set(stan.data);
      this.akcje.set(stan._actions);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected etykieta(pole: string, wartosc: string | null): string {
    const opcje = this.meta()?.polaczenie.find((p) => p.name === pole)?.options;
    return opcje?.find((o) => o.value === wartosc)?.label ?? wartosc ?? '';
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    this.bladFormularza.set(null);
    await this.wykonaj(
      async () => {
        await firstValueFrom(this.http.put(URL, dane));
        this.edycja.set(false);
        await this.wczytaj();
        this.komunikat.set($localize`Połączenie zapisane. Sprawdź je przed wysłaniem faktur.`);
      },
      (b) => this.bladFormularza.set(b),
    );
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    if (a.id === 'konfiguruj') {
      this.bladFormularza.set(null);
      this.edycja.update((e) => !e);
    } else if (a.id === 'wyslij_oczekujace') {
      this.wynik.set(null);
      this.zbiorcza.set(a);
    } else if (!a.confirm || (await this.potwierdzenie.zapytaj(a.confirm))) {
      this.edycja.set(false);
      await this.wykonaj(async () => {
        await firstValueFrom(this.http.request(a.method, a.href));
        await this.wczytaj();
      });
    }
  }

  protected async wyslijZakres(a: AkcjaZasobu): Promise<void> {
    await this.wykonaj(async () => {
      const wynik = await firstValueFrom(
        this.http.post<WynikZbiorczyKsef>(
          a.href,
          { od: this.od(), do: this.do() },
          { headers: { 'Idempotency-Key': crypto.randomUUID() } },
        ),
      );
      this.wynik.set(wynik);
      this.zbiorcza.set(null);
      this.zlecono.emit();
    });
  }

  private async wykonaj(
    f: () => Promise<void>,
    blad: (b: BladZSerwera) => void = (b) => this.blad.set(b),
  ): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await f();
    } catch (err) {
      blad(mapujProblem(err, this.meta()?.polaczenie.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
