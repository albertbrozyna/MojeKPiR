import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { KpirService, WpisKpir, ZaksiegowanyWpis } from '../../core/kpir/kpir.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/** Bufor księgi: zapisy robocze miesiąca; księgowanie zaznaczonych albo całego miesiąca (Lp nadawane w kolejności daty zdarzenia). */
@Component({
  selector: 'mkp-kpir-bufor',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    DataPipe,
    KwotaPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Bufor księgi</h1></mat-card-header>
      <mat-card-content>
        <form class="okres" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" name="rok" [(ngModel)]="rok" min="2000" max="2200" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Miesiąc</mat-label>
            <input matInput type="number" name="miesiac" [(ngModel)]="miesiac" min="1" max="12" />
          </mat-form-field>
          <button mat-stroked-button type="submit" i18n>Pokaż</button>
        </form>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (wynik().length > 0) {
          <p role="status" class="sukces">
            <ng-container i18n>Zaksięgowano zapisów:</ng-container> {{ wynik().length }} (Lp
            {{ wynik()[0]?.lp }}–{{ wynik()[wynik().length - 1]?.lp }})
          </p>
        }
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Zapisy w buforze"
          i18n-aria-label
        >
          <table>
            <caption class="sr-only" i18n>
              Zapisy w buforze
            </caption>
            <thead>
              <tr>
                <th scope="col">
                  <mat-checkbox
                    [checked]="wszystkieZaznaczone()"
                    [indeterminate]="czesciowoZaznaczone()"
                    (change)="zaznaczWszystkie($event.checked)"
                    aria-label="Zaznacz wszystkie"
                    i18n-aria-label
                  />
                </th>
                <th scope="col" i18n>Data zdarzenia</th>
                <th scope="col" i18n>Dowód</th>
                <th scope="col" i18n>Opis</th>
                <th scope="col" i18n>Kwoty</th>
              </tr>
            </thead>
            <tbody>
              @for (w of wpisy(); track w.id) {
                <tr>
                  <td>
                    <mat-checkbox
                      [checked]="zaznaczone().has(w.id)"
                      (change)="przelacz(w.id, $event.checked)"
                      aria-label="Zaznacz zapis"
                      i18n-aria-label
                    />
                  </td>
                  <td>
                    <a [routerLink]="['/kpir/zapis', w.id]">{{ w.dataZdarzenia | data }}</a>
                  </td>
                  <td>{{ dowod(w) }}</td>
                  <td>{{ w.teksty['opis_zdarzenia'] }}</td>
                  <td>
                    @for (k of kwoty(w); track k.kod) {
                      <div>{{ k.etykieta }}: {{ k.kwota | kwota }}</div>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5" i18n>Bufor tego miesiąca jest pusty.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <div class="akcje">
          <button
            mat-flat-button
            type="button"
            [disabled]="zaznaczone().size === 0 || trwa()"
            (click)="zaksiegujZaznaczone()"
            i18n
          >
            Zaksięguj zaznaczone
          </button>
          <button
            mat-stroked-button
            type="button"
            [disabled]="wpisy().length === 0 || trwa()"
            (click)="zaksiegujMiesiac()"
            i18n
          >
            Zaksięguj cały miesiąc
          </button>
          <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
        </div>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .okres,
    .akcje {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    td,
    th {
      text-align: left;
      padding: 4px 8px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class KpirBufor implements OnInit {
  private readonly kpir = inject(KpirService);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected rok = new Date().getFullYear();
  protected miesiac = new Date().getMonth() + 1;
  protected readonly wpisy = signal<WpisKpir[]>([]);
  protected readonly zaznaczone = signal<ReadonlySet<string>>(new Set());
  protected readonly wynik = signal<ZaksiegowanyWpis[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  private readonly etykiety = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly trwa = signal(false);
  protected readonly wszystkieZaznaczone = computed(
    () => this.wpisy().length > 0 && this.zaznaczone().size === this.wpisy().length,
  );
  protected readonly czesciowoZaznaczone = computed(
    () => this.zaznaczone().size > 0 && !this.wszystkieZaznaczone(),
  );

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected async zaladuj(): Promise<void> {
    this.blad.set(null);
    try {
      const dzien = `${String(this.rok).padStart(4, '0')}-${String(this.miesiac).padStart(2, '0')}-01`;
      const [wpisy, wzor] = await Promise.all([
        this.kpir.bufor(this.rok, this.miesiac),
        this.kpir.wzor(dzien),
      ]);
      this.etykiety.set(new Map(wzor.pola.map((p) => [p.kod, p.etykieta])));
      this.wpisy.set(wpisy);
      this.zaznaczone.set(new Set());
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected przelacz(id: string, zaznaczony: boolean): void {
    const nowe = new Set(this.zaznaczone());
    if (zaznaczony) {
      nowe.add(id);
    } else {
      nowe.delete(id);
    }
    this.zaznaczone.set(nowe);
  }

  protected zaznaczWszystkie(zaznaczone: boolean): void {
    this.zaznaczone.set(zaznaczone ? new Set(this.wpisy().map((w) => w.id)) : new Set());
  }

  protected dowod(w: WpisKpir): string {
    return w.teksty['numer_ksef'] ?? w.teksty['numer_dowodu'] ?? '';
  }

  protected kwoty(w: WpisKpir): { kod: string; etykieta: string; kwota: string }[] {
    return Object.entries(w.kwoty).map(([kod, kwota]) => ({
      kod,
      etykieta: this.etykiety().get(kod) ?? kod,
      kwota,
    }));
  }

  protected async zaksiegujZaznaczone(): Promise<void> {
    await this.zaksieguj({ ids: [...this.zaznaczone()] }, $localize`Zaksięgować zaznaczone zapisy`);
  }

  protected async zaksiegujMiesiac(): Promise<void> {
    const okres = `${String(this.rok).padStart(4, '0')}-${String(this.miesiac).padStart(2, '0')}`;
    await this.zaksieguj({ okres }, $localize`Zaksięgować wszystkie zapisy bufora okresu ${okres}`);
  }

  private async zaksieguj(
    cel: { ids: string[] } | { okres: string },
    pytanie: string,
  ): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj(pytanie))) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    try {
      this.wynik.set(await this.kpir.zaksieguj(cel));
      await this.zaladuj();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
