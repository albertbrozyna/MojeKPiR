import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import {
  DochodRoczny,
  MetadaneRoku,
  SpisyService,
  ZamkniecieRoku,
} from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/** Ostrzeżenia dochodu rocznego (brak spisu początkowego/końcowego) jako komunikaty do wyświetlenia. */
export function ostrzezeniaDochodu(d: DochodRoczny): string[] {
  const o: string[] = [];
  if (d.brakSpisuPoczatkowego) {
    o.push(
      $localize`Brak zatwierdzonego spisu na początek roku — remanent początkowy przyjęto jako 0.`,
    );
  }
  if (d.brakSpisuKoncowego) {
    o.push($localize`Brak zatwierdzonego spisu na koniec roku — remanent końcowy przyjęto jako 0.`);
  }
  return o;
}

/** Parametry roku z payloadu formularza (`rok` jako liczba, kwota jako decimal string albo `null`). */
export function parametryRoku(payload: Record<string, unknown>): {
  rok: number;
  bezSpisu: boolean;
  wynagrodzeniaWNaturze: string | null;
} {
  const natura = payload['wynagrodzeniaWNaturze'];
  return {
    rok: Number(payload['rok']),
    bezSpisu: payload['bezSpisu'] === true,
    wynagrodzeniaWNaturze: natura === null || natura === undefined ? null : String(natura),
  };
}

/**
 * Dochód roczny (objaśnienie 22 wzoru księgi) i zamknięcie roku: formularz parametrów z metadanych (`kpir/rok/metadane-zamkniecia`,
 * zasób układu `kpir.rok.zamkniecie`) i wynik jako formularz tylko do odczytu (`kpir/rok/metadane-dochodu`, `kpir.rok.dochod`).
 * Przycisk zamknięcia pokazywany, gdy serwer pozwala edytować pole „bez spisu” (uprawnienie `kpir.okresy`).
 */
@Component({
  selector: 'mkp-kpir-rok',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicForm, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header
        ><h1 mat-card-title i18n>Dochód roczny i zamknięcie roku</h1></mat-card-header
      >
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (bladMetadanych(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (metaParametrow(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="kpir.rok.zamkniecie" (zapisano)="zaladujMetadane()" />
          </div>
          <p i18n>Zamknięcie zamyka wszystkie miesiące roku księgi i wylicza dochód roczny.</p>
          <mkp-dynamic-form
            #parametry
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            etykieta="Oblicz dochód"
            i18n-etykieta
            (zapisz)="oblicz($event)"
          >
            @if (mozeZamknac()) {
              <button mat-stroked-button type="button" [disabled]="trwa()" (click)="zamknij()" i18n>
                Zamknij rok
              </button>
            }
          </mkp-dynamic-form>
        }
        @for (o of ostrzezenia(); track o) {
          <p class="ostrzezenie" role="status">{{ o }}</p>
        }
        @if (dochod(); as d) {
          @if (metaDochodu(); as m) {
            <h2 i18n>Dochód roczny</h2>
            <div class="pasek">
              <mkp-dostosuj-widok zasob="kpir.rok.dochod" (zapisano)="zaladujMetadane()" />
            </div>
            <mkp-dynamic-form
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="d"
              [tylkoPola]="true"
            />
          }
        }
        @if (zamkniecie(); as z) {
          <ul>
            @for (o of z.okresy; track o.miesiac) {
              <li>{{ o.rok }}-{{ o.miesiac < 10 ? '0' : '' }}{{ o.miesiac }}: {{ o.status }}</li>
            }
          </ul>
        }
        <div class="pasek">
          <a mat-button routerLink="/kpir/spisy" i18n>Spisy z natury</a>
          <a mat-button routerLink="/kpir/jpk" i18n>JPK_PKPIR</a>
          <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
        </div>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      margin: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KpirRok implements OnInit {
  private readonly api = inject(SpisyService);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly parametry = viewChild<DynamicForm>('parametry');

  protected readonly wartosci = { rok: new Date().getFullYear(), bezSpisu: false };
  protected readonly metaParametrow = signal<MetadaneRoku | null>(null);
  protected readonly metaDochodu = signal<MetadaneRoku | null>(null);
  protected readonly dochod = signal<DochodRoczny | null>(null);
  protected readonly zamkniecie = signal<ZamkniecieRoku | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladMetadanych = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  protected readonly mozeZamknac = computed(
    () => this.metaParametrow()?.pola.find((p) => p.name === 'bezSpisu')?.editable === true,
  );

  protected readonly ostrzezenia = computed(() => {
    const d = this.dochod();
    return d ? ostrzezeniaDochodu(d) : [];
  });

  async ngOnInit(): Promise<void> {
    await this.zaladujMetadane();
  }

  protected async zaladujMetadane(): Promise<void> {
    this.bladMetadanych.set(null);
    try {
      const [parametry, dochod] = await Promise.all([
        this.api.metadaneZamknieciaRoku(),
        this.api.metadaneDochoduRocznego(),
      ]);
      this.metaParametrow.set(parametry);
      this.metaDochodu.set(dochod);
    } catch (err) {
      this.bladMetadanych.set(mapujProblem(err, []));
    }
  }

  protected async oblicz(payload: Record<string, unknown>): Promise<void> {
    const p = parametryRoku(payload);
    await this.wykonaj(async () => {
      this.zamkniecie.set(null);
      this.dochod.set(await this.api.dochod(p.rok, p.wynagrodzeniaWNaturze));
    });
  }

  protected async zamknij(): Promise<void> {
    const payload = this.parametry()?.zbierz();
    if (!payload) {
      return;
    }
    const p = parametryRoku(payload);
    if (!(await this.potwierdzenie.zapytaj($localize`Zamknąć rok ${p.rok} księgi`))) {
      return;
    }
    await this.wykonaj(async () => {
      const z = await this.api.zamknijRok(p.rok, p.bezSpisu, p.wynagrodzeniaWNaturze);
      this.zamkniecie.set(z);
      this.dochod.set(z.dochod);
      this.komunikat.set($localize`Rok zamknięty.`);
    });
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          (this.metaParametrow()?.pola ?? []).map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
