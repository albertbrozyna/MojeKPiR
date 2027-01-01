import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { KpirAutoksiegowanie, etykietaStatusuAutoksiegowania } from './kpir-autoksiegowanie';

const tick = () => new Promise<void>((r) => setTimeout(r));

const wpis = (id: string, status: string) => ({
  id,
  dokumentId: 'd-' + id,
  regula: 'faktura-sprzedazy',
  status,
  kodPowodu: status === 'Odrzucony' ? 'kpir.autoksiegowanie_brak_reguly' : null,
  wpisId: status === 'WpisUtworzony' ? 'w-1' : null,
  link: status === 'WpisUtworzony' ? '/kpir/zapis/w-1' : null,
  dataZdarzenia: '2026-03-10',
  powod: status === 'Pominiety' ? 'Metoda kasowa PIT' : null,
  dokument: 'FV/' + id,
  linkDokumentu: '/faktury/d-' + id,
  bezMetodyKasowej: false,
  wyborMetodyKasowej: status === 'Pominiety',
  liczbaProb: 1,
  utworzonoO: '2026-03-10T10:00:00Z',
  zmienionoO: '2026-03-10T10:00:00Z',
});

describe('KpirAutoksiegowanie', () => {
  it('formatuje status', () => {
    expect(etykietaStatusuAutoksiegowania('Odrzucony')).toBe('Odrzucony');
    expect(etykietaStatusuAutoksiegowania('WpisUtworzony')).toBe('Wpis utworzony');
  });

  async function start() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirAutoksiegowanie);
    fixture.detectChanges();
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/autoksiegowanie' && !r.params.has('status'))
      .flush([wpis('a', 'WpisUtworzony'), wpis('b', 'Odrzucony'), wpis('c', 'Pominiety')]);
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  const wiersz = (el: HTMLElement, n: number) =>
    el.querySelectorAll('tbody > tr')[n] as HTMLElement;
  const przycisk = (kontener: HTMLElement, tekst: string) =>
    Array.from(kontener.querySelectorAll('button')).find((b) => b.textContent?.includes(tekst));

  it('„Ponów” tylko dla odrzuconych; po ponowieniu odświeża listę', async () => {
    const { http, fixture, el } = await start();
    expect(przycisk(wiersz(el, 0), 'Ponów')).toBeUndefined();
    expect(przycisk(wiersz(el, 2), 'Ponów')).toBeUndefined();
    przycisk(wiersz(el, 1), 'Ponów')!.click();
    await tick();
    http.expectOne('/api/v1/kpir/autoksiegowanie/b/ponow').flush(wpis('b', 'WpisUtworzony'));
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/autoksiegowanie')
      .flush([wpis('b', 'WpisUtworzony')]);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Ponowiono auto-księgowanie.');
    http.verify();
  });

  it('dokument czekający na zapłatę można zaksięgować od razu', async () => {
    const { http, fixture, el } = await start();
    expect(wiersz(el, 2).textContent).toContain('Metoda kasowa PIT');
    expect(wiersz(el, 2).querySelector('a')?.getAttribute('href')).toBe('/faktury/d-c');
    expect(przycisk(wiersz(el, 0), 'Księguj od razu')).toBeUndefined();
    przycisk(wiersz(el, 2), 'Księguj od razu')!.click();
    await tick();
    const r = http.expectOne('/api/v1/kpir/autoksiegowanie/c/metoda-kasowa');
    expect(r.request.body).toEqual({ stosuj: false });
    r.flush(wpis('c', 'WpisUtworzony'));
    await tick();
    http
      .expectOne((x) => x.url === '/api/v1/kpir/autoksiegowanie')
      .flush([{ ...wpis('c', 'WpisUtworzony'), bezMetodyKasowej: true, wyborMetodyKasowej: true }]);
    await tick();
    fixture.detectChanges();
    expect(przycisk(wiersz(el, 0), 'Księguj w dniu zapłaty')).toBeDefined();
    http.verify();
  });

  it('filtr statusu trafia do zapytania', async () => {
    const { http, fixture } = await start();
    fixture.componentInstance['filtr'] = 'Odrzucony';
    const wynik = fixture.componentInstance['zaladuj']();
    await tick();
    const r = http.expectOne((x) => x.url === '/api/v1/kpir/autoksiegowanie');
    expect(r.request.params.get('status')).toBe('Odrzucony');
    r.flush([wpis('b', 'Odrzucony')]);
    await wynik;
    http.verify();
  });
});
