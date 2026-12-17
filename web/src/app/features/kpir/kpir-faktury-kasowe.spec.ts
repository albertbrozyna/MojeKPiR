import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { KpirFakturaKasowa } from './kpir-faktura-kasowa';
import { KpirFakturyKasowe } from './kpir-faktury-kasowe';

const tick = () => new Promise<void>((r) => setTimeout(r));

function pole(name: string, type: TypPola, reszta: Partial<MetadanePola> = {}): MetadanePola {
  return {
    name,
    type,
    label: name,
    order: 1,
    section: null,
    required: false,
    minLength: null,
    maxLength: null,
    min: null,
    max: null,
    pattern: null,
    options: null,
    lookupSource: null,
    visible: true,
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
    ...reszta,
  };
}

const META = {
  pola: [pole('numer', 'text', { required: true }), pole('kwotaNaleznosci', 'money')],
  uklad: null,
  polaUregulowania: [pole('data', 'date'), pole('kwota', 'money')],
  ukladUregulowania: null,
  polaMetodyKasowej: [pole('przychodPoprzedniegoRoku', 'money'), pole('kontynuacja', 'boolean')],
  ukladMetodyKasowej: null,
};

const METODA = {
  rok: new Date().getFullYear(),
  stosowana: false,
  przychodPoprzedniegoRoku: null,
  dataOswiadczenia: null,
  kontynuacja: false,
  rozpoczecieDzialalnosci: null,
  uwagi: null,
  limitPrzychodow: '2000000.00',
  terminOswiadczenia: '2026-02-20',
  lataDoPowstaniaPrzychodu: 2,
};

const przycisk = (el: HTMLElement, tekst: string) =>
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === tekst);

describe('KpirFakturyKasowe', () => {
  it('metoda kasowa z limitu reguły i zapis znacznika; lista faktur z metadanych', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirFakturyKasowe);
    const rok = new Date().getFullYear();
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/faktury-kasowe/metadane-formularza').flush(META);
    http.expectOne(`/api/v1/kpir/metoda-kasowa/${rok}`).flush(METODA);
    http
      .expectOne('/api/v1/kpir/faktury-kasowe/metadane-listy')
      .flush({ columns: [], filters: [], sorts: [] });
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/faktury-kasowe').flush([]);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('2000000.00');
    expect(el.textContent).toContain('Niezadeklarowana');

    const input = el.querySelector<HTMLInputElement>('mkp-dynamic-form input')!;
    input.value = '150000';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    przycisk(el, 'Zapisz')!.click();
    await tick();
    const req = http.expectOne((r) => r.method === 'PUT');
    expect(req.request.url).toBe(`/api/v1/kpir/metoda-kasowa/${rok}`);
    req.flush({ ...METODA, stosowana: true });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Metoda kasowa zapisana.');
    expect(el.textContent).toContain('Stosowana');
  });
});

describe('KpirFakturaKasowa', () => {
  it('nowa faktura z uregulowaniem: payload i przejście do faktury', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({}) } } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(KpirFakturaKasowa);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/faktury-kasowe/metadane-formularza').flush(META);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    przycisk(el, 'Dodaj uregulowanie')!.click();
    fixture.detectChanges();
    const pola = el.querySelectorAll<HTMLInputElement>('mkp-dynamic-form input');
    pola[0]!.value = 'FV/1';
    pola[0]!.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    przycisk(el, 'Zapisz')!.click();
    await tick();
    const req = http.expectOne((r) => r.method === 'POST');
    expect(req.request.body).toMatchObject({ numer: 'FV/1' });
    expect(req.request.body.uregulowania).toHaveLength(1);
    req.flush({ id: 'f1' });
    await tick();
    expect(nawiguj).toHaveBeenCalledWith(['/kpir/faktury-kasowe', 'f1']);
  });
});
