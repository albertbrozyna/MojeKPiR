import { Pipe, PipeTransform } from '@angular/core';

/** Formatuje DateOnly (`RRRR-MM-DD`) jako `DD.MM.RRRR` — bez `Date`, więc bez przesunięć stref czasowych. */
@Pipe({ name: 'data' })
export class DataPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    const match = value ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(value) : null;
    return match ? `${match[3]}.${match[2]}.${match[1]}` : (value ?? '');
  }
}
