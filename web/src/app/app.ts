import { ChangeDetectionStrategy, Component } from '@angular/core';
import { Shell } from './features/shell/shell';

@Component({
  imports: [Shell],
  selector: 'mkp-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: '<mkp-shell />',
})
export class App {}
