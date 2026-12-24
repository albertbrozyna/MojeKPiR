import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { PozycjaMenu } from '../../core/auth/models';
import { grupaAdresu, grupujMenu } from './grupy-menu';
import { MenuBoczne } from './menu-boczne';

const p = (kod: string, etykieta: string, sciezka: string, grupa: string): PozycjaMenu => ({
  kod,
  etykieta,
  sciezka,
  ikona: null,
  wymaganeUprawnienie: null,
  kolejnosc: 1,
  grupa,
});

const GRUPY = grupujMenu([
  p('faktury', 'Faktury sprzedaży', '/faktury', 'Dokumenty'),
  p('firma', 'Firma', '/firma', 'Dane'),
  p('wydruki', 'Wydruki i e-mail', '/firma/wydruki', 'Ustawienia'),
]);

describe('MenuBoczne', () => {
  async function utworz(adres = '/') {
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: '**', children: [] }])],
    });
    await TestBed.inject(Router).navigateByUrl(adres);
    const fixture = TestBed.createComponent(MenuBoczne);
    fixture.componentRef.setInput('grupy', GRUPY);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      el,
      otwarte: () =>
        [...el.querySelectorAll('.grupa[aria-expanded="true"]')].map((b) => b.textContent?.trim()),
      aktywne: () => [...el.querySelectorAll('a.aktywna')].map((a) => a.textContent?.trim()),
    };
  }

  it('dobiera grupę po najdłuższej ścieżce', () => {
    expect(grupaAdresu(GRUPY, '/firma/wydruki?x=1')).toBe('Ustawienia');
    expect(grupaAdresu(GRUPY, '/firma/rachunki')).toBe('Dane');
    expect(grupaAdresu(GRUPY, '/fakturyzacja')).toBeNull();
  });

  it('otwiera grupę bieżącego ekranu i podświetla tylko jego pozycję', async () => {
    const m = await utworz('/firma/wydruki');
    expect(m.otwarte()).toEqual(['Ustawienia']);
    expect(m.aktywne()).toEqual(['Wydruki i e-mail']);
    expect(m.el.querySelectorAll('a[aria-current="page"]')).toHaveLength(1);
  });

  it('podświetla pozycję także na jej podstronie', async () => {
    const m = await utworz('/firma/nowa');
    expect(m.aktywne()).toEqual(['Firma']);
  });

  it('kliknięcie zwija i rozwija grupę', async () => {
    const m = await utworz('/faktury');
    m.el.querySelector<HTMLButtonElement>('.grupa')?.click();
    await m.fixture.whenStable();
    expect(m.otwarte()).toEqual([]);
  });

  it('szuka bez polskich znaków i pokazuje trafienia', async () => {
    const m = await utworz();
    const pole = m.el.querySelector('input') as HTMLInputElement;
    pole.value = 'sprzedazy';
    pole.dispatchEvent(new Event('input'));
    await m.fixture.whenStable();
    expect([...m.el.querySelectorAll('nav a')].map((a) => a.textContent?.trim())).toEqual([
      'Faktury sprzedaży',
    ]);
    expect(m.otwarte()).toEqual(['Dokumenty']);
    pole.value = 'xyz';
    pole.dispatchEvent(new Event('input'));
    await m.fixture.whenStable();
    expect(m.el.querySelector('[role="status"]')?.textContent).toContain('Nic nie pasuje');
  });
});
