import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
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
import { DynamicForm } from '../../shared/ui/dynamic-form';

/** Tworzy pozycję katalogu z pozycji faktury: serwer podpowiada kod, jednostkę i cenę netto, użytkownik uzupełnia resztę. */
@Component({
  selector: 'mkp-zapis-do-katalogu',
  imports: [MatButtonModule, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section [attr.aria-label]="tytul">
      <h4 #naglowek tabindex="-1">{{ tytul }}</h4>
      @if (dane(); as d) {
        <mkp-dynamic-form
          [pola]="pola()"
          [wartosci]="d"
          [bledySerwera]="blad()"
          [trwa]="trwa()"
          [etykieta]="etykietaZapisu"
          (zapisz)="zapisz($event)"
        >
          <button mat-button type="button" (click)="zamknij.emit()" i18n>Anuluj</button>
        </mkp-dynamic-form>
      } @else {
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        <button mat-button type="button" (click)="zamknij.emit()" i18n>Anuluj</button>
      }
    </section>
  `,
  styles: `
    section {
      margin-top: 8px;
      padding: 8px 12px;
      border-left: 3px solid var(--mat-sys-primary);
    }
    h4 {
      margin: 0 0 8px;
      font: var(--mat-sys-title-small);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class ZapisDoKatalogu implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly naglowek = viewChild.required<ElementRef<HTMLElement>>('naglowek');

  readonly pozycja = input.required<Record<string, unknown>>();
  readonly zapisano = output<string>();
  readonly zamknij = output<void>();

  protected readonly tytul = $localize`Nowa pozycja katalogu`;
  protected readonly etykietaZapisu = $localize`Zapisz w katalogu`;
  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly dane = signal<Record<string, unknown> | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  /** Jeden klucz na otwarty panel: ponowienie po zerwanym połączeniu nie utworzy drugiej pozycji. */
  private klucz = crypto.randomUUID();

  async ngOnInit(): Promise<void> {
    try {
      const [meta, szkic] = await Promise.all([
        firstValueFrom(
          this.http.get<{ pola: MetadanePola[] }>('/api/v1/katalog/metadane-formularza'),
        ),
        firstValueFrom(
          this.http.post<Record<string, unknown>>(
            '/api/v1/katalog/z-pozycji-faktury',
            this.pozycja(),
          ),
        ),
      ]);
      this.pola.set(meta.pola);
      this.dane.set(szkic);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
    this.naglowek().nativeElement.focus();
  }

  protected async zapisz(payload: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      const nowa = await firstValueFrom(
        this.http.post<{ id: string }>('/api/v1/katalog', payload, {
          headers: { 'Idempotency-Key': this.klucz },
        }),
      );
      this.zapisano.emit(nowa.id);
    } catch (err) {
      const b = mapujProblem(
        err,
        this.pola().map((p) => p.name),
      );
      if (b.status > 0) {
        // Serwer odpowiedział odmową — poprawione dane to nowe żądanie.
        this.klucz = crypto.randomUUID();
      }
      this.blad.set(b);
    } finally {
      this.trwa.set(false);
    }
  }
}
