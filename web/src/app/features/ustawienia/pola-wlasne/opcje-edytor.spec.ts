import { TestBed } from '@angular/core/testing';
import { OpcjeEdytor } from './opcje-edytor';
import { StanOpcji } from './opcje-schema';

const SCHEMAT = {
  properties: {
    wartosci: {
      type: 'array',
      items: {
        type: 'object',
        properties: { wartosc: { type: 'string' }, etykieta: { type: 'string' } },
      },
    },
    waluty: { type: 'array', items: { type: 'string' } },
    max: { type: 'number' },
  },
};

describe('OpcjeEdytor', () => {
  function utworz(schemat: unknown) {
    TestBed.configureTestingModule({ imports: [OpcjeEdytor] });
    const fixture = TestBed.createComponent(OpcjeEdytor);
    fixture.componentRef.setInput('schemat', schemat);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('nie renderuje nic dla typu bez opcji', () => {
    const { el } = utworz({ properties: {} });
    expect(el.querySelector('fieldset')).toBeNull();
  });

  it('renderuje pola wynikające ze schematu z etykietami', () => {
    const { el } = utworz(SCHEMAT);
    expect(el.textContent).toContain('Pozycje słownika');
    expect(el.textContent).toContain('Dozwolone waluty');
    expect(el.textContent).toContain('Maksimum');
    expect(el.querySelector('[role=group]')?.getAttribute('aria-label')).toBe('Pozycje słownika');
  });

  it('dodaje, edytuje i usuwa pozycje słownika oraz wpisuje wartości skalarne', () => {
    const { fixture, el } = utworz(SCHEMAT);
    const dodaj = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Dodaj pozycję'),
    ) as HTMLButtonElement;
    dodaj.click();
    fixture.detectChanges();
    const pola = el.querySelectorAll('.wiersz input');
    expect(pola).toHaveLength(2);
    const wartosc = pola[0] as HTMLInputElement;
    wartosc.value = 'a';
    wartosc.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const max = Array.from(el.querySelectorAll('input')).find(
      (i) => !i.closest('.wiersz') && i.getAttribute('inputmode') === 'decimal',
    ) as HTMLInputElement;
    max.value = '5';
    max.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const stan = fixture.componentInstance.stan() as StanOpcji;
    expect(stan['wartosci']).toEqual([{ wartosc: 'a', etykieta: '' }]);
    expect(stan['max']).toBe('5');

    const usun = el.querySelector('.wiersz button') as HTMLButtonElement;
    expect(usun.getAttribute('aria-label')).toBe('Usuń pozycję 1');
    usun.click();
    fixture.detectChanges();
    expect(el.querySelectorAll('.wiersz')).toHaveLength(0);
  });
});
