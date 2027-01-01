import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { KorektyVatPojazdu, PojazdyService } from '../../core/pojazdy/pojazdy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/** Korekty VAT od zakupu samochodu; sekcja znika, gdy pojazdu nie dotyczą. Kwoty i miesiące liczy serwer. */
@Component({
  selector: 'mkp-korekty-vat',
  imports: [MatButtonModule, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (blad(); as b) {
      <p class="blad" role="alert">{{ b.komunikat }}</p>
    }
    @if (stan(); as s) {
      @if (s.pozycje.length > 0 || s.uwagi.length > 0) {
        <h2 i18n>Korekta VAT od zakupu</h2>
        @for (u of s.uwagi; track u) {
          <p role="note">{{ u }}</p>
        }
        @if (s.pozycje.length > 0) {
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Korekty VAT od zakupu"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Miesiąc</th>
                  <th scope="col" i18n>Zmiana odliczenia</th>
                  <th scope="col" i18n>Pozostało miesięcy</th>
                  <th scope="col" class="kwota" i18n>Korekta</th>
                  <th scope="col" class="kwota" i18n>Do ujęcia</th>
                  <th scope="col"><span class="cdk-visually-hidden" i18n>Działania</span></th>
                </tr>
              </thead>
              <tbody>
                @for (k of s.pozycje; track k.miesiac) {
                  <tr>
                    <td>{{ k.miesiac }}</td>
                    <td>
                      @if (k.procentPrzed !== null) {
                        {{ k.procentPrzed }}% → {{ k.procentPo }}%
                        @if (k.sprzedaz) {
                          (<ng-container i18n>sprzedaż</ng-container>)
                        }
                      } @else {
                        <ng-container i18n>już nie wynika z karty</ng-container>
                      }
                    </td>
                    <td>
                      @if (k.pozostaloMiesiecy !== null) {
                        {{ k.pozostaloMiesiecy }} / {{ k.okresMiesiecy }}
                      }
                    </td>
                    <td class="kwota">{{ k.kwota | kwota }}</td>
                    <td class="kwota">{{ k.doUjecia | kwota }}</td>
                    <td>
                      @if (doUjecia(k.doUjecia)) {
                        <button
                          mat-stroked-button
                          type="button"
                          [disabled]="trwa()"
                          (click)="ujmij(k.miesiac)"
                          i18n
                        >
                          Dodaj do ewidencji VAT
                        </button>
                      } @else {
                        <ng-container i18n>ujęta</ng-container>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    }
  `,
  styles: `
    .kwota {
      text-align: right;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KorektyVat {
  private readonly api = inject(PojazdyService);
  private readonly potwierdzenie = inject(Potwierdzenie);

  readonly pojazdId = input.required<string>();
  /** Zmiana wymusza ponowne wczytanie po zapisie na karcie. */
  readonly wersja = input(0);

  protected readonly stan = signal<KorektyVatPojazdu | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);

  constructor() {
    effect(() => {
      this.wersja();
      void this.wykonaj(this.api.korektyVat(this.pojazdId()));
    });
  }

  protected doUjecia(kwota: string): boolean {
    return Number(kwota) !== 0;
  }

  protected async ujmij(miesiac: string): Promise<void> {
    const pytanie = $localize`Dodać korektę za ${miesiac} do ewidencji zakupu VAT? Wejdzie do rozliczenia tego miesiąca.`;
    if (await this.potwierdzenie.zapytaj(pytanie)) {
      await this.wykonaj(this.api.ujmijKorekteVat(this.pojazdId(), miesiac));
    }
  }

  private async wykonaj(zadanie: Promise<KorektyVatPojazdu>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      this.stan.set(await zadanie);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
