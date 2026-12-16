import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { KpirService } from './kpir.service';

const tick = () => new Promise<void>((r) => setTimeout(r));

describe('KpirService', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return { kpir: TestBed.inject(KpirService), http: TestBed.inject(HttpTestingController) };
  }

  it('metadane formularza: dzień wzoru jako parametr naDzien (opcjonalny)', async () => {
    const { kpir, http } = utworz();
    const bez = kpir.metadaneFormularza();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/metadane-formularza' && !r.params.has('naDzien'))
      .flush({
        wersjaWzoru: '2026',
        naDzien: '2026-03-01',
        pola: [],
      });
    expect((await bez).wersjaWzoru).toBe('2026');
    const z = kpir.metadaneFormularza('2026-03-05');
    http
      .expectOne((r) => r.params.get('naDzien') === '2026-03-05')
      .flush({ wersjaWzoru: '2026', naDzien: '2026-03-05', pola: [] });
    await z;
    http.verify();
  });

  it('bufor: dociąga kolejne strony kursorem i filtruje po statusie Roboczy', async () => {
    const { kpir, http } = utworz();
    const wynik = kpir.bufor(2026, 3);
    const pierwsza = http.expectOne(
      (r) => r.url === '/api/v1/kpir/wpisy' && !r.params.has('cursor'),
    );
    expect(pierwsza.request.params.get('rok')).toBe('2026');
    expect(pierwsza.request.params.get('miesiac')).toBe('3');
    expect(pierwsza.request.params.get('status')).toBe('Roboczy');
    pierwsza.flush({ items: [{ id: 'a' }], nextCursor: 'k1' });
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/wpisy' && r.params.get('cursor') === 'k1')
      .flush({ items: [{ id: 'b' }], nextCursor: null });
    expect((await wynik).map((w) => w.id)).toEqual(['a', 'b']);
    http.verify();
  });

  it('tworzenie wysyła klucz idempotencji, a księgowanie przyjmuje listę albo okres', async () => {
    const { kpir, http } = utworz();
    const utworzony = kpir.utworz({ dataZdarzenia: '2026-03-05' });
    const post = http.expectOne('/api/v1/kpir/wpisy');
    expect(post.request.method).toBe('POST');
    expect(post.request.headers.get('Idempotency-Key')).toBeTruthy();
    post.flush({ id: 'x' });
    await utworzony;

    const ids = kpir.zaksieguj({ ids: ['x'] });
    const r1 = http.expectOne('/api/v1/kpir/wpisy/zaksieguj');
    expect(r1.request.body).toEqual({ ids: ['x'] });
    r1.flush([]);
    await ids;
    const okres = kpir.zaksieguj({ okres: '2026-03' });
    const r2 = http.expectOne('/api/v1/kpir/wpisy/zaksieguj');
    expect(r2.request.body).toEqual({ okres: '2026-03' });
    r2.flush([]);
    await okres;
  });

  it('korekta, storno i odblokowanie okresu wysyłają uzasadnienie', async () => {
    const { kpir, http } = utworz();
    const k = kpir.korygujTresc('w1', { teksty: { opis_zdarzenia: 'Nowy' } }, 'literówka');
    const rk = http.expectOne('/api/v1/kpir/wpisy/w1/korekta-tresci');
    expect(rk.request.body).toEqual({
      tresc: { teksty: { opis_zdarzenia: 'Nowy' } },
      uzasadnienie: 'literówka',
    });
    rk.flush({});
    await k;
    const s = kpir.storno('w1', '2026-03-31', null);
    const rs = http.expectOne('/api/v1/kpir/wpisy/w1/storno');
    expect(rs.request.body).toEqual({ data: '2026-03-31', uzasadnienie: null });
    rs.flush({});
    await s;
    const o = kpir.odblokujOkres(2026, 3, 'korekta błędu');
    const ro = http.expectOne('/api/v1/kpir/okresy/2026/3/odblokuj');
    expect(ro.request.body).toEqual({ uzasadnienie: 'korekta błędu' });
    ro.flush({});
    await o;
    const z = kpir.zamknijOkres(2026, 3);
    http.expectOne('/api/v1/kpir/okresy/2026/3/zamknij').flush({});
    await z;
    const b = kpir.zablokujOkres(2026, 3);
    http.expectOne('/api/v1/kpir/okresy/2026/3/zablokuj').flush({});
    await b;
    http.verify();
  });
});
