import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { JezykService } from '../../core/jezyk/jezyk.service';
import { SessionService } from '../../core/auth/session.service';

/** Przełącznik języka interfejsu (lista z `/api/v1/tlumaczenia/jezyki`); wybór zalogowanego jest zapisywany. */
@Component({
  selector: 'mkp-przelacznik-jezyka',
  imports: [MatButtonModule, MatMenuModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (jezyk.jezyki().length > 1) {
      <button mat-button [matMenuTriggerFor]="menu" aria-label="Język / Language" i18n-aria-label>
        {{ jezyk.biezacy()?.toUpperCase() }}
      </button>
      <mat-menu #menu="matMenu">
        @for (j of jezyk.jezyki(); track j.kod) {
          <button mat-menu-item [lang]="j.kod" (click)="wybierz(j.kod)">{{ j.nazwa }}</button>
        }
      </mat-menu>
    }
  `,
})
export class PrzelacznikJezyka {
  protected readonly jezyk = inject(JezykService);
  private readonly sesja = inject(SessionService);

  protected async wybierz(kod: string): Promise<void> {
    await this.jezyk.ustaw(kod, this.sesja.zalogowany());
  }
}
