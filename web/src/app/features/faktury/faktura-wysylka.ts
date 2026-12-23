import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';

export interface WysylkaFaktury {
  id: string;
  adres: string;
  temat: string;
  jezyk: string;
  status: string;
  zleconoO: string;
  zakonczonoO: string | null;
  blad: string | null;
}

export function etykietaStatusuWysylki(status: string): string {
  switch (status) {
    case 'Oczekuje':
      return $localize`w kolejce`;
    case 'Wyslana':
      return $localize`wysłana`;
    case 'Nieudana':
      return $localize`nieudana`;
    default:
      return status;
  }
}

/** Wysyłka faktury albo innego dokumentu e-mailem (układ `faktura.wysylka`): propozycja treści z serwera, wysłanie do kolejki i historia wysyłek. */
@Component({
  selector: 'mkp-faktura-wysylka',
  imports: [DatePipe, MatButtonModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section aria-labelledby="wysylka-naglowek">
      <h2 id="wysylka-naglowek" i18n>Wysyłka e-mailem</h2>
      @if (komunikat(); as k) {
        <p role="status">{{ k }}</p>
      }
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
        @for (e of b.bledyOgolne; track e) {
          <p class="blad" role="alert">{{ e }}</p>
        }
      }
      @if (meta(); as m) {
        <mkp-dostosuj-widok zasob="faktura.wysylka" (zapisano)="wczytajMetadane()" />
        <mkp-dynamic-form
          #formularz
          [pola]="m.pola"
          [uklad]="m.uklad?.uklad ?? null"
          [wartosci]="propozycja()"
          [bledySerwera]="blad()"
          [tylkoPola]="true"
        />
        <p i18n>Dokument zostanie dołączony jako plik PDF.</p>
        <div class="przyciski">
          <button mat-flat-button type="button" [disabled]="trwa()" (click)="wyslij()" i18n>
            Wyślij
          </button>
          @if (zmianaJezyka()) {
            <button mat-button type="button" [disabled]="trwa()" (click)="wczytajTresc()" i18n>
              Wczytaj treść w wybranym języku
            </button>
          }
          <button mat-button type="button" (click)="zamknij.emit()" i18n>Zamknij</button>
        </div>
      }
      @if (historia().length > 0) {
        <h3 i18n>Historia wysyłek</h3>
        <ul>
          @for (w of historia(); track w.id) {
            <li>
              {{ w.zleconoO | date: 'yyyy-MM-dd HH:mm' }} — {{ w.adres }}: {{ status(w.status) }}
              @if (w.blad) {
                <span class="blad">{{ w.blad }}</span>
              }
            </li>
          }
        </ul>
        <button mat-button type="button" [disabled]="trwa()" (click)="odswiez()" i18n>
          Odśwież historię
        </button>
      }
    </section>
  `,
  styles: `
    .przyciski {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class FakturaWysylka implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly formularz = viewChild<DynamicForm>('formularz');

  readonly fakturaId = input('');
  /** Adres zasobu z końcówkami `wysylki` i `wyslij-email`; domyślnie faktura. */
  readonly zasobUrl = input<string | null>(null);
  /** Język treści można zmienić tylko tam, gdzie wydruk nie ma go na stałe. */
  readonly zmianaJezyka = input(true);
  readonly zamknij = output<void>();

  protected readonly meta = signal<{
    pola: MetadanePola[];
    uklad?: UkladZastosowany | null;
  } | null>(null);
  protected readonly propozycja = signal<Record<string, unknown> | null>(null);
  protected readonly historia = signal<WysylkaFaktury[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly status = etykietaStatusuWysylki;
  private readonly url = computed(() => this.zasobUrl() ?? `/api/v1/faktury/${this.fakturaId()}`);

  ngOnInit(): void {
    void this.wykonaj(async () => {
      await this.wczytajPropozycje(null);
      await this.wczytajMetadane();
      await this.wczytajHistorie();
    });
  }

  protected async wczytajMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(
        this.http.get<{ pola: MetadanePola[] }>('/api/v1/faktury/wysylka/metadane-formularza'),
      ),
    );
  }

  /** Zmienia temat i treść na propozycję w języku z formularza; wpisane adresy zostają. */
  protected async wczytajTresc(): Promise<void> {
    const w = this.formularz()?.zbierz();
    await this.wykonaj(async () => {
      await this.wczytajPropozycje((w?.['jezyk'] as string | null) ?? null);
      if (w?.['adresy']) {
        this.propozycja.update((p) => ({ ...p, adresy: w['adresy'] }));
      }
    });
  }

  protected async wyslij(): Promise<void> {
    const dane = this.formularz()?.zbierz();
    if (!dane) {
      return;
    }
    await this.wykonaj(async () => {
      await firstValueFrom(
        this.http.post(`${this.url()}/wyslij-email`, dane, {
          headers: { 'Idempotency-Key': crypto.randomUUID() },
        }),
      );
      this.komunikat.set($localize`Wiadomość czeka na wysłanie. Wynik pojawi się w historii.`);
      await this.wczytajHistorie();
    });
  }

  protected async odswiez(): Promise<void> {
    await this.wykonaj(() => this.wczytajHistorie());
  }

  private async wczytajPropozycje(jezyk: string | null): Promise<void> {
    this.propozycja.set(
      await firstValueFrom(
        this.http.get<Record<string, unknown>>(`${this.url()}/wysylki/propozycja`, {
          params: jezyk ? { jezyk } : {},
        }),
      ),
    );
  }

  private async wczytajHistorie(): Promise<void> {
    this.historia.set(
      await firstValueFrom(this.http.get<WysylkaFaktury[]>(`${this.url()}/wysylki`)),
    );
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
