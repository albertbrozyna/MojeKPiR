import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AgentStrona } from './agent';

const STATUS = {
  wlaczony: true,
  dostawca: 'Ollama',
  model: 'qwen2.5:14b-instruct',
  daneOpuszczajaSerwer: false,
  maksKrokowPlanu: 20,
  maksZnakowWiadomosci: 4000,
};

const KROK = (n: number, extra: object = {}) => ({
  n,
  narzedzie: 'kontrahenci_create',
  argumenty: { nazwa: 'ACME' },
  opis: `Dodaj kontrahenta ${n}`,
  efekt: 'Powstanie kontrahent',
  reczny: false,
  powodReczny: null,
  odwracalny: true,
  zatwierdzony: false,
  status: 'Oczekuje',
  http: null,
  blad: null,
  wynikCofniecia: null,
  ...extra,
});

const SESJA = (status: string, kroki: object[] = [], extra: object = {}) => ({
  id: 's1',
  tytul: 'Nowa',
  status,
  utworzonoO: '2026-12-12T10:00:00Z',
  zmienionoO: '2026-12-12T10:00:00Z',
  wiadomosci: [
    { rola: 'user', tekst: 'dodaj ACME', kiedy: '2026-12-12T10:00:00Z', narzedzia: null },
  ],
  plan: kroki.length
    ? { hash: 'h1', wersja: 1, podsumowanie: 'Dodam ACME', kroki, raportCofniecia: null, ...extra }
    : null,
});

const tick = () => new Promise<void>((resolve) => setTimeout(resolve));

