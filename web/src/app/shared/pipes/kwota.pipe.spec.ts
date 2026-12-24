import { KwotaPipe } from './kwota.pipe';

describe('KwotaPipe', () => {
  const pipe = new KwotaPipe();

  it('formatuje kwotę z separatorem tysięcy i przecinkiem', () => {
    expect(pipe.transform('1234567.5')).toBe('1 234 567,50 PLN');
  });

  it('pomija zera na dalszych miejscach, ale nie gubi groszy ani ułamków', () => {
    expect(new KwotaPipe().transform('8129.0700')).toBe('8\u00a0129,07\u00a0PLN');
    expect(new KwotaPipe().transform('1.2345')).toBe('1,2345\u00a0PLN');
    expect(new KwotaPipe().transform('5.0000')).toBe('5,00\u00a0PLN');
  });

  it('zachowuje precyzję powyżej zakresu double', () => {
    expect(pipe.transform('12345678901234567890.12', 'EUR')).toBe(
      '12 345 678 901 234 567 890,12 EUR',
    );
  });

  it('obsługuje wartości ujemne i puste', () => {
    expect(pipe.transform('-10')).toBe('-10,00 PLN');
    expect(pipe.transform(null)).toBe('');
  });
});
