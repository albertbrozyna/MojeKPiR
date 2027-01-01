import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { problemZBledu } from '../../core/auth/problem';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import {
  WSKAZOWKI_ZALACZNIKOW,
  Zalacznik,
  ZalacznikiService,
  ZdarzenieWysylki,
  formatujRozmiar,
  sprawdzPlik,
} from '../../core/zalaczniki/zalaczniki.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { PotwierdzenieDialog } from '../../shared/ui/potwierdzenie-dialog';
import { Observable } from 'rxjs';
import { TYPY_ODCZYTU_DANYCH } from '../../core/ocr/ocr.service';
import { OcrSzkic } from './ocr-szkic';

/** Identyfikatory akcji backendu (rejestr akcji załączników, ADR-049). */
export const AKCJA_LISTA_ZALACZNIKOW = 'zalaczniki';
export const AKCJA_DODAJ_ZALACZNIK = 'dodaj-zalacznik';
/** Akcje obsługiwane przez panel — karta zasobu nie pokazuje ich drugi raz w pasku akcji. */
export const AKCJE_ZALACZNIKOW: ReadonlySet<string> = new Set([
  AKCJA_LISTA_ZALACZNIKOW,
  AKCJA_DODAJ_ZALACZNIK,
]);

/**
 * Panel załączników zasobu-właściciela (np. kontrahenta). Widoczność i dostępność sterują `_actions` z serwera:
 * brak akcji „Załączniki” = brak panelu; akcja „Dodaj załącznik” wyłączona = brak wysyłania (z powodem od serwera).
 * Rozmiar/typ sprawdzane po stronie klienta są wyłącznie wskazówką — decyduje serwer (413/415, skan AV).
 */
