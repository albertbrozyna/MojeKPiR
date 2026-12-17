import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MatCardModule } from '@angular/material/card';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import { UkladModel } from '../../core/uklady/uklad-model';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DataPipe } from '../../shared/pipes/data.pipe';

interface KodUrzedu {
  obowiazujeOd: string;
  kod: string;
}

export interface DanePodatnika {
  imiePierwsze: string | null;
  nazwisko: string | null;
  dataUrodzenia: string | null;
  kodUrzedu: string | null;
  kodUrzeduOd: string | null;
  historiaKodowUrzedu: KodUrzedu[];
  kompletne: boolean;
}

interface MetadaneFormularza {
  pola: MetadanePola[];
  uklad?: { uklad: UkladModel } | null;
}

/**
 * Dane podatnika do nagłówków JPK (formularz z metadanych `firma/podatnik/metadane-formularza`, zasób układu `firma.podatnik.formularz`):
 * dane osobowe szyfrowane po stronie serwera, kod urzędu z historią. Bez uprawnienia `firma-podatnik.wglad` sekcja się nie pokazuje.
 */
@Component({
  selector: 'mkp-podatnik-sekcja',
  imports: [DataPipe, MatCardModule, DynamicForm, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (dostepna()) {
      <mat-card appearance="outlined">
        <mat-card-header><h2 mat-card-title i18n>Dane podatnika</h2></mat-card-header>
        <mat-card-content>
          @if (meta(); as m) {
            <mkp-dostosuj-widok zasob="firma.podatnik.formularz" (zapisano)="zaladujMetadane()" />
            <mkp-dynamic-form
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="dane()"
              [bledySerwera]="blad()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
          }
          @if (komunikat()) {
            <p role="status">{{ komunikat() }}</p>
          }
          @if (historia().length > 1) {
            <h3 i18n>Historia kodu urzędu skarbowego</h3>
            <ul>
              @for (k of historia(); track k.obowiazujeOd) {
                <li>{{ k.kod }} — od {{ k.obowiazujeOd | data }}</li>
              }
            </ul>
          }
        </mat-card-content>
      </mat-card>
    }
  `,
})
export class PodatnikSekcja implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly dostepna = signal(false);
  protected readonly meta = signal<MetadaneFormularza | null>(null);
  protected readonly dane = signal<DanePodatnika | null>(null);
  protected readonly historia = signal<KodUrzedu[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal('');
  protected readonly trwa = signal(false);

  async ngOnInit(): Promise<void> {
    try {
      const [meta, dane] = await Promise.all([
        firstValueFrom(
          this.http.get<MetadaneFormularza>('/api/v1/firma/podatnik/metadane-formularza'),
        ),
        firstValueFrom(this.http.get<DanePodatnika>('/api/v1/firma/podatnik')),
      ]);
      this.meta.set(meta);
      this.ustaw(dane);
      this.dostepna.set(true);
    } catch (err) {
      // 403: brak uprawnienia do danych osobowych — sekcja ukryta; inne błędy pokazujemy w sekcji.
      if (!(err instanceof HttpErrorResponse && err.status === 403)) {
        this.blad.set(mapujProblem(err, []));
        this.dostepna.set(true);
      }
    }
  }

  protected async zaladujMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(
        this.http.get<MetadaneFormularza>('/api/v1/firma/podatnik/metadane-formularza'),
      ),
    );
  }

  protected async zapisz(payload: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set('');
    try {
      this.ustaw(
        await firstValueFrom(this.http.put<DanePodatnika>('/api/v1/firma/podatnik', payload)),
      );
      this.komunikat.set($localize`Zapisano.`);
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          (this.meta()?.pola ?? []).map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  private ustaw(dane: DanePodatnika): void {
    // „Obowiązuje od” to parametr zmiany kodu — formularz startuje pusty (serwer przyjmie dziś).
    this.dane.set({ ...dane, kodUrzeduOd: null });
    this.historia.set(dane.historiaKodowUrzedu ?? []);
  }
}
