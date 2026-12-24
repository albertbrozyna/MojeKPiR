import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadaneKolumny, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import type { KomunikatKsef, MetadaneOfflineKsef, StanOfflineKsef } from './ksef-model';

const URL = '/api/v1/ksef/offline';

type Formularz = 'certyfikat' | 'komunikat' | 'zakoncz';

/** Faktury offline (06c-2): lista z terminami, certyfikat do KODU II i komunikaty ministerstwa o awariach. */
@Component({
  selector: 'mkp-faktury-offline',
  imports: [MatButtonModule, MatCardModule, DataPipe, DostosujWidok, DynamicForm, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktury offline</h1></mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        <p role="note" i18n>
          Fakturę wystawia się offline na jej karcie. Wystawienie offline to zlecenie przesłania:
          program prześle ją do KSeF sam, gdy tylko będzie to możliwe, i ostrzeże przed terminem.
        </p>
        @if (stan(); as s) {
          @if (!s.wlaczona) {
            <p role="note" i18n>
              Wysyłanie do KSeF jest wyłączone w konfiguracji programu, więc nie można też wystawiać
              faktur offline.
            </p>
          }
          @if (s.atrapa) {
            <p role="note" i18n>
              Program działa z symulatorem KSeF. Żadna faktura nie trafia do systemu ministerstwa.
            </p>
          }
          @if (s.zdarzenie) {
            <p class="blad" role="note">
              <ng-container i18n>Trwa:</ng-container> {{ rodzaj(s.zdarzenie) }}
            </p>
          }
          <h2 i18n>Certyfikat offline</h2>
          @if (s.certyfikat; as c) {
            <dl>
              <dt i18n>Podmiot</dt>
              <dd>{{ c.podmiot }}</dd>
              <dt i18n>Numer seryjny</dt>
              <dd>{{ c.numerSeryjny }}</dd>
              <dt i18n>Ważny</dt>
              <dd [class.blad]="!c.wazny">
                @if (c.wazneDo) {
                  <ng-container i18n>do {{ c.wazneDo.slice(0, 10) | data }}</ng-container>
                }
                @if (!c.wazny) {
                  <ng-container i18n>— nieważny, dodaj nowy</ng-container>
                }
              </dd>
            </dl>
          } @else {
            <p i18n>
              Firma nie ma certyfikatu KSeF typu Offline. Bez niego faktury offline nie da się
              wystawić. Certyfikat pobiera się w Aplikacji Podatnika KSeF.
            </p>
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
            <button mat-button type="button" [disabled]="trwa()" (click)="odswiezWszystko()" i18n>
              Odśwież
            </button>
          </div>
          @if (meta(); as m) {
            @switch (formularz()) {
              @case ('certyfikat') {
                <mkp-dostosuj-widok zasob="ksef.offline_certyfikat" (zapisano)="wczytaj()" />
                <mkp-dynamic-form
                  [pola]="m.certyfikat"
                  [uklad]="m.ukladCertyfikatu?.uklad ?? null"
                  [bledySerwera]="bladFormularza()"
                  [trwa]="trwa()"
                  (zapisz)="zapisz($event)"
                />
              }
              @case ('komunikat') {
                <p i18n>
                  Zapisz tu komunikat ministerstwa o awarii albo niedostępności KSeF. Zmienia on
                  podstawę wystawiania faktur i terminy przesłania.
                </p>
                <mkp-dostosuj-widok zasob="ksef.offline_komunikat" (zapisano)="wczytaj()" />
                <mkp-dynamic-form
                  [pola]="m.komunikat"
                  [uklad]="m.ukladKomunikatu?.uklad ?? null"
                  [bledySerwera]="bladFormularza()"
                  [trwa]="trwa()"
                  (zapisz)="zapisz($event)"
                />
              }
            }
          }
        }
        <h2 i18n>Faktury</h2>
        <mkp-dostosuj-widok zasob="ksef.offline" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ksef/offline/metadane-listy"
            daneUrl="/api/v1/ksef/offline"
            kluczPreferencji="ksef-offline"
            linkWiersza="/ksef/offline"
          />
        }
        <h2 id="komunikaty" i18n>Komunikaty ministerstwa</h2>
        <mkp-dostosuj-widok zasob="ksef.offline_komunikaty" (zapisano)="wczytaj()" />
        @if (meta(); as m) {
          @if (komunikaty().length === 0) {
            <p i18n>Brak zapisanych komunikatów.</p>
          } @else {
            <div class="przewijanie">
              <table aria-labelledby="komunikaty">
                <thead>
                  <tr>
                    @for (k of m.komunikaty.columns; track k.name) {
                      <th scope="col">{{ k.label }}</th>
                    }
                    <th scope="col" i18n>Czynności</th>
                  </tr>
                </thead>
                <tbody>
                  @for (w of komunikaty(); track w.id) {
                    <tr>
                      @for (k of m.komunikaty.columns; track k.name) {
                        <td>{{ komorka(w, k) }}</td>
                      }
                      <td>
                        @if (wybrany() === w.id) {
                          @for (a of akcjeKomunikatu(); track a.id) {
                            <button
                              mat-button
                              type="button"
                              [disabled]="!a.enabled || trwa()"
                              [attr.title]="a.disabledReason"
                              (click)="wybierz(a)"
                            >
                              {{ a.label }}
                            </button>
                          }
                        } @else {
                          <button mat-button type="button" (click)="otworz(w)" i18n>Zmień</button>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
          @if (formularz() === 'zakoncz') {
            <mkp-dostosuj-widok zasob="ksef.offline_komunikat_koniec" (zapisano)="wczytaj()" />
            <mkp-dynamic-form
              [pola]="m.koniecKomunikatu"
              [uklad]="m.ukladKonca?.uklad ?? null"
              [bledySerwera]="bladFormularza()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
          }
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
    .przewijanie {
      overflow-x: auto;
    }
    th,
    td {
      padding: 4px 12px 4px 0;
      text-align: start;
    }
  `,
})
export class FakturyOffline implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly data = new DataPipe();

  protected readonly stan = signal<StanOfflineKsef | null>(null);
  protected readonly meta = signal<MetadaneOfflineKsef | null>(null);
  protected readonly komunikaty = signal<KomunikatKsef[]>([]);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly akcjeKomunikatu = signal<AkcjaZasobu[]>([]);
  protected readonly wybrany = signal<string | null>(null);
  protected readonly formularz = signal<Formularz | null>(null);
  protected readonly odswiez = signal(0);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  private akcja: AkcjaZasobu | null = null;

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected rodzaj(wartosc: string): string {
    const opcje = this.meta()?.komunikat.find((p) => p.name === 'rodzaj')?.options;
    return opcje?.find((o) => o.value === wartosc)?.label ?? wartosc;
  }

  protected komorka(w: KomunikatKsef, k: MetadaneKolumny): string {
    const v = (w as unknown as Record<string, unknown>)[k.name];
    if (typeof v === 'boolean') {
      return v ? $localize`tak` : $localize`nie`;
    }
    if (v === null || v === undefined) {
      return '';
    }
    return k.type === 'date'
      ? this.data.transform(String(v))
      : (k.options?.find((o) => o.value === v)?.label ?? String(v));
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
      const [meta, stan, komunikaty] = await Promise.all([
        firstValueFrom(this.http.get<MetadaneOfflineKsef>(`${URL}/metadane`)),
        firstValueFrom(this.http.get<OdpowiedzZAkcjami<StanOfflineKsef>>(`${URL}/stan`)),
        firstValueFrom(this.http.get<KomunikatKsef[]>(`${URL}/komunikaty`)),
      ]);
      this.meta.set(meta);
      this.stan.set(stan.data);
      this.akcje.set(stan._actions);
      this.komunikaty.set(komunikaty);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async otworz(w: KomunikatKsef): Promise<void> {
    this.formularz.set(null);
    await this.wykonaj(async () => {
      const odp = await firstValueFrom(
        this.http.get<OdpowiedzZAkcjami<KomunikatKsef>>(`${URL}/komunikaty/${w.id}`),
      );
      this.akcjeKomunikatu.set(odp._actions);
      this.wybrany.set(w.id);
    });
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    if (a.id === 'certyfikat' || a.id === 'komunikat' || a.id === 'zakoncz') {
      this.bladFormularza.set(null);
      this.akcja = a;
      this.formularz.set(this.formularz() === a.id ? null : a.id);
    } else if (!a.confirm || (await this.potwierdzenie.zapytaj(a.confirm))) {
      await this.wykonaj(async () => {
        await firstValueFrom(this.http.request(a.method, a.href));
        await this.poZapisie();
      });
    }
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    const a = this.akcja;
    if (!a) {
      return;
    }
    this.bladFormularza.set(null);
    await this.wykonaj(
      async () => {
        await firstValueFrom(this.http.request(a.method, a.href, { body: dane }));
        await this.poZapisie();
      },
      (b) => this.bladFormularza.set(b),
    );
  }

  private async poZapisie(): Promise<void> {
    this.formularz.set(null);
    this.wybrany.set(null);
    await this.wczytaj();
    this.ponow();
    this.komunikat.set($localize`Zapisano.`);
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
      const m = this.meta();
      const pola = [...(m?.certyfikat ?? []), ...(m?.komunikat ?? [])].map((p) => p.name);
      blad(mapujProblem(err, pola));
    } finally {
      this.trwa.set(false);
    }
  }
}
