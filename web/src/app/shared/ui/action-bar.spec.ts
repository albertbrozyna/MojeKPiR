import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { ActionBar } from './action-bar';

const AKCJE: AkcjaZasobu[] = [
  {
    id: 'edytuj',
    label: 'Edytuj',
    method: 'PUT',
    href: '/api/v1/x/1',
    enabled: false,
    disabledReason: 'Brak uprawnienia.',
  },
  {
    id: 'archiwizuj',
    label: 'Archiwizuj',
    method: 'POST',
    href: '/api/v1/x/1/archiwizuj',
    enabled: true,
    disabledReason: null,
  },
];

describe('ActionBar', () => {
  it('renderuje akcje z serwera; wyłączona pokazuje powód, a nie jest klikalna', () => {
    TestBed.configureTestingModule({
      imports: [ActionBar],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(ActionBar);
    fixture.componentRef.setInput('akcje', AKCJE);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const przyciski = Array.from(el.querySelectorAll('button'));
    expect(przyciski).toHaveLength(2);
    expect(przyciski[0]?.disabled).toBe(true);
    expect(przyciski[0]?.getAttribute('aria-describedby')).toBe('powod-edytuj');
    expect(el.textContent).toContain('Brak uprawnienia.');
    expect(przyciski[1]?.disabled).toBe(false);
  });

  it('wykonuje akcję metodą i adresem z serwera z Idempotency-Key', async () => {
    TestBed.configureTestingModule({
      imports: [ActionBar],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(ActionBar);
    fixture.componentRef.setInput('akcje', AKCJE);
    const wykonane: string[] = [];
    fixture.componentInstance.wykonano.subscribe((a) => wykonane.push(a.id));
    fixture.detectChanges();
    (fixture.nativeElement as HTMLElement).querySelectorAll('button')[1]?.click();
    const req = http.expectOne('/api/v1/x/1/archiwizuj');
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    req.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    expect(wykonane).toEqual(['archiwizuj']);
    http.verify();
  });
});
