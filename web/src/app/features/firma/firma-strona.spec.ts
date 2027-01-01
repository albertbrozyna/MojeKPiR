import { describe, expect, it } from 'vitest';
import { etykietaWartosciUstawienia } from './firma-strona';

describe('etykietaWartosciUstawienia', () => {
  it('pokazuje wartości ustawień słowami, a nieznany kod bez zmian', () => {
    expect(etykietaWartosciUstawienia('RejestracjaVatUe', 'tak')).toBe('Tak');
    expect(etykietaWartosciUstawienia('StatusVat', 'CzynnyPodatnik')).toBe('Czynny podatnik');
    expect(etykietaWartosciUstawienia('StawkaRyczaltu', '8_5')).toBe('8,5%');
    expect(etykietaWartosciUstawienia('StatusVat', 'Inny')).toBe('Inny');
  });
});
