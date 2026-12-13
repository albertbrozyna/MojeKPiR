import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { AdminService, WeryfikacjaAudytu, WpisAudytu } from '../../core/admin/admin.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-audyt',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Dziennik audytu</h1></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="szukaj()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Akcja</mat-label>
            <input matInput formControlName="akcja" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Typ zasobu</mat-label>
            <input matInput formControlName="typZasobu" />
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Filtruj</button>
        </form>
        <button mat-button type="button" (click)="weryfikuj()" i18n>
          Zweryfikuj łańcuch hashy
        </button>
        @if (weryfikacja(); as w) {
          <p role="status">
            @if (w.ok) {
              <ng-container i18n>Łańcuch poprawny ({{ w.checkedEntries }} wpisów).</ng-container>
            } @else {
              <ng-container i18n
                >Wykryto naruszenie w pozycji {{ w.brokenSeq }}: {{ w.reason }}</ng-container
              >
            }
          </p>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Wpisy audytu"
          i18n-aria-label
        >
          <table>
            <caption class="sr-only" i18n>
              Wpisy audytu
            </caption>
            <thead>
              <tr>
                <th scope="col" i18n>Czas</th>
                <th scope="col" i18n>Akcja</th>
                <th scope="col" i18n>Zasób</th>
                <th scope="col" i18n>Wynik</th>
                <th scope="col" i18n>Zmiana</th>
              </tr>
            </thead>
            <tbody>
              @for (w of wpisy(); track w.id) {
                <tr>
                  <td>{{ w.occurredAt }}</td>
                  <td>{{ w.action }}</td>
                  <td>{{ w.resourceType }} {{ w.resourceId }}</td>
                  <td>{{ w.outcome }}</td>
                  <td>
                    @if (w.before || w.after) {
                      <details>
                        <summary i18n>Przed / po</summary>
                        <pre>{{ w.before }}</pre>
                        <pre>{{ w.after }}</pre>
                      </details>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        @if (kursor() !== null) {
          <button mat-button type="button" (click)="wiecej()" i18n>Więcej</button>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles:
    FORMULARZ_STYLE +
    ' .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); } td, th { text-align: left; padding: 4px 8px; }',
})
export class Audyt implements OnInit {
  private readonly api = inject(AdminService);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly wpisy = signal<WpisAudytu[]>([]);
  protected readonly kursor = signal<number | null>(null);
  protected readonly weryfikacja = signal<WeryfikacjaAudytu | null>(null);
  protected readonly blad = signal('');
  protected readonly form = this.fb.group({ akcja: [''], typZasobu: [''] });

  ngOnInit(): Promise<void> {
    return this.szukaj();
  }

  protected async szukaj(): Promise<void> {
    this.wpisy.set([]);
    await this.laduj(undefined);
  }

  protected async wiecej(): Promise<void> {
    await this.laduj(this.kursor() ?? undefined);
  }

  protected async weryfikuj(): Promise<void> {
    await this.wykonaj(async () => this.weryfikacja.set(await this.api.weryfikujAudyt()));
  }

  private laduj(kursor: number | undefined): Promise<void> {
    const { akcja, typZasobu } = this.form.getRawValue();
    return this.wykonaj(async () => {
      const strona = await this.api.audyt({ akcja, typZasobu, kursor });
      this.wpisy.update((w) => [...w, ...strona.items]);
      this.kursor.set(strona.nextCursor);
    });
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (p.detail ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}
