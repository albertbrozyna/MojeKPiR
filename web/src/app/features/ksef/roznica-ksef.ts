import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadaneListy, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import type { MetadaneUzgodnieniaKsef, RoznicaKsef } from './ksef-model';

const URL = '/api/v1/ksef/uzgodnienie';

const KWOTA = new KwotaPipe();
const DATA = new DataPipe();

/** Jedna różnica: wartości po obu stronach, wskazówka, odnośniki i wyjaśnienie z historią. */
@Component({
  selector: 'mkp-roznica-ksef',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    DataPipe,
    KwotaPipe,
    DostosujWidok,
    DynamicForm,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (roznica(); as r) {
            {{ r.tytul }}
          } @else {
            <ng-container i18n>Różnica z KSeF</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (roznica(); as r) {
          <p>{{ r.coZrobic }}</p>
          @if (r.zmieniona) {
            <p role="note" i18n>
              Tę różnicę wcześniej wyjaśniono, ale dane się zmieniły. Sprawdź ją ponownie.
            </p>
          }
          <dl aria-live="polite">
            <dt i18n>Stan</dt>
            <dd>
              <span class="znaczek">{{ etykieta('stan', r.stan) }}</span>
              <span class="znaczek">{{ etykieta('waga', r.waga) }}</span>
            </dd>
            <dt i18n>Numer faktury</dt>
            <dd>
              {{ r.numer }}
              <ng-container i18n>z dnia {{ r.data | data }}</ng-container>
            </dd>
            @if (r.kontrahent || r.kontrahentNip) {
              <dt i18n>Kontrahent</dt>
              <dd>
                {{ r.kontrahent }}
                @if (r.kontrahentNip) {
                  <ng-container i18n>NIP {{ r.kontrahentNip }}</ng-container>
                }
              </dd>
            }
            @if (r.kwota) {
              <dt i18n>Brutto</dt>
              <dd>{{ r.kwota | kwota: r.waluta ?? 'PLN' }}</dd>
            }
            @if (r.numerKsef) {
              <dt i18n>Numer KSeF</dt>
              <dd>{{ r.numerKsef }}</dd>
            }
          </dl>
          @if (r.wartosci.length > 0) {
            <div
              class="przewijana"
              role="region"
              tabindex="0"
              aria-label="Porównanie"
              i18n-aria-label
            >
              <table>
                <thead>
                  <tr>
                    <th scope="col" i18n>Dana</th>
                    <th scope="col" i18n>W programie</th>
                    <th scope="col" i18n>W KSeF</th>
                  </tr>
                </thead>
                <tbody>
                  @for (w of r.wartosci; track w.pole) {
                    <tr>
                      <th scope="row">{{ w.etykieta }}</th>
                      <td>{{ wartosc(w.typ, w.program) }}</td>
                      <td>{{ wartosc(w.typ, w.ksef) }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
          <div class="pasek">
            @for (o of r.odnosniki; track o.kod) {
              <a mat-stroked-button [routerLink]="o.link">{{ o.etykieta }}</a>
            }
          </div>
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
          @if (wyjasniana() && meta(); as m) {
            <mkp-dostosuj-widok zasob="ksef.uzgodnienie_wyjasnij" (zapisano)="wczytaj()" />
            <mkp-dynamic-form
              [pola]="m.wyjasnienie"
              [uklad]="m.ukladWyjasnienia?.uklad ?? null"
              [bledySerwera]="bladFormularza()"
              [trwa]="trwa()"
              (zapisz)="wyjasnij($event)"
            />
          }
          @if (r.historia.length > 0) {
            <h2 i18n>Historia wyjaśnień</h2>
            <ul>
              @for (h of r.historia; track h.id) {
                <li>
                  {{ czas(h.kiedyO) }}: {{ h.uzasadnienie }}
                  @if (h.cofnietoO) {
                    <ng-container i18n>(cofnięte {{ czas(h.cofnietoO) }})</ng-container>
                  } @else if (!h.aktualne) {
                    <ng-container i18n>(nieaktualne, dane się zmieniły)</ng-container>
                  }
                </li>
              }
            </ul>
          }
        }
        <a mat-button [routerLink]="powrot()" i18n>Wróć do uzgodnienia</a>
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
export class RoznicaKsefKarta implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly roznica = signal<RoznicaKsef | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly meta = signal<MetadaneUzgodnieniaKsef | null>(null);
  protected readonly wyjasniana = signal<AkcjaZasobu | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  private readonly lista = signal<MetadaneListy | null>(null);

  /** Powrót do miesiąca faktury, a nie do domyślnego. */
  protected readonly powrot = computed(() => {
    const r = this.roznica();
    return r ? ['/ksef/uzgodnienie/miesiac', r.data.slice(0, 7)] : ['/ksef/uzgodnienie'];
  });

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected etykieta(kolumna: string, wartosc: string): string {
    const opcje = this.lista()?.columns.find((c) => c.name === kolumna)?.options;
    return opcje?.find((o) => o.value === wartosc)?.label ?? wartosc;
  }

  protected wartosc(typ: string, w: string | null): string {
    if (w === null) {
      return '—';
    }
    return typ === 'money' ? KWOTA.transform(w) : typ === 'date' ? DATA.transform(w) : w;
  }

  protected czas(wartosc: string): string {
    return new Date(wartosc).toLocaleString('pl-PL');
  }

  protected wczytaj(): Promise<void> {
    return this.obsluz(() => this.pobierz());
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    const r = this.roznica();
    if (!r) {
      return;
    }
    this.bladFormularza.set(null);
    if (a.id === 'wyjasnij') {
      this.wyjasniana.update((w) => (w ? null : a));
      return;
    }
    await this.obsluz(async () => {
      await this.wyslij(a, a.id === 'powiaz' ? { dokumentId: r.dokumentId } : {});
      if (a.id === 'powiaz') {
        // Po powiązaniu tej różnicy już nie ma — pokazujemy fakturę z KSeF z odnośnikiem do dokumentu.
        await this.router.navigate(['/ksef/zakupy', r.zakupKsefId]);
        return;
      }
      await this.pobierz();
    });
  }

  protected async wyjasnij(dane: Record<string, unknown>): Promise<void> {
    const [a, r] = [this.wyjasniana(), this.roznica()];
    if (!a || !r) {
      return;
    }
    this.bladFormularza.set(null);
    await this.obsluz(
      async () => {
        await this.wyslij(a, { ...dane, odcisk: r.odcisk });
        this.wyjasniana.set(null);
        await this.pobierz();
      },
      (b) => this.bladFormularza.set(b),
    );
  }

  private wyslij(a: AkcjaZasobu, body: Record<string, unknown>): Promise<unknown> {
    return firstValueFrom(
      this.http.request(a.method, a.href, {
        body,
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  private async pobierz(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id') ?? '';
    const [lista, meta, odp] = await Promise.all([
      firstValueFrom(this.http.get<MetadaneListy>(`${URL}/metadane-listy`)),
      firstValueFrom(this.http.get<MetadaneUzgodnieniaKsef>(`${URL}/metadane`)),
      firstValueFrom(
        this.http.get<OdpowiedzZAkcjami<RoznicaKsef>>(`${URL}/${encodeURIComponent(id)}`),
      ),
    ]);
    this.lista.set(lista);
    this.meta.set(meta);
    this.roznica.set(odp.data);
    this.akcje.set(odp._actions);
  }

  private async obsluz(
    f: () => Promise<void>,
    blad: (b: BladZSerwera) => void = (b) => this.blad.set(b),
  ): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await f();
    } catch (err) {
      blad(mapujProblem(err, this.meta()?.wyjasnienie.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
