import { Pipe, PipeTransform, inject } from '@angular/core';
import { JezykService } from './jezyk.service';

/** `{{ 'klucz' | tlumacz }}` / `{{ 'klucz' | tlumacz: { n: 3 } }}` — niepure, bo katalog zmienia się z językiem. */
@Pipe({ name: 'tlumacz', pure: false })
export class TlumaczPipe implements PipeTransform {
  private readonly jezyk = inject(JezykService);
  transform(klucz: string, parametry?: Record<string, string | number>): string {
    return this.jezyk.t(klucz, parametry);
  }
}
