import { HttpClient, HttpErrorResponse } from '@angular/common/http';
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
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import {
  MetadaneFormularzaRozrachunkow,
  Platnosc,
  Rozrachunek,
  URL_PLATNOSCI,
  bezZnaku,
  dzis,
  kierunekRozliczenia,
} from './rozrachunki-modele';

/** Rejestracja płatności (układ `platnosci.platnosc`); z rozrachunkiem podpowiada kwotę i od razu ją do niego przypisuje. */
@Component({
  selector: 'mkp-platnosc-formularz',
  imports: [DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (blad(); as b) {
      <p class="blad" role="alert">{{ b.komunikat }}</p>
      @for (e of b.bledyOgolne; track e) {
        <p class="blad" role="alert">{{ e }}</p>
      }
    }
    @if (meta(); as m) {
      <mkp-dostosuj-widok zasob="platnosci.platnosc" (zapisano)="wczytajMetadane()" />
      <mkp-dynamic-form
        [pola]="m.pola"
        [uklad]="m.uklad?.uklad ?? null"
        [wartosci]="wartosci()"
        [bledySerwera]="blad()"
        [trwa]="trwa()"
        (zapisz)="zapisz($event)"
      />
    }
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PlatnoscFormularz implements OnInit {
  private readonly http = inject(HttpClient);

  readonly rozrachunek = input<Rozrachunek | null>(null);
  readonly zapisano = output<Platnosc>();

  protected readonly meta = signal<MetadaneFormularzaRozrachunkow | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly wartosci = computed<Record<string, unknown>>(() => {
    const r = this.rozrachunek();
    return r
      ? {
          kierunek: kierunekRozliczenia(r),
          data: dzis(),
          kwota: bezZnaku(r.saldo),
          waluta: r.waluta,
          forma: 'przelew',
          kontrahentId: r.kontrahent.id,
          kontrahentNazwa: r.kontrahent.id ? null : r.kontrahent.nazwa,
        }
      : { kierunek: 'Wplyw', data: dzis(), waluta: 'PLN', forma: 'przelew', automatycznie: true };
  });
  /** Klucz zostaje ten sam, gdy odpowiedź nie dotarła — ponowienie nie tworzy wtedy drugiej płatności. */
  private klucz = crypto.randomUUID();

  ngOnInit(): void {
    void this.wczytajMetadane();
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(
          this.http.get<MetadaneFormularzaRozrachunkow>(`${URL_PLATNOSCI}/metadane-formularza`),
        ),
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    if (this.trwa()) {
      return;
    }
    const r = this.rozrachunek();
    this.trwa.set(true);
    this.blad.set(null);
    try {
      const p = await firstValueFrom(
        this.http.post<Platnosc>(
          URL_PLATNOSCI,
          {
            ...dane,
            automatycznie: dane['automatycznie'] === true,
            alokacje: r ? [{ rozrachunekId: r.id }] : [],
          },
          { headers: { 'Idempotency-Key': this.klucz } },
        ),
      );
      this.klucz = crypto.randomUUID();
      this.zapisano.emit(p);
    } catch (e) {
      if (e instanceof HttpErrorResponse && e.status >= 400 && e.status < 500) {
        this.klucz = crypto.randomUUID();
      }
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