@Component({
  selector: 'mkp-zalaczniki-panel',
  imports: [FormsModule, MatButtonModule, MatCheckboxModule, RouterLink, DataPipe, OcrSzkic],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (lista(); as akcjaLista) {
      <section aria-labelledby="zalaczniki-naglowek">
        <h2 id="zalaczniki-naglowek" i18n>Załączniki</h2>
        @if (dodawanie(); as akcjaDodaj) {
          <div
            class="strefa"
            [class.nad]="nad()"
            (dragover)="przeciagnij($event, true)"
            (dragleave)="przeciagnij($event, false)"
            (drop)="upusc($event)"
          >
            @if (akcjaDodaj.enabled) {
              <label>
                <span i18n>Dodaj plik (lub przeciągnij tutaj)</span>
                <input
                  #wybor
                  type="file"
                  [accept]="rozszerzenia"
                  [disabled]="trwa()"
                  (change)="wybrano($event)"
                />
              </label>
              <p class="podpowiedz" i18n>
                Dozwolone: PDF, JPEG, PNG, tekst; do {{ limit }}. Ostateczną decyzję podejmuje
                serwer.
              </p>
            } @else {
              <p>{{ akcjaDodaj.disabledReason ?? akcjaDodaj.label }}</p>
            }
          </div>
        }
        @if (postep() !== null) {
          <progress
            max="100"
            [value]="postep()"
            aria-label="Postęp wysyłania"
            i18n-aria-label
          ></progress>
          <span>{{ postep() }}%</span>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <mat-checkbox [ngModel]="usuniete()" (ngModelChange)="przelaczUsuniete($event)" i18n>
          Pokaż usunięte
        </mat-checkbox>
        <input
          #nowaWersjaWybor
          type="file"
          class="ukryty"
          [accept]="rozszerzenia"
          tabindex="-1"
          aria-hidden="true"
          (change)="wybranoWersje($event)"
        />
        <ul class="lista">
          @for (z of elementy(); track z.id) {
            <li [class.usuniety]="z.usuniety">
              <div class="wiersz">
                <strong>{{ z.nazwa }}</strong>
                <span>
                  v{{ z.aktualnaWersja }} · {{ rozmiar(z.rozmiar) }} · {{ z.typTresci }}
                </span>
                @if (z.statusSkanu === 'Nieprzeskanowany') {
                  <span class="ostrzezenie" role="note" i18n>Nieprzeskanowany antywirusem</span>
                } @else if (z.statusSkanu === 'Zainfekowany') {
                  <span class="blad" role="note" i18n>Wykryto zagrożenie</span>
                }
                @if (z.usuniety) {
                  <em i18n>usunięty</em>
                }
                @if (z.retencjaDo) {
                  <span i18n>Retencja do {{ z.retencjaDo | data }}</span>
                }
              </div>
              <div class="przyciski">
                <button mat-button type="button" (click)="pobierz(z)" i18n>Pobierz</button>
                @if (!z.usuniety) {
                  <button
                    mat-button
                    type="button"
                    [disabled]="!mozeDodawac() || trwa()"
                    (click)="wybierzNowaWersje(z)"
                    i18n
                  >
                    Nowa wersja
                  </button>
                  @if (mozeOdczytac(z)) {
                    <button mat-button type="button" (click)="ocrId.set(z.id)" i18n>
                      Odczytaj dane
                    </button>
                  }
                  <button mat-button type="button" (click)="usun(z)" i18n>Usuń</button>
                } @else {
                  <button mat-button type="button" (click)="przywroc(z)" i18n>Przywróć</button>
                }
                <button mat-button type="button" (click)="przelaczSzczegoly(z)" i18n>
                  Wersje i retencja
                </button>
                <a mat-button [routerLink]="['/zalaczniki', z.id]" i18n>Opis i tagi</a>
              </div>
              @if (ocrId() === z.id) {
                <mkp-ocr-szkic [zalacznik]="z" (zamknij)="ocrId.set(null)" />
              }
              @if (rozwiniete() === z.id) {
                <div class="szczegoly">
                  <ul>
                    @for (w of z.wersje ?? []; track w.numer) {
                      <li>
                        v{{ w.numer }}: {{ w.nazwa }} ({{ rozmiar(w.rozmiar) }})
                        <button
                          mat-button
                          type="button"
                          (click)="pobierz(z, w.numer)"
                          [attr.aria-label]="'Pobierz wersję ' + w.numer"
                        >
                          Pobierz
                        </button>
                      </li>
                    }
                  </ul>
                  <label>
                    <span i18n>Przechowuj do (retencja)</span>
                    <input
                      type="date"
                      [ngModel]="z.retencjaDo"
                      (ngModelChange)="retencja.set($event)"
                    />
                  </label>
                  <button mat-button type="button" (click)="zapiszRetencje(z)" i18n>
                    Zapisz retencję
                  </button>
                </div>
              }
            </li>
          } @empty {
            <li i18n>Brak załączników.</li>
          }
        </ul>
      </section>
    }
  `,
  styles: `
    .strefa {
      border: 2px dashed var(--mat-sys-outline);
      padding: 16px;
      border-radius: 8px;
    }
    .strefa.nad {
      background: var(--mat-sys-surface-container-high);
    }
    .podpowiedz {
      margin: 4px 0 0;
      font-size: 0.85em;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .ostrzezenie {
      color: var(--mat-sys-tertiary);
    }
    .lista {
      list-style: none;
      padding: 0;
    }
    .lista > li {
      padding: 8px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
    .usuniety {
      opacity: 0.7;
    }
    .wiersz {
      display: flex;
      gap: 12px;
      flex-wrap: wrap;
      align-items: baseline;
    }
    .ukryty {
      display: none;
    }
  `,
})
export class ZalacznikiPanel {
  private readonly api = inject(ZalacznikiService);
  private readonly dialog = inject(MatDialog);

  readonly wlascicielTyp = input.required<string>();
  readonly wlascicielId = input.required<string>();
  /** Pełna lista `_actions` zasobu — panel wybiera z niej akcje załączników. */
  readonly akcje = input.required<AkcjaZasobu[]>();

  protected readonly rozszerzenia = WSKAZOWKI_ZALACZNIKOW.rozszerzenia;
  protected readonly limit = formatujRozmiar(WSKAZOWKI_ZALACZNIKOW.maksRozmiarBajtow);
  protected readonly lista = computed(
    () => this.akcje().find((a) => a.id === AKCJA_LISTA_ZALACZNIKOW && a.enabled) ?? null,
  );
  protected readonly dodawanie = computed(
    () => this.akcje().find((a) => a.id === AKCJA_DODAJ_ZALACZNIK) ?? null,
  );
  protected readonly mozeDodawac = computed(() => this.dodawanie()?.enabled === true);

  protected readonly elementy = signal<Zalacznik[]>([]);
  protected readonly usuniete = signal(false);
  protected readonly rozwiniete = signal<string | null>(null);
  protected readonly postep = signal<number | null>(null);
  protected readonly trwa = signal(false);
  protected readonly nad = signal(false);
  protected readonly blad = signal('');
  protected readonly retencja = signal<string | null>(null);

  private readonly wybor = viewChild<ElementRef<HTMLInputElement>>('wybor');
  private readonly wyborWersji = viewChild<ElementRef<HTMLInputElement>>('nowaWersjaWybor');
  private celWersji: Zalacznik | null = null;

  constructor() {
    effect(() => {
      const url = this.lista()?.href;
      if (url) {
        untracked(() => void this.odswiez());
      }
    });
  }

  protected rozmiar = formatujRozmiar;

  protected przeciagnij(e: DragEvent, nad: boolean): void {
    if (!this.mozeDodawac()) {
      return;
    }
    e.preventDefault();
    this.nad.set(nad);
  }

  protected async upusc(e: DragEvent): Promise<void> {
    e.preventDefault();
    this.nad.set(false);
    const plik = e.dataTransfer?.files?.[0];
    if (plik && this.mozeDodawac()) {
      await this.wyslij(plik);
    }
  }

  protected async wybrano(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const plik = input.files?.[0];
    input.value = '';
    if (plik) {
      await this.wyslij(plik);
    }
  }

  protected wybierzNowaWersje(z: Zalacznik): void {
    this.celWersji = z;
    this.wyborWersji()?.nativeElement.click();
  }

  protected async wybranoWersje(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const plik = input.files?.[0];
    input.value = '';
    const cel = this.celWersji;
    this.celWersji = null;
    if (plik && cel) {
      await this.wyslij(plik, cel);
    }
  }

  protected async przelaczUsuniete(v: boolean): Promise<void> {
    this.usuniete.set(v);
    await this.odswiez();
  }

  /** Załącznik, dla którego otwarto przegląd odczytanych danych (OCR, ADR-060). */
  protected readonly ocrId = signal<string | null>(null);

  protected mozeOdczytac(z: Zalacznik): boolean {
    return !z.usuniety && TYPY_ODCZYTU_DANYCH.includes(z.typTresci);
  }

  protected async przelaczSzczegoly(z: Zalacznik): Promise<void> {
    if (this.rozwiniete() === z.id) {
      this.rozwiniete.set(null);
      return;
    }
    await this.wykonaj(async () => {
      const pelny = await this.api.szczegoly(z.id);
      this.elementy.update((l) => l.map((x) => (x.id === z.id ? pelny : x)));
      this.retencja.set(pelny.retencjaDo);
      this.rozwiniete.set(z.id);
    });
  }

  protected async zapiszRetencje(z: Zalacznik): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.ustawRetencje(z.id, this.retencja() || null);
      await this.odswiez();
    });
  }

  protected async pobierz(z: Zalacznik, wersja?: number): Promise<void> {
    await this.wykonaj(async () => {
      const blob = await this.api.pobierz(z.id, wersja);
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = z.nazwa;
      a.rel = 'noopener';
      document.body.appendChild(a);
      a.click();
      a.remove();
      URL.revokeObjectURL(url);
    });
  }

  protected async usun(z: Zalacznik): Promise<void> {
    if (!(await this.potwierdz($localize`Usunąć załącznik „${z.nazwa}” (można go przywrócić)?`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.api.usun(z.id);
      await this.odswiez();
    });
  }

  protected async przywroc(z: Zalacznik): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.przywroc(z.id);
      await this.odswiez();
    });
  }

  private async wyslij(plik: File, nowaWersjaDla?: Zalacznik): Promise<void> {
    const url = this.dodawanie()?.href;
    if (!url) {
      return;
    }
    this.blad.set('');
    const uwaga = sprawdzPlik(plik);
    if (uwaga) {
      this.blad.set(uwaga);
      return;
    }
    const zdarzenia: Observable<ZdarzenieWysylki> = nowaWersjaDla
      ? this.api.nowaWersja(nowaWersjaDla.id, plik)
      : this.api.wyslij(url, this.wlascicielTyp(), this.wlascicielId(), plik);
    this.trwa.set(true);
    this.postep.set(0);
    try {
      await new Promise<void>((resolve, reject) =>
        zdarzenia.subscribe({
          next: (e) => e.rodzaj === 'postep' && this.postep.set(e.procent),
          error: reject,
          complete: resolve,
        }),
      );
      await this.odswiez();
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    } finally {
      this.trwa.set(false);
      this.postep.set(null);
    }
  }

  private async odswiez(): Promise<void> {
    const url = this.lista()?.href;
    if (!url) {
      return;
    }
    await this.wykonaj(async () => {
      this.elementy.set((await this.api.lista(url, this.usuniete())).items);
      this.rozwiniete.set(null);
    });
  }

  private potwierdz(komunikat: string): Promise<boolean> {
    return firstValueFrom(
      this.dialog.open(PotwierdzenieDialog, { data: { komunikat } }).afterClosed(),
    ).then((v) => v === true);
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    }
  }

  private opisBledu(err: unknown): string {
    const p = problemZBledu(err);
    switch (p.status) {
      case 403:
        return $localize`Brak uprawnień do tej operacji.`;
      case 413:
        return $localize`Plik jest za duży.`;
      case 415:
        return $localize`Niedozwolony typ pliku.`;
      default:
        return p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`;
    }
  }
}
