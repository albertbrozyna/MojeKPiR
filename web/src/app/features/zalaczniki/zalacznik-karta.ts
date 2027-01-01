import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import {
  KartaZalacznika,
  WersjaZalacznika,
  ZalacznikiService,
  formatujRozmiar,
} from '../../core/zalaczniki/zalaczniki.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { ActionBar } from '../../shared/ui/action-bar';

/** Akcje z własnymi polami na karcie; pozostałe (także dodane konfiguracją) pokazuje pasek akcji. */
const AKCJE_KARTY = ['pobierz', 'edytuj', 'nowa-wersja', 'retencja'];

/** Lista tagów z pola tekstowego: oddzielone przecinkiem, bez pustych i powtórzeń (serwer normalizuje wielkość liter). */
export function tagiZTekstu(tekst: string): string[] {
  const wynik = new Map<string, string>();
  for (const t of tekst.split(',').map((x) => x.trim())) {
    if (t && !wynik.has(t.toLowerCase())) {
      wynik.set(t.toLowerCase(), t);
    }
  }
  return [...wynik.values()];
}

/** Karta pliku: właściciel, opis i tagi, historia wersji ze skanem, retencja, usunięcie. Dostępność akcji ustala serwer (`_actions`). */
@Component({
  selector: 'mkp-zalacznik-karta',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    ActionBar,
    DataPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (karta(); as k) {
            {{ k.zalacznik.nazwa }}
          } @else {
            <ng-container i18n>Załącznik</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/zalaczniki" i18n>Wszystkie załączniki</a>
        @if (blad(); as b) {
          <p class="blad" role="alert" data-testid="blad">
            {{ b.komunikat }}
            @for (o of b.bledyOgolne; track $index) {
              {{ o }}
            }
          </p>
        }
        @if (komunikat(); as m) {
          <p role="status">{{ m }}</p>
        }
        @if (karta(); as k) {
          <p>
            {{ k.wlascicielNazwa }}:
            @if (k.wlascicielSciezka; as s) {
              <a [routerLink]="s">{{ k.wlascicielEtykieta || pokaz }}</a>
            } @else {
              {{ k.wlascicielEtykieta || '—' }}
            }
          </p>
          @if (k.zalacznik.usuniety) {
            <p class="blad" i18n>Plik jest usunięty.</p>
          }
          @if (kwarantanna()) {
            <p class="blad" role="note" data-testid="kwarantanna" i18n>
              Co najmniej jedna wersja jest w kwarantannie: skaner wykrył zagrożenie i program nie
              udostępnia jej treści.
            </p>
          }
          <mkp-action-bar
            [akcje]="akcjePaska()"
            (wykonano)="poAkcji($event)"
            (blad)="blad.set($event)"
          />

          <h2 i18n>Opis i tagi</h2>
          <form (ngSubmit)="zapiszOpis(k)" class="pola">
            <mat-form-field appearance="outline">
              <mat-label i18n>Opis</mat-label>
              <textarea
                matInput
                name="opis"
                maxlength="1000"
                rows="2"
                [(ngModel)]="opis"
                [disabled]="!dostepna('edytuj')"
              ></textarea>
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Tagi (oddzielone przecinkami)</mat-label>
              <input matInput name="tagi" [(ngModel)]="tagi" [disabled]="!dostepna('edytuj')" />
            </mat-form-field>
            @if (akcja('edytuj'); as a) {
              <button mat-flat-button type="submit" [disabled]="!a.enabled || zajety()">
                {{ a.label }}
              </button>
              @if (!a.enabled && a.disabledReason) {
                <span>{{ a.disabledReason }}</span>
              }
            }
          </form>

          <h2 i18n>Wersje</h2>
          <ul class="wersje">
            @for (w of k.zalacznik.wersje ?? []; track w.numer) {
              <li [attr.data-testid]="'wersja-' + w.numer">
                <strong>v{{ w.numer }}</strong>
                <span>{{ w.nazwa }}</span>
                <span>{{ rozmiar(w.rozmiar) }}</span>
                <span>{{ w.dodanoO.slice(0, 10) | data }}</span>
                @if (w.wKwarantannie) {
                  <span class="blad" i18n>Kwarantanna</span>
                } @else if (w.statusSkanu === 'Nieprzeskanowany') {
                  <span i18n>Nieprzeskanowana</span>
                } @else {
                  <span i18n>Bez zagrożeń</span>
                }
                @if (!w.wKwarantannie) {
                  <button
                    mat-button
                    type="button"
                    [disabled]="zajety()"
                    (click)="pobierz(k, w)"
                    [attr.aria-label]="etykietaPobrania(w)"
                    i18n
                  >
                    Pobierz
                  </button>
                }
                @if (dostepna('skanuj') && w.numer !== k.zalacznik.aktualnaWersja) {
                  <button
                    mat-button
                    type="button"
                    [disabled]="zajety()"
                    (click)="skanuj(k, w)"
                    [attr.aria-label]="etykietaSkanu(w)"
                    i18n
                  >
                    Przeskanuj
                  </button>
                }
              </li>
            }
          </ul>
          @if (dostepna('nowa-wersja')) {
            <label class="plik">
              <span>{{ akcja('nowa-wersja')?.label }}</span>
              <input
                type="file"
                [accept]="k.dozwoloneTypy.join(',')"
                [disabled]="zajety()"
                (change)="nowaWersja(k, $event)"
                data-testid="nowa-wersja"
              />
              <small i18n>Do {{ rozmiar(k.maksRozmiarBajtow) }}.</small>
            </label>
            @if (postep() !== null) {
              <progress
                max="100"
                [value]="postep()"
                aria-label="Postęp wysyłania"
                i18n-aria-label
              ></progress>
            }
          }

          <h2 i18n>Okres przechowywania</h2>
          @if (k.zalacznik.retencjaDo; as r) {
            <p>
              <ng-container i18n>Plik należy przechowywać do</ng-container> {{ r | data }}.
              @if (k.retencjaMinela) {
                <ng-container i18n>Ten termin minął.</ng-container>
              }
            </p>
          } @else {
            <p i18n>Nie ustawiono okresu przechowywania.</p>
          }
          @if (akcja('retencja'); as a) {
            <form (ngSubmit)="zapiszRetencje(k)" class="pola">
              <mat-form-field appearance="outline">
                <mat-label i18n>Przechowuj do</mat-label>
                <input
                  matInput
                  type="date"
                  name="retencja"
                  [(ngModel)]="retencja"
                  [disabled]="!a.enabled"
                />
              </mat-form-field>
              <button mat-stroked-button type="submit" [disabled]="!a.enabled || zajety()">
                {{ a.label }}
              </button>
              <span i18n>Trwającego okresu nie można skrócić.</span>
            </form>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .pola,
    .wersje li {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
    }
    .pola mat-form-field {
      flex: 1 1 240px;
      max-width: 480px;
    }
    .wersje {
      list-style: none;
      padding: 0;
    }
    .plik {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    h1,
    .wersje span {
      overflow-wrap: anywhere;
    }
  `,
})
export class ZalacznikKarta {
  private readonly api = inject(ZalacznikiService);
  private readonly pliki = inject(PlikiZSerwera);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  protected readonly pokaz = $localize`Pokaż`;
  protected readonly rozmiar = formatujRozmiar;
  protected readonly karta = signal<KartaZalacznika | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal('');
  protected readonly zajety = signal(false);
  protected readonly postep = signal<number | null>(null);
  protected readonly opis = signal('');
  protected readonly tagi = signal('');
  protected readonly retencja = signal('');

  protected readonly akcjePaska = computed(() =>
    this.akcje().filter((a) => !AKCJE_KARTY.includes(a.id)),
  );
  protected readonly kwarantanna = computed(
    () => this.karta()?.zalacznik.wersje?.some((w) => w.wKwarantannie) ?? false,
  );

  constructor() {
    void this.wykonaj(() => this.wczytaj());
  }

  protected akcja(id: string): AkcjaZasobu | undefined {
    return this.akcje().find((a) => a.id === id);
  }

  protected dostepna(id: string): boolean {
    return this.akcja(id)?.enabled === true;
  }

  protected etykietaPobrania(w: WersjaZalacznika): string {
    return $localize`Pobierz wersję ${w.numer}`;
  }

  protected etykietaSkanu(w: WersjaZalacznika): string {
    return $localize`Przeskanuj wersję ${w.numer}`;
  }

  protected async poAkcji(a: AkcjaZasobu): Promise<void> {
    await this.wykonaj(() => this.wczytaj(), $localize`Wykonano: ${a.label}`);
  }

  protected zapiszOpis(k: KartaZalacznika): Promise<void> {
    return this.zmien(
      () =>
        this.api.ustawTagi(k.zalacznik.id, tagiZTekstu(this.tagi()), this.opis().trim() || null),
      $localize`Zapisano opis i tagi.`,
    );
  }

  protected zapiszRetencje(k: KartaZalacznika): Promise<void> {
    return this.zmien(
      () => this.api.ustawRetencje(k.zalacznik.id, this.retencja() || null),
      $localize`Zapisano okres przechowywania.`,
    );
  }

  protected skanuj(k: KartaZalacznika, w: WersjaZalacznika): Promise<void> {
    return this.zmien(
      () => this.api.skanuj(k.zalacznik.id, w.numer),
      $localize`Przeskanowano wersję ${w.numer}.`,
    );
  }

  protected pobierz(k: KartaZalacznika, w: WersjaZalacznika): Promise<void> {
    return this.wykonaj(() =>
      this.pliki.pobierz(this.api.adresTresci(k.zalacznik.id, w.numer), w.nazwa),
    );
  }

  protected async nowaWersja(k: KartaZalacznika, e: Event): Promise<void> {
    const pole = e.target as HTMLInputElement;
    const plik = pole.files?.[0];
    pole.value = '';
    if (!plik) {
      return;
    }
    await this.zmien(
      () =>
        new Promise<void>((resolve, reject) =>
          this.api.nowaWersja(k.zalacznik.id, plik).subscribe({
            next: (z) => z.rodzaj === 'postep' && this.postep.set(z.procent),
            error: reject,
            complete: resolve,
          }),
        ),
      $localize`Dodano nową wersję.`,
    );
    this.postep.set(null);
  }

  private zmien(operacja: () => Promise<unknown>, komunikat: string): Promise<void> {
    return this.wykonaj(async () => {
      await operacja();
      await this.wczytaj();
    }, komunikat);
  }

  private async wczytaj(): Promise<void> {
    const odp = await this.api.karta(this.id);
    this.karta.set(odp.data);
    this.akcje.set(odp._actions);
    this.opis.set(odp.data.zalacznik.opis ?? '');
    this.tagi.set((odp.data.zalacznik.tagi ?? []).join(', '));
    this.retencja.set(odp.data.zalacznik.retencjaDo ?? '');
  }

  private async wykonaj(operacja: () => Promise<unknown>, komunikat = ''): Promise<void> {
    this.zajety.set(true);
    this.blad.set(null);
    this.komunikat.set('');
    try {
      await operacja();
      this.komunikat.set(komunikat);
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.zajety.set(false);
    }
  }
}
