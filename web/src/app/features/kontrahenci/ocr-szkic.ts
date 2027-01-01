import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { problemZBledu } from '../../core/auth/problem';
import {
  AkceptacjaOcr,
  KontrahentOcrWybor,
  OcrService,
  POLA_SZKICU,
  PoleSzkicu,
  ZadanieOcr,
  opisKoduOcr,
  poziomPewnosci,
} from '../../core/ocr/ocr.service';
import { Zalacznik } from '../../core/zalaczniki/zalaczniki.service';

/** Odstęp między odpytaniami statusu zadania i limit prób (zadanie jest asynchroniczne — outbox). */
export const OCR_ODSTEP_MS = 1500;
export const OCR_MAKS_PROB = 40;

/**
 * Przegląd szkicu odczytanych danych dokumentu (ADR-060). Komponent zleca odczyt dla załącznika, czeka na wynik i pokazuje formularz z podświetleniem
 * pewności (niska = do sprawdzenia). To wyłącznie propozycja: nic nie jest księgowane, dopiero „Zaakceptuj” zapisuje poprawiony szkic
 * (opcjonalnie powiązując lub tworząc kontrahenta po NIP).
 */
@Component({
  selector: 'mkp-ocr-szkic',
  imports: [FormsModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="ocr" aria-labelledby="ocr-naglowek">
      <h3 id="ocr-naglowek" i18n>Odczytane dane: {{ zalacznik().nazwa }}</h3>
      @switch (faza()) {
        @case ('czeka') {
          <p role="status" i18n>Odczytuję dokument…</p>
        }
        @case ('szkic') {
          <p class="podpowiedz" i18n>
            To propozycja. Sprawdź pola oznaczone kolorem, popraw błędy i zaakceptuj — nic nie
            zostanie zaksięgowane.
          </p>
          @if (ostrzezenia().length > 0) {
            <ul class="ostrzezenia" role="note">
              @for (o of ostrzezenia(); track o) {
                <li>{{ opis(o) }}</li>
              }
            </ul>
          }
          <form (ngSubmit)="akceptuj()" class="siatka">
            @for (p of pola; track p.klucz) {
              <label
                class="pole"
                [class]="'pewnosc-' + poziom(p.klucz)"
                [attr.data-pewnosc]="poziom(p.klucz)"
              >
                <span
                  >{{ p.etykieta }}
                  @if (poziom(p.klucz) === 'niska') {
                    <em i18n>niska pewność</em>
                  } @else if (poziom(p.klucz) === 'srednia') {
                    <em i18n>sprawdź</em>
                  } @else if (poziom(p.klucz) === 'brak') {
                    <em i18n>brak</em>
                  }
                </span>
                <input
                  [name]="p.klucz"
                  [type]="p.typ"
                  [ngModel]="wartosci()[p.klucz] ?? ''"
                  (ngModelChange)="zmien(p.klucz, $event)"
                  [attr.aria-describedby]="'zrodlo-' + p.klucz"
                />
                @if (zrodlo(p.klucz); as z) {
                  <small [id]="'zrodlo-' + p.klucz">
                    <ng-container i18n>Źródło: strona</ng-container> {{ z.strona }}: „{{
                      z.fragment
                    }}”
                  </small>
                }
              </label>
            }
            <fieldset class="kontrahent">
              <legend i18n>Kontrahent</legend>
              <label>
                <span i18n>Powiąż lub utwórz kontrahenta (po NIP)</span>
                <select name="rola" [ngModel]="rola()" (ngModelChange)="rola.set($event)">
                  <option value="" i18n>— nie rób nic —</option>
                  <option value="sprzedawca" i18n>Sprzedawca</option>
                  <option value="nabywca" i18n>Nabywca</option>
                </select>
              </label>
              @if (rola()) {
                <label>
                  <span i18n>Gdy kontrahent już istnieje</span>
                  <select name="tryb" [ngModel]="tryb()" (ngModelChange)="tryb.set($event)">
                    <option value="powiaz" i18n>Tylko powiąż</option>
                    <option value="aktualizuj" i18n>Zaktualizuj nazwę</option>
                  </select>
                </label>
              }
            </fieldset>
            @if (blad()) {
              <p class="blad" role="alert">{{ blad() }}</p>
            }
            <div class="przyciski">
              <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Zaakceptuj</button>
              <button mat-button type="button" [disabled]="trwa()" (click)="odrzuc()" i18n>
                Odrzuć
              </button>
            </div>
          </form>
        }
        @case ('zakonczone') {
          <p role="status">{{ wynik() }}</p>
          <button mat-button type="button" (click)="zamknij.emit()" i18n>Zamknij</button>
        }
        @case ('blad') {
          <p class="blad" role="alert">{{ blad() }}</p>
          <button mat-button type="button" (click)="zamknij.emit()" i18n>Zamknij</button>
        }
      }
    </section>
  `,
  styles: `
    .ocr {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
      padding: 16px;
      margin: 8px 0;
    }
    .siatka {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
      gap: 12px;
    }
    .pole {
      display: flex;
      flex-direction: column;
      gap: 2px;
      padding: 6px;
      border-radius: 6px;
      border-left: 4px solid transparent;
    }
    .pole em {
      font-style: normal;
      font-size: 0.8em;
      margin-left: 6px;
    }
    .pewnosc-wysoka {
      border-left-color: var(--mat-sys-primary);
    }
    .pewnosc-srednia {
      border-left-color: var(--mat-sys-tertiary);
      background: var(--mat-sys-tertiary-container);
    }
    .pewnosc-niska {
      border-left-color: var(--mat-sys-error);
      background: var(--mat-sys-error-container);
    }
    .pewnosc-reczna {
      border-left-color: var(--mat-sys-secondary);
    }
    .pewnosc-brak {
      border-left-color: var(--mat-sys-outline);
    }
    .kontrahent,
    .przyciski,
    .blad {
      grid-column: 1 / -1;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    small {
      color: var(--mat-sys-on-surface-variant);
    }
  `,
})
export class OcrSzkic implements OnInit, OnDestroy {
  private readonly api = inject(OcrService);

  readonly zalacznik = input.required<Zalacznik>();
  readonly zamknij = output<void>();
  /** Po akceptacji (np. odświeżenie listy kontrahentów u rodzica). */
  readonly zaakceptowano = output<AkceptacjaOcr>();

  protected readonly pola = POLA_SZKICU;
  protected readonly faza = signal<'czeka' | 'szkic' | 'zakonczone' | 'blad'>('czeka');
  protected readonly zadanie = signal<ZadanieOcr | null>(null);
  protected readonly wartosci = signal<Record<string, string>>({});
  protected readonly blad = signal('');
  protected readonly wynik = signal('');
  protected readonly trwa = signal(false);
  protected readonly rola = signal<'' | 'sprzedawca' | 'nabywca'>('');
  protected readonly tryb = signal<'powiaz' | 'aktualizuj'>('powiaz');
  protected readonly ostrzezenia = computed(() => this.zadanie()?.szkic?.ostrzezenia ?? []);

  private odpytywanie: ReturnType<typeof setTimeout> | null = null;
  private zniszczony = false;

  ngOnInit(): void {
    void this.start();
  }

  /** Zlecenie odczytu i oczekiwanie na wynik (zadanie asynchroniczne, outbox). */
  async start(): Promise<void> {
    try {
      let z = await this.api.zlec(this.zalacznik().id, this.zalacznik().aktualnaWersja);
      for (let i = 0; i < OCR_MAKS_PROB && !this.zniszczony; i++) {
        if (z.status !== 'Oczekuje' && z.status !== 'Przetwarzanie') {
          break;
        }
        await new Promise<void>((resolve) => {
          this.odpytywanie = setTimeout(resolve, OCR_ODSTEP_MS);
        });
        z = await this.api.pobierz(z.id);
      }
      if (this.zniszczony) {
        return;
      }
      this.obsluzWynik(z);
    } catch (err) {
      this.pokazBlad(err);
    }
  }

  ngOnDestroy(): void {
    this.zniszczony = true;
    if (this.odpytywanie) {
      clearTimeout(this.odpytywanie);
    }
  }

  protected poziom = (klucz: string) => poziomPewnosci(this.zadanie()?.szkic?.pola[klucz]);

  protected opis = opisKoduOcr;

  protected zrodlo(klucz: string): { strona: number; fragment: string } | null {
    const p: PoleSzkicu | undefined = this.zadanie()?.szkic?.pola[klucz];
    return p?.zrodlo && p.fragment ? { strona: p.zrodlo.strona, fragment: p.fragment } : null;
  }

  protected zmien(klucz: string, wartosc: string): void {
    this.wartosci.update((w) => ({ ...w, [klucz]: wartosc }));
  }

  protected async akceptuj(): Promise<void> {
    const z = this.zadanie();
    if (!z) {
      return;
    }
    this.blad.set('');
    this.trwa.set(true);
    try {
      const pola: Record<string, string | null> = {};
      for (const [k, v] of Object.entries(this.wartosci())) {
        pola[k] = v.trim() === '' ? null : v.trim();
      }
      const wybor: KontrahentOcrWybor | null = this.rola()
        ? { rola: this.rola() as 'sprzedawca' | 'nabywca', tryb: this.tryb() }
        : null;
      const wynik = await this.api.akceptuj(z.id, pola, wybor);
      this.wynik.set(this.opisAkceptacji(wynik));
      this.faza.set('zakonczone');
      this.zaakceptowano.emit(wynik);
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async odrzuc(): Promise<void> {
    const z = this.zadanie();
    if (!z) {
      return;
    }
    this.trwa.set(true);
    try {
      await this.api.odrzuc(z.id);
      this.wynik.set($localize`Szkic odrzucony — nic nie zostało zapisane.`);
      this.faza.set('zakonczone');
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    } finally {
      this.trwa.set(false);
    }
  }

  private obsluzWynik(z: ZadanieOcr): void {
    this.zadanie.set(z);
    if (z.status === 'Blad') {
      this.blad.set(opisKoduOcr(z.kodBledu ?? 'ocr.pdf_nieczytelny'));
      this.faza.set('blad');
      return;
    }
    if (z.status === 'Gotowe' && z.szkic) {
      const poczatkowe: Record<string, string> = {};
      for (const p of POLA_SZKICU) {
        poczatkowe[p.klucz] = z.szkic.pola[p.klucz]?.wartosc ?? '';
      }
      this.wartosci.set(poczatkowe);
      this.faza.set('szkic');
      return;
    }
    if (z.status === 'Zaakceptowane') {
      this.wynik.set($localize`Szkic tego pliku został już zaakceptowany.`);
      this.faza.set('zakonczone');
      return;
    }
    this.blad.set($localize`Odczyt jeszcze trwa lub został przerwany — spróbuj ponownie później.`);
    this.faza.set('blad');
  }

  private opisAkceptacji(w: AkceptacjaOcr): string {
    switch (w.kontrahentAkcja) {
      case 'utworzony':
        return $localize`Zaakceptowano. Utworzono kontrahenta.`;
      case 'powiazany':
        return $localize`Zaakceptowano. Powiązano z istniejącym kontrahentem.`;
      case 'zaktualizowany':
        return $localize`Zaakceptowano. Zaktualizowano kontrahenta.`;
      default:
        return $localize`Zaakceptowano.`;
    }
  }

  private pokazBlad(err: unknown): void {
    this.blad.set(this.opisBledu(err));
    this.faza.set('blad');
  }

  private opisBledu(err: unknown): string {
    const p = problemZBledu(err);
    switch (p.status) {
      case 403:
        return $localize`Brak uprawnień do odczytu danych z dokumentów.`;
      case 404:
        return $localize`Nie znaleziono pliku lub zadania.`;
      case 400:
        return this.opisSzczegolow(p) ?? p.detail ?? p.title ?? $localize`Niepoprawne dane.`;
      default:
        return p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`;
    }
  }

  private opisSzczegolow(p: ReturnType<typeof problemZBledu>): string | null {
    const bledy = (p as { errors?: Record<string, string[]> }).errors;
    return bledy
      ? Object.entries(bledy)
          .map(([k, v]) => `${k}: ${v.join(' ')}`)
          .join('; ')
      : null;
  }
}
