import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DynamicList } from '../../shared/ui/dynamic-list';

@Component({
  selector: 'mkp-katalog-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Katalog towarów i usług</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/katalog/nowy" i18n>Nowa pozycja</a>
        <mkp-dynamic-list
          metadaneUrl="/api/v1/katalog/metadane-listy"
          daneUrl="/api/v1/katalog"
          kluczPreferencji="katalog"
          linkWiersza="/katalog"
        />
      </mat-card-content>
    </mat-card>
  `,
})
export class KatalogLista {}
