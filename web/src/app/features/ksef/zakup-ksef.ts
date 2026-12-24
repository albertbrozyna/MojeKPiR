import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadaneListy, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import type { FakturaZakupuKsef, MetadaneZakupowKsef, WynikImportuKsef } from './ksef-model';

const URL = '/api/v1/ksef/zakupy';

/** Jedna faktura zakupu z KSeF: dane, plik i decyzja — import do zakupów albo pominięcie z powodem. */
@Component({
  selector: 'mkp-zakup-ksef',
  imports: [RouterLink, MatButtonModule, MatCardModule, DataPipe, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktura zakupu z KSeF</h1></mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (wynik(); as w) {
          <div role="status">
            <p>
              @if (w.powiazana) {
                <ng-container i18n>Powiązano z istniejącym dokumentem.</ng-container>
              } @else {
                <ng-container i18n>Utworzono szkic dokumentu zakupu.</ng-container>
              }
            </p>
            <ul>
              @for (u of w.uwagi; track $index) {
                <li>{{ u.komunikat }}</li>
              }
            </ul>
          </div>
        }
        @if (faktura(); as f) {
          <dl aria-live="polite">
            <dt i18n>Numer faktury</dt>
            <dd>
              {{ f.numerFaktury }}
              <ng-container i18n>z dnia {{ f.dataWystawienia | data }}</ng-container>
            </dd>
            <dt i18n>Sprzedawca</dt>
            <dd>
              {{ f.sprzedawcaNazwa }} <ng-container i18n>NIP {{ f.sprzedawcaNip }}</ng-container>
            </dd>
            <dt i18n>Brutto</dt>
            <dd>{{ f.brutto }} {{ f.waluta }}</dd>
            <dt i18n>Stan</dt>
            <dd>
              <span class="znaczek">{{ etykieta('status', f.status) }}</span>
              @if (f.dokumentId) {
                <a [routerLink]="['/zakupy', f.dokumentId]" i18n>Otwórz dokument zakupu</a>
              }
            </dd>
            @if (f.powod) {
              <dt i18n>Powód pominięcia</dt>
              <dd>{{ f.powod }}</dd>
            }
            <dt i18n>Numer KSeF</dt>
            <dd>{{ f.numerKsef }}</dd>
            <dt i18n>Otrzymano</dt>
            <dd>{{ czas(f.dataNadania) }}</dd>
            <dt i18n>Środowisko</dt>
            <dd>{{ etykieta('srodowisko', f.srodowisko) }}</dd>
            <dt i18n>Plik</dt>
            <dd>{{ etykieta('statusPliku', f.statusPliku) }}</dd>
            @if (f.problem) {
              <dt i18n>Problem</dt>
              <dd class="blad">{{ f.problem }}</dd>
            }
          </dl>
          @if (f.wprowadzonyDokumentId; as d) {
            <p role="note">
              <ng-container i18n>Ta faktura jest już w zakupach:</ng-container>
              <a [routerLink]="['/zakupy', d]" i18n>otwórz dokument</a>.
              <ng-container i18n>Program powiąże je zamiast tworzyć drugi.</ng-container>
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
            <a mat-button routerLink="/ksef/zakupy" i18n>Wróć do listy</a>
          </div>
          @if (formularz(); as m) {
            <mkp-dostosuj-widok [zasob]="m.zasob" (zapisano)="wczytaj()" />
            <mkp-dynamic-form
              [pola]="m.pola"
              [uklad]="m.uklad"
              [wartosci]="wartosci()"
              [bledySerwera]="bladFormularza()"
              [trwa]="trwa()"
              (zapisz)="wyslij(m.akcja, $event)"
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
  `,
})
export class ZakupKsefKarta implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly pliki = inject(PlikiZSerwera);

  protected readonly faktura = signal<FakturaZakupuKsef | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wynik = signal<WynikImportuKsef | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  private readonly wybrana = signal<AkcjaZasobu | null>(null);
  private readonly meta = signal<MetadaneZakupowKsef | null>(null);
  private readonly lista = signal<MetadaneListy | null>(null);

  protected readonly wartosci = computed(() => ({
    kategoria: this.meta()?.domyslnaKategoria ?? '',
  }));

  /** Formularz wybranej akcji: kategoria (i przyczyna korekty) przy imporcie, powód przy pominięciu. */
  protected readonly formularz = computed(() => {
    const [a, m] = [this.wybrana(), this.meta()];
    if (!a || !m) {
      return null;
    }
    return a.id === 'pomin'
      ? {
          akcja: a,
          zasob: 'ksef.zakup_pomin',
          pola: m.pominiecie,
          uklad: m.ukladPominiecia?.uklad ?? null,
        }
      : {
          akcja: a,
          zasob: 'ksef.zakup_importuj',
          pola: m.import,
          uklad: m.ukladImportu?.uklad ?? null,
        };
  });

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected etykieta(kolumna: string, wartosc: string): string {
    const opcje = this.lista()?.columns.find((c) => c.name === kolumna)?.options;
    return opcje?.find((o) => o.value === wartosc)?.label ?? wartosc;
  }

  protected czas(wartosc: string): string {
    return new Date(wartosc).toLocaleString('pl-PL');
  }

  protected wczytaj(): Promise<void> {
    return this.obsluz(() => this.pobierz());
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    this.bladFormularza.set(null);
    this.wynik.set(null);
    if (a.method === 'GET') {
      await this.obsluz(() => this.pliki.pobierz(a.href, 'faktura.xml'));
    } else if (
      a.id === 'pomin' ||
      (a.id === 'importuj' && !this.faktura()?.wprowadzonyDokumentId)
    ) {
      this.wybrana.update((w) => (w?.id === a.id ? null : a));
    } else {
      await this.obsluz(() => this.wykonaj(a, {}));
    }
  }

  protected async wyslij(a: AkcjaZasobu, dane: Record<string, unknown>): Promise<void> {
    this.bladFormularza.set(null);
    await this.obsluz(
      () => this.wykonaj(a, dane),
      (b) => this.bladFormularza.set(b),
    );
  }

  private async wykonaj(a: AkcjaZasobu, dane: Record<string, unknown>): Promise<void> {
    const odp = await firstValueFrom(
      this.http.request<WynikImportuKsef>(a.method, a.href, {
        body: dane,
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
    this.wybrana.set(null);
    this.wynik.set(a.id === 'importuj' ? odp : null);
    await this.pobierz();
  }

  private async pobierz(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    const [lista, meta, odp] = await Promise.all([
      firstValueFrom(this.http.get<MetadaneListy>(`${URL}/metadane-listy`)),
      firstValueFrom(this.http.get<MetadaneZakupowKsef>(`${URL}/metadane?id=${id}`)),
      firstValueFrom(this.http.get<OdpowiedzZAkcjami<FakturaZakupuKsef>>(`${URL}/${id}`)),
    ]);
    this.lista.set(lista);
    this.meta.set(meta);
    this.faktura.set(odp.data);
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
      blad(mapujProblem(err, this.formularz()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
