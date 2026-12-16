import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirBufor } from './kpir-bufor';

const tick = () => new Promise<void>((r) => setTimeout(r));

const wpis = (id: string, opis: string) => ({
  id,
  status: 'Roboczy',
  dataZdarzenia: '2026-03-05',
  teksty: { numer_dowodu: `FV ${id}`, opis_zdarzenia: opis },
  kwoty: { przychod_sprzedaz: '100.00' },
});

describe('KpirBufor', () => {
  async function start(zgoda = true) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const pyta = vi.fn().mockResolvedValue(zgoda);
    TestBed.inject(Potwierdzenie).zapytaj = pyta;
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirBufor);
    fixture.detectChanges();
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/wpisy' && r.params.get('status') === 'Roboczy')
      .flush({ items: [wpis('a', 'Pierwszy'), wpis('b', 'Drugi')], nextCursor: null });
    http
      .expectOne((r) => r.url === '/api/v1/kpir/wzor')
      .flush({ wersja: '2026', pola: [{ kod: 'przychod_sprzedaz', etykieta: 'Sprzedaż' }] });
    await tick();
    fixture.detectChanges();
    return { http, fixture, pyta, el: fixture.nativeElement as HTMLElement };
  }

  const przycisk = (el: HTMLElement, tekst: string) =>
    Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes(tekst))!;

  it('pokazuje zapisy bufora z etykietami kwot z wzoru; księgowanie zaznaczonych wymaga zaznaczenia', async () => {
    const { fixture, el, http, pyta } = await start();
    expect(el.querySelectorAll('tbody tr')).toHaveLength(2);
    expect(el.textContent).toContain('Sprzedaż');
    expect(przycisk(el, 'Zaksięguj zaznaczone').disabled).toBe(true);

    const [pierwszy] = Array.from(el.querySelectorAll('tbody input[type="checkbox"]'));
    (pierwszy as HTMLInputElement).click();
    fixture.detectChanges();
    expect(przycisk(el, 'Zaksięguj zaznaczone').disabled).toBe(false);
    przycisk(el, 'Zaksięguj zaznaczone').click();
    await tick();
    expect(pyta).toHaveBeenCalled();
    const ksieguj = http.expectOne('/api/v1/kpir/wpisy/zaksieguj');
    expect(ksieguj.request.body).toEqual({ ids: ['a'] });
    ksieguj.flush([{ id: 'a', lp: 5, lpMiesiac: 1 }]);
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/wpisy')
      .flush({ items: [wpis('b', 'Drugi')], nextCursor: null });
    http.expectOne((r) => r.url === '/api/v1/kpir/wzor').flush({ wersja: '2026', pola: [] });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Lp 5');
    http.verify();
  });

  it('księgowanie całego miesiąca wysyła okres, a odmowa potwierdzenia nic nie wysyła', async () => {
    const { el, http, pyta } = await start(false);
    przycisk(el, 'Zaksięguj cały miesiąc').click();
    await tick();
    expect(pyta).toHaveBeenCalled();
    http.expectNone('/api/v1/kpir/wpisy/zaksieguj');

    pyta.mockResolvedValue(true);
    przycisk(el, 'Zaksięguj cały miesiąc').click();
    await tick();
    const r = http.expectOne('/api/v1/kpir/wpisy/zaksieguj');
    expect(r.request.body).toEqual({ okres: expect.stringMatching(/^\d{4}-\d{2}$/) });
    r.flush({ title: 'Okres zamknięty', status: 422 }, { status: 422, statusText: 'x' });
    await tick();
  });
});
