import { Pipe, PipeTransform } from '@angular/core';

/**
 * Formatuje kwotę przekazaną jako string (API nigdy nie zwraca liczb zmiennoprzecinkowych — ADR-043).
 * Bez konwersji na `number`: wyłącznie operacje na tekście, aby nie tracić precyzji.
 */
@Pipe({ name: 'kwota' })
export class KwotaPipe implements PipeTransform {
  transform(value: string | null | undefined, waluta = 'PLN'): string {
    if (value == null || value === '') {
      return '';
    }
    const match = /^(-?)(\d+)(?:\.(\d+))?$/.exec(value);
    if (!match) {
      return value;
    }
    const [, znak = '', calosci = '', ulamek = ''] = match;
    const grupy = calosci.replace(/\B(?=(\d{3})+(?!\d))/g, '\u00a0');
    return `${znak}${grupy},${ulamek.replace(/0+$/, '').padEnd(2, '0')}\u00a0${waluta}`;
  }
}
