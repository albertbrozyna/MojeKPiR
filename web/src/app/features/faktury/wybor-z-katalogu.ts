import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

/** Pozycja katalogu przygotowana przez serwer do wstawienia na fakturę (cena wg metody liczenia, kwoty jako tekst). */
export interface PropozycjaZKatalogu {
  pozycjaKataloguId: string;
  kod: string;
  nazwa: string;
  jednostka: string;
  cenaJednostkowa: string | null;
  stawkaVat: string | null;
  stawkaRyczaltu: string | null;
  pkwiu: string | null;
  cn: string | null;
  cenaNetto: string;
  waluta: string;
  brakCeny: 'waluta' | 'stawka' | null;
}

/** Dane nagłówka faktury, od których zależy cena i dostępne stawki. */
export interface KontekstKatalogu {
  metodaLiczenia: string | null;
  waluta: string | null;
  naDzien: string | null;
}

const OPOZNIENIE_MS = 250;
const MIN_FRAZA = 2;

/** Wyszukiwarka pozycji katalogu w edytorze pozycji faktury; pusta podpowiada najczęściej używane. Błąd katalogu nie blokuje ręcznego wpisania. */
@Component({
  selector: 'mkp-wybor-z-katalogu',
  imports: [MatAutocompleteModule, MatFormFieldModule, MatInputModule, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-form-field appearance="outline">
      <mat-label i18n>Wybierz z katalogu</mat-label>
      <input
        matInput
        type="text"
        [matAutocomplete]="auto"
        [value]="tekst()"
        (focus)="skupiono()"
        (input)="wpisano($any($event.target).value)"
        (keydown.enter)="$event.preventDefault()"
      />
      <mat-autocomplete
        #auto="matAutocomplete"
        [displayWith]="bezTekstu"
        (optionSelected)="wybierz($event.option.value)"
      >
        @for (p of propozycje(); track p.pozycjaKataloguId) {
          <mat-option [value]="p">
            <span class="nazwa">{{ p.nazwa }}</span>
            <small>
              {{ p.kod }} ·
              @if (p.cenaJednostkowa) {
                {{ p.cenaJednostkowa | kwota: p.waluta }}
              } @else {
                <ng-container i18n>{{ p.cenaNetto | kwota: p.waluta }} netto</ng-container>
              }
            </small>
          </mat-option>
        }
      </mat-autocomplete>
      <mat-hint i18n>Szukaj po nazwie lub kodzie albo wypełnij pozycję ręcznie.</mat-hint>
    </mat-form-field>
    <p class="stan" role="status">{{ stan() }}</p>
  `,
  styles: `
    :host {
      display: block;
    }
    mat-form-field {
      width: 100%;
    }
    small {
      display: block;
      color: var(--mat-sys-on-surface-variant);
    }
    .nazwa {
      overflow-wrap: anywhere;
    }
    .stan {
      margin: 4px 0;
      font: var(--mat-sys-body-small);
    }
  `,
})
export class WyborZKatalogu implements OnDestroy {
  private readonly http = inject(HttpClient);

  /** Odczytywany przy każdym wyszukaniu, bo nagłówek faktury zmienia się niezależnie od tej pozycji. */
  readonly kontekst = input.required<() => KontekstKatalogu>();
  readonly wybrano = output<PropozycjaZKatalogu>();

  protected readonly tekst = signal('');
  protected readonly propozycje = signal<PropozycjaZKatalogu[]>([]);
  protected readonly stan = signal('');
  private timer: ReturnType<typeof setTimeout> | null = null;
  private zapytanie = 0;

  ngOnDestroy(): void {
    this.anulujTimer();
    this.zapytanie++;
  }

  protected bezTekstu(): string {
    return '';
  }

  protected skupiono(): void {
    if (this.tekst() === '') {
      void this.szukaj('');
    }
  }

  protected wpisano(tekst: string): void {
    this.tekst.set(tekst);
    this.anulujTimer();
    this.zapytanie++;
    const fraza = tekst.trim();
    if (fraza.length > 0 && fraza.length < MIN_FRAZA) {
      this.propozycje.set([]);
      this.stan.set('');
      return;
    }
    this.timer = setTimeout(() => void this.szukaj(fraza), OPOZNIENIE_MS);
  }

  protected wybierz(p: PropozycjaZKatalogu): void {
    this.anulujTimer();
    this.zapytanie++;
    this.tekst.set('');
    this.stan.set(komunikatWyboru(p));
    this.wybrano.emit(p);
  }

  private async szukaj(fraza: string): Promise<void> {
    const nr = ++this.zapytanie;
    try {
      const lista = await firstValueFrom(
        this.http.get<PropozycjaZKatalogu[]>('/api/v1/katalog/na-fakture', {
          params: this.parametry(fraza),
        }),
      );
      // Spóźniona odpowiedź na wcześniejszą frazę nie zastępuje nowszej.
      if (nr === this.zapytanie) {
        this.propozycje.set(lista);
        this.stan.set(
          lista.length > 0
            ? ''
            : fraza === ''
              ? $localize`Katalog jest pusty.`
              : $localize`Brak pozycji w katalogu.`,
        );
      }
    } catch {
      if (nr === this.zapytanie) {
        this.propozycje.set([]);
        this.stan.set($localize`Katalog jest niedostępny — wypełnij pozycję ręcznie.`);
      }
    }
  }

  private parametry(fraza: string): Record<string, string> {
    const k = this.kontekst()();
    return Object.fromEntries(
      Object.entries({
        q: fraza,
        metodaLiczenia: k.metodaLiczenia,
        waluta: k.waluta,
        naDzien: k.naDzien,
      }).filter((w): w is [string, string] => !!w[1]),
    );
  }

  private anulujTimer(): void {
    if (this.timer !== null) {
      clearTimeout(this.timer);
      this.timer = null;
    }
  }
}

export function komunikatWyboru(p: PropozycjaZKatalogu): string {
  switch (p.brakCeny) {
    case 'waluta':
      return $localize`Wstawiono „${p.nazwa}”. Cena w katalogu jest w ${p.waluta} — wpisz cenę w walucie faktury.`;
    case 'stawka':
      return $localize`Wstawiono „${p.nazwa}”. Bez stawki VAT nie da się policzyć ceny brutto — uzupełnij stawkę i cenę.`;
    default:
      return $localize`Wstawiono „${p.nazwa}”.`;
  }
}

/** Wartości pól pozycji faktury z katalogu; pole bez odpowiednika jest czyszczone, żeby nie zostały dane poprzedniego towaru. */
export function wartosciZKatalogu(p: PropozycjaZKatalogu): Record<string, string> {
  return {
    nazwa: p.nazwa,
    jednostka: p.jednostka,
    cenaJednostkowa: p.cenaJednostkowa ?? '',
    stawkaVat: p.stawkaVat ?? '',
    pkwiu: p.pkwiu ?? '',
    cn: p.cn ?? '',
    stawkaRyczaltu: p.stawkaRyczaltu ?? '',
  };
}
