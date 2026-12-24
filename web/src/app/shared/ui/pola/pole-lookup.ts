import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  forwardRef,
  inject,
  input,
  signal,
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';

interface ZrodloLookup {
  lista: string;
  szczegoly: (id: string) => string;
  etykieta: (wiersz: Record<string, unknown>) => string;
  unwrap?: (odp: unknown) => Record<string, unknown>;
}

/**
 * Znane cele referencji (`lookupSource` = klucz encji z `/pola-wlasne/typy`). Nowa encja-cel = nowy wpis (albo własny renderer w pluginie);
 * nieznane źródło degraduje się do pola na identyfikator (GUID).
 */
export const ZRODLA_LOOKUP: Record<string, ZrodloLookup> = {
  kontrahent: {
    lista: '/api/v1/kontrahenci',
    szczegoly: (id) => `/api/v1/kontrahenci/${id}`,
    etykieta: (w) => String(w['nazwa'] ?? w['id'] ?? ''),
    unwrap: (odp) =>
      ((odp as { data?: { kontrahent?: Record<string, unknown> } }).data?.kontrahent ??
        {}) as Record<string, unknown>,
  },
  'dokument-zakupu': {
    lista: '/api/v1/zakupy',
    szczegoly: (id) => `/api/v1/zakupy/${id}`,
    etykieta: (w) => `${String(w['numerObcy'] ?? '')} (${String(w['dataWystawienia'] ?? '')})`,
    unwrap: (odp) => ((odp as { data?: unknown }).data ?? {}) as Record<string, unknown>,
  },
};

interface Propozycja {
  id: string;
  etykieta: string;
}

/** Renderer referencji (`lookup`): autouzupełnianie po nazwie dla znanych źródeł, w przeciwnym razie pole na GUID. */
@Component({
  selector: 'mkp-pole-lookup',
  imports: [MatAutocompleteModule, MatFormFieldModule, MatInputModule],
  styles: `
    :host {
      display: block;
    }
    mat-form-field {
      width: 100%;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PoleLookup), multi: true },
  ],
  template: `
    <mat-form-field appearance="outline">
      <mat-label>{{ etykieta() }}</mat-label>
      <input
        matInput
        [matAutocomplete]="auto"
        [value]="tekst()"
        [disabled]="wylaczone()"
        [required]="wymagane()"
        (input)="wpisano($any($event.target).value)"
        (blur)="onTouched()"
      />
      <mat-autocomplete #auto="matAutocomplete" (optionSelected)="wybrano($event.option.value)">
        @for (p of propozycje(); track p.id) {
          <mat-option [value]="p.id">{{ p.etykieta }}</mat-option>
        }
      </mat-autocomplete>
      <mat-error>{{ blad() }}</mat-error>
    </mat-form-field>
  `,
})
export class PoleLookup implements ControlValueAccessor, OnDestroy {
  private readonly http = inject(HttpClient);

  readonly etykieta = input.required<string>();
  readonly zrodlo = input<string | null>(null);
  readonly wymagane = input(false);
  readonly blad = input('');

  protected readonly tekst = signal('');
  protected readonly propozycje = signal<Propozycja[]>([]);
  protected readonly wylaczone = signal(false);

  private onChange: (v: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;
  private timer: ReturnType<typeof setTimeout> | null = null;

  ngOnDestroy(): void {
    if (this.timer !== null) {
      clearTimeout(this.timer);
    }
  }

  async writeValue(v: string | null): Promise<void> {
    const id = v ?? '';
    this.tekst.set(id);
    const z = this.definicja();
    if (id === '' || z === null) {
      return;
    }
    try {
      const odp = await firstValueFrom(this.http.get<unknown>(z.szczegoly(id)));
      const wiersz = z.unwrap ? z.unwrap(odp) : (odp as Record<string, unknown>);
      this.tekst.set(z.etykieta(wiersz));
    } catch {
      // Brak dostępu do obiektu docelowego — zostaje identyfikator.
    }
  }

  registerOnChange(fn: (v: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(wylaczone: boolean): void {
    this.wylaczone.set(wylaczone);
  }

  protected wpisano(tekst: string): void {
    this.tekst.set(tekst);
    const z = this.definicja();
    if (z === null) {
      // Bez znanego źródła wartością jest sam wpisany identyfikator.
      this.onChange(tekst.trim());
      return;
    }
    // Zmiana tekstu unieważnia wybór do czasu wskazania pozycji z listy.
    this.onChange('');
    if (this.timer !== null) {
      clearTimeout(this.timer);
    }
    this.timer = setTimeout(() => void this.szukaj(z, tekst.trim()), 250);
  }

  protected wybrano(id: string): void {
    const p = this.propozycje().find((x) => x.id === id);
    this.tekst.set(p?.etykieta ?? id);
    this.onChange(id);
  }

  private async szukaj(z: ZrodloLookup, fraza: string): Promise<void> {
    if (fraza.length < 2) {
      this.propozycje.set([]);
      return;
    }
    try {
      const strona = await firstValueFrom(
        this.http.get<{ items: Record<string, unknown>[] }>(z.lista, {
          params: { q: fraza, limit: 10 },
        }),
      );
      this.propozycje.set(
        strona.items.map((w) => ({ id: String(w['id']), etykieta: z.etykieta(w) })),
      );
    } catch {
      this.propozycje.set([]);
    }
  }

  private definicja(): ZrodloLookup | null {
    const klucz = this.zrodlo();
    return klucz !== null ? (ZRODLA_LOOKUP[klucz] ?? null) : null;
  }
}
