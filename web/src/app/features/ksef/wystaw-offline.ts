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
} from '@angular/core';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import type { FakturaOfflineKsef, PropozycjaOfflineKsef } from './ksef-model';

/** Wystawienie faktury w trybie offline: dozwolone tryby z terminami i jawna informacja, że to zlecenie przesłania do KSeF. */
@Component({
  selector: 'mkp-wystaw-offline',
  imports: [MatButtonModule, DataPipe, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section aria-labelledby="offline-naglowek">
      <h2 id="offline-naglowek" i18n>Wystawienie w trybie offline</h2>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b.komunikat }}</p>
      }
      @if (propozycja(); as p) {
        @if (p.przeszkoda) {
          <p class="blad" role="note">{{ p.przeszkoda }}</p>
        } @else {
          <p role="note">
            <strong i18n>Wystawienie offline to zlecenie przesłania faktury do KSeF.</strong>
            <ng-container i18n>
              Program prześle ją sam, gdy tylko KSeF będzie dostępny — nie zapyta drugi raz. Treści
              pliku nie da się już zmienić.
            </ng-container>
          </p>
          <ul>
            @for (t of p.tryby; track t.tryb) {
              <li>
                {{ etykieta(t.tryb) }} ({{ t.podstawa }}):
                @if (t.termin) {
                  <ng-container i18n>termin przesłania {{ t.termin | data }}</ng-container>
                } @else {
                  <ng-container i18n>termin liczy się od końca zdarzenia</ng-container>
                }
                @if (t.komunikat) {
                  — {{ t.komunikat }}
                }
              </li>
            }
          </ul>
          @if (offline24()) {
            <p i18n>
              W trybie offline24 nabywca z NIP otrzymuje fakturę w KSeF. Wydruk z dwoma kodami QR
              przekaż nabywcy bez NIP oraz każdemu, kto nie korzysta z KSeF.
            </p>
          }
          <mkp-dostosuj-widok zasob="ksef.offline_wystaw" (zapisano)="wczytaj()" />
          <mkp-dynamic-form
            [pola]="pola()"
            [uklad]="p.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="bladFormularza()"
            [etykieta]="przycisk"
            [trwa]="trwa()"
            (zapisz)="wystaw($event)"
          />
        }
      }
      <button mat-button type="button" (click)="zamknij.emit()" i18n>Zamknij</button>
    </section>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class WystawOffline implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  /** Jeden klucz na otwarty panel: powtórzenie po zerwanym połączeniu nie zleci faktury drugi raz. */
  private readonly klucz = crypto.randomUUID();

  readonly fakturaId = input.required<string>();
  readonly zamknij = output();

  protected readonly przycisk = $localize`Wystaw offline i zleć przesłanie`;
  protected readonly propozycja = signal<PropozycjaOfflineKsef | null>(null);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);

  protected readonly offline24 = computed(
    () => this.propozycja()?.tryby.some((t) => t.tryb === 'Offline24') ?? false,
  );
  protected readonly wartosci = computed(() => ({ tryb: this.propozycja()?.zalecany ?? '' }));
  /** Lista trybów zawężona do dozwolonych w dniu wystawienia faktury. */
  protected readonly pola = computed(() => {
    const p = this.propozycja();
    const dozwolone = new Set(p?.tryby.map((t) => t.tryb));
    return (p?.pola ?? []).map((pole) =>
      pole.name === 'tryb'
        ? { ...pole, options: pole.options?.filter((o) => dozwolone.has(o.value)) ?? null }
        : pole,
    );
  });

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected etykieta(tryb: string): string {
    const opcje = this.propozycja()?.pola.find((p) => p.name === 'tryb')?.options;
    return opcje?.find((o) => o.value === tryb)?.label ?? tryb;
  }

  protected async wczytaj(): Promise<void> {
    this.blad.set(null);
    try {
      this.propozycja.set(
        await firstValueFrom(
          this.http.get<PropozycjaOfflineKsef>(`/api/v1/faktury/${this.fakturaId()}/ksef/offline`),
        ),
      );
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async wystaw(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.bladFormularza.set(null);
    try {
      const f = await firstValueFrom(
        this.http.post<FakturaOfflineKsef>(
          `/api/v1/faktury/${this.fakturaId()}/ksef/wystaw-offline`,
          dane,
          { headers: { 'Idempotency-Key': this.klucz } },
        ),
      );
      await this.router.navigate(['/ksef/offline', f.id]);
    } catch (err) {
      this.bladFormularza.set(mapujProblem(err, ['tryb', 'uzasadnienie']));
    } finally {
      this.trwa.set(false);
    }
  }
}