describe('Panel agenta', () => {
  async function start(status: object) {
    TestBed.configureTestingModule({
      imports: [AgentStrona],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AgentStrona);
    fixture.detectChanges();
    http.expectOne('/api/v1/agent/status').flush(status);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const klik = async (testid: string) => {
      (el.querySelector(`[data-testid="${testid}"]`) as HTMLButtonElement).click();
      await tick();
    };
    return { http, fixture, el, klik };
  }

  async function zPlanem() {
    const t = await start(STATUS);
    const textarea = t.el.querySelector('textarea[name="tekst"]') as HTMLTextAreaElement;
    textarea.value = 'dodaj ACME';
    textarea.dispatchEvent(new Event('input'));
    t.fixture.detectChanges();
    await tick();
    t.fixture.detectChanges();
    (t.el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await tick();
    t.http.expectOne('/api/v1/agent/sesje').flush(SESJA('Rozmowa'));
    await tick();
    const msg = t.http.expectOne('/api/v1/agent/sesje/s1/wiadomosci');
    expect(msg.request.body).toEqual({ tekst: 'dodaj ACME' });
    msg.flush(
      SESJA('PlanGotowy', [KROK(1), KROK(2, { reczny: true, powodReczny: 'destrukcyjne' })]),
    );
    await tick();
    t.fixture.detectChanges();
    return t;
  }

  it('pokazuje czytelny stan „agent wyłączony” bez pola rozmowy', async () => {
    const { el } = await start({ ...STATUS, wlaczony: false });
    expect(el.querySelector('[data-testid="agent-wylaczony"]')?.textContent).toContain(
      'Agent wyłączony',
    );
    expect(el.querySelector('textarea')).toBeNull();
  });

  it('ostrzega o wysyłaniu danych poza serwer przy zewnętrznym dostawcy', async () => {
    const { el } = await start({ ...STATUS, dostawca: 'Anthropic', daneOpuszczajaSerwer: true });
    expect(el.querySelector('[data-testid="agent-prywatnosc"]')).not.toBeNull();
  });

  it('pokazuje plan z krokami, a krok ręczny jest wyłączony i oznaczony', async () => {
    const { el } = await zPlanem();
    expect(el.querySelectorAll('[data-testid="krok"]').length).toBe(2);
    expect(el.querySelector('[data-testid="krok-reczny"]')?.textContent).toContain('destrukcyjne');
    const checkboxy = el.querySelectorAll('mat-checkbox');
    expect(checkboxy.length).toBe(2);
    expect(checkboxy[0]?.querySelector('input')?.getAttribute('aria-label')).toBe(
      'Zatwierdź krok 1',
    );
    expect(el.querySelector('[role="status"], [aria-live="polite"]')).not.toBeNull();
  });

  it('zatwierdza tylko zaznaczone kroki, wykonuje i potwierdza', async () => {
    const { el, http, klik, fixture } = await zPlanem();
    await klik('zatwierdz');
    const zatw = http.expectOne('/api/v1/agent/sesje/s1/zatwierdz');
    expect(zatw.request.body).toEqual({ planHash: 'h1', kroki: [1] });
    zatw.flush(SESJA('Zatwierdzona', [KROK(1, { zatwierdzony: true })]));
    await tick();
    fixture.detectChanges();

    await klik('wykonaj');
    http
      .expectOne('/api/v1/agent/sesje/s1/wykonaj')
      .flush(
        SESJA('OczekujePotwierdzenia', [
          KROK(1, { zatwierdzony: true, status: 'Wykonany', http: 201 }),
        ]),
      );
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="podsumowanie"]')?.textContent).toContain(
      'Potwierdzasz?',
    );

    await klik('potwierdz');
    http.expectOne('/api/v1/agent/sesje/s1/potwierdz').flush(SESJA('Potwierdzona', [KROK(1)]));
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="agent-status"]')?.textContent).toContain('Potwierdzona');
    http.verify();
  });

  it('odrzucenie wywołuje cofnięcie i pokazuje raport', async () => {
    const { el, http, klik, fixture } = await zPlanem();
    await klik('zatwierdz');
    http.expectOne('/api/v1/agent/sesje/s1/zatwierdz').flush(SESJA('Zatwierdzona', [KROK(1)]));
    await tick();
    fixture.detectChanges();
    await klik('wykonaj');
    http
      .expectOne('/api/v1/agent/sesje/s1/wykonaj')
      .flush(SESJA('OczekujePotwierdzenia', [KROK(1)]));
    await tick();
    fixture.detectChanges();
    await klik('odrzuc');
    http
      .expectOne('/api/v1/agent/sesje/s1/odrzuc')
      .flush(
        SESJA('Odrzucona', [KROK(1)], { raportCofniecia: 'Cofnięto: 1. Nie cofnięto: brak.' }),
      );
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="raport-cofniecia"]')?.textContent).toContain(
      'Nie cofnięto',
    );
  });

  it('edycja kroku wysyła PUT z hashem planu, a niepoprawny JSON nie wychodzi na serwer', async () => {
    const { el, http, fixture } = await zPlanem();
    const edytuj = [...el.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Edytuj'),
    ) as HTMLButtonElement;
    edytuj.click();
    fixture.detectChanges();
    await tick();
    fixture.detectChanges();
    const pole = el.querySelector('textarea[name="args"]') as HTMLTextAreaElement;
    pole.value = '{zepsute';
    pole.dispatchEvent(new Event('input'));
    const zapisz = [...el.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Zapisz krok'),
    ) as HTMLButtonElement;
    zapisz.click();
    await tick();
    fixture.detectChanges();
    http.expectNone('/api/v1/agent/sesje/s1/plan/kroki/1');
    expect(el.querySelector('[data-testid="agent-blad"]')?.textContent).toContain('JSON');

    pole.value = '{"nazwa":"Inna"}';
    pole.dispatchEvent(new Event('input'));
    zapisz.click();
    await tick();
    const put = http.expectOne('/api/v1/agent/sesje/s1/plan/kroki/1');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ planHash: 'h1', argumenty: { nazwa: 'Inna' } });
    put.flush(SESJA('PlanGotowy', [KROK(1, { argumenty: { nazwa: 'Inna' } })]));
    await tick();
  });

  it('pokazuje błąd z serwera (np. brak uprawnień) w regionie alertu', async () => {
    const { el, http, fixture } = await zPlanem();
    const zatw = el.querySelector('[data-testid="zatwierdz"]') as HTMLButtonElement;
    zatw.click();
    await tick();
    http
      .expectOne('/api/v1/agent/sesje/s1/zatwierdz')
      .flush({ title: 'Plan został zmieniony.' }, { status: 409, statusText: 'Conflict' });
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Plan został zmieniony');
  });
});
