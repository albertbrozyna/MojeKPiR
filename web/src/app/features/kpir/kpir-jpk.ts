import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { JpkService, MetadaneGenerowaniaJpk, PlikJpk } from '../../core/kpir/jpk.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Cel „na żądanie” (element CelZlozenia schematu). */
const CEL_NA_ZADANIE = '0';

/**
 * Wartości początkowe formularza generowania: złożenie roczne za poprzedni rok. Dane podatnika uzupełnia serwer z profilu firmy,
 * a znacznik metody kasowej — z ewidencji metody kasowej (ADR-071), więc formularz ich nie ustawia.
 */
export function wartosciGenerowania(dzis: Date): Record<string, unknown> {
  return { celZlozenia: '1', rok: String(dzis.getFullYear() - 1) };
}

/**
 * Zlecenie z payloadu formularza: plik „na żądanie” za zakres dat nie może mieć roku (API przyjmuje rok albo daty),
 * więc przy podanych datach rok jest pomijany; pozostałe reguły okresu i danych podatnika egzekwuje serwer.
 */
export function zlecenieZPayloadu(payload: Record<string, unknown>): Record<string, unknown> {
  const zakres = payload['dataOd'] || payload['dataDo'];
  return String(payload['celZlozenia']) === CEL_NA_ZADANIE && zakres
    ? { ...payload, rok: null }
    : payload;
}

/**
 * JPK_PKPIR: formularz generowania z metadanych (`kpir/jpk/metadane-generowania`, zasób układu `kpir.jpk.generowanie`) i lista plików
 * z metadanych (`kpir.jpk.lista`); operacje na pliku (walidacja, pobranie, zatwierdzenie, wysłanie) — na ekranie pliku wg `_actions`.
 */
@Component({
  selector: 'mkp-kpir-jpk',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicForm, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>JPK_PKPIR</h1></mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">
            {{ k }}
            @if (wygenerowany(); as p) {
              <a [routerLink]="['/kpir/jpk', p.id]" i18n>Otwórz plik</a>
            }
          </p>
        }
        @if (bladMetadanych(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }

        <h2 i18n>Generowanie pliku</h2>
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="kpir.jpk.generowanie" (zapisano)="zaladujMetadane()" />
          </div>
          @if (m.danePodatnikaZProfilu) {
            <p class="info" i18n>
              Dane podatnika do nagłówka pochodzą z profilu firmy, a znacznik metody kasowej — z
              ewidencji metody kasowej.
            </p>
          } @else {
            <p class="info">
              <span i18n
                >Uzupełnij dane podatnika w profilu firmy, aby nie wpisywać ich przy każdym
                generowaniu.</span
              >
              <a routerLink="/firma" i18n>Przejdź do danych firmy</a>
            </p>
          }
          <mkp-dynamic-form
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            etykieta="Generuj"
            i18n-etykieta
            (zapisz)="generuj($event)"
          />
        }

        @if (ostrzezeniaGenerowania().length > 0) {
          <h3 i18n>Ostrzeżenia generowania</h3>
          <ul>
            @for (o of ostrzezeniaGenerowania(); track o) {
              <li>{{ o }}</li>
            }
          </ul>
        }

        <h2 i18n>Pliki</h2>
        <div class="pasek">
          <mkp-dostosuj-widok zasob="kpir.jpk.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        </div>
        <!-- Zmiana licznika odtwarza listę (nowy układ albo nowy plik). -->
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kpir/jpk/metadane-listy"
            daneUrl="/api/v1/kpir/jpk"
            kluczPreferencji="kpir-jpk"
            linkWiersza="/kpir/jpk"
          />
        }
        <a mat-button routerLink="/kpir/rok" i18n>Dochód roczny i zamknięcie roku</a>
        <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      margin: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KpirJpk implements OnInit {
  private readonly api = inject(JpkService);

  protected readonly wartosci = wartosciGenerowania(new Date());
  protected readonly meta = signal<MetadaneGenerowaniaJpk | null>(null);
  protected readonly odswiez = signal(0);
  protected readonly ostrzezeniaGenerowania = signal<string[]>([]);
  protected readonly wygenerowany = signal<PlikJpk | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladMetadanych = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  async ngOnInit(): Promise<void> {
    await this.zaladujMetadane();
  }

  protected async zaladujMetadane(): Promise<void> {
    this.bladMetadanych.set(null);
    try {
      this.meta.set(await this.api.metadaneGenerowania());
    } catch (err) {
      this.bladMetadanych.set(mapujProblem(err, []));
    }
  }

  protected async generuj(payload: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      const wynik = await this.api.generuj(zlecenieZPayloadu(payload));
      this.ostrzezeniaGenerowania.set(wynik.ostrzezenia);
      this.wygenerowany.set(wynik.plik);
      this.komunikat.set($localize`Plik JPK wygenerowany i zapisany w archiwum.`);
      this.odswiez.update((n) => n + 1);
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          (this.meta()?.pola ?? []).map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
