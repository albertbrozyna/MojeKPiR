import { DataPipe } from './data.pipe';

describe('DataPipe', () => {
  const pipe = new DataPipe();

  it('formatuje DateOnly bez przesunięć stref', () => {
    expect(pipe.transform('2026-01-31')).toBe('31.01.2026');
  });

  it('zwraca pusty tekst dla braku wartości', () => {
    expect(pipe.transform(null)).toBe('');
  });
});
