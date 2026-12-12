import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { MatDialog } from '@angular/material/dialog';
import { of } from 'rxjs';
import { ActionBar, ariaSkrot, bezpiecznaIkona, klasaStylu, pasujeSkrot } from './action-bar';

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

  describe('dostosowania z serwera (ADR-047)', () => {
    const baza: AkcjaZasobu = {
      id: 'a',
      label: 'A',
      method: 'POST',
      href: '/api/v1/x/a',
      enabled: true,
      disabledReason: null,
    };

    function utworz(akcje: AkcjaZasobu[]) {
      TestBed.configureTestingModule({
        imports: [ActionBar],
        providers: [provideHttpClient(), provideHttpClientTesting()],
      });
      const fixture = TestBed.createComponent(ActionBar);
      fixture.componentRef.setInput('akcje', akcje);
      fixture.detectChanges();
      return fixture;
    }

    it('zachowuje kolejność z serwera i pokazuje etykietę oraz klasę stylu', () => {
      const fixture = utworz([
        { ...baza, id: 'b', label: 'Druga', style: 'danger' },
        { ...baza, id: 'a', label: 'Pierwsza', style: 'primary' },
      ]);
      const przyciski = Array.from(
        (fixture.nativeElement as HTMLElement).querySelectorAll('button'),
      );
      expect(przyciski.map((b) => b.textContent?.trim())).toEqual(['Druga', 'Pierwsza']);
      expect(przyciski[0]?.classList.contains('styl-danger')).toBe(true);
      expect(przyciski[1]?.classList.contains('styl-primary')).toBe(true);
    });

    it('nieznany styl z serwera nie trafia do klas CSS', () => {
      expect(klasaStylu('danger')).toBe('styl-danger');
      expect(klasaStylu('x" onclick="evil')).toBe('');
      expect(klasaStylu(null)).toBe('');
    });

    it('ikona tylko z bezpiecznego zbioru znaków', () => {
      expect(bezpiecznaIkona('inventory_2')).toBe('inventory_2');
      expect(bezpiecznaIkona('<script>')).toBeNull();
      const fixture = utworz([{ ...baza, icon: 'send' }]);
      expect((fixture.nativeElement as HTMLElement).querySelector('mat-icon')?.textContent).toBe(
        'send',
      );
    });

    it('grupuje akcje z tą samą grupą w jednym menu w miejscu pierwszej z nich', () => {
      const fixture = utworz([
        { ...baza, id: 'a', label: 'A' },
        { ...baza, id: 'b', label: 'B', group: 'Więcej' },
        { ...baza, id: 'c', label: 'C' },
        { ...baza, id: 'd', label: 'D', group: 'Więcej' },
      ]);
      const przyciski = Array.from(
        (fixture.nativeElement as HTMLElement).querySelectorAll('button'),
      );
      expect(przyciski.map((b) => b.textContent?.trim())).toEqual(['A', 'Więcej', 'C']);
    });

    it('akcja z `confirm` pyta o potwierdzenie tekstem z serwera i nie wykonuje się po odmowie', async () => {
      const fixture = utworz([{ ...baza, confirm: 'Na pewno?' }]);
      const http = TestBed.inject(HttpTestingController);
      const otworz = vi
        .spyOn(fixture.debugElement.injector.get(MatDialog), 'open')
        .mockReturnValue({ afterClosed: () => of(false) } as never);
      (fixture.nativeElement as HTMLElement).querySelector('button')?.click();
      await fixture.whenStable();
      expect(otworz).toHaveBeenCalledWith(expect.anything(), { data: { komunikat: 'Na pewno?' } });
      http.expectNone('/api/v1/x/a');
    });

    it('skrót klawiszowy uruchamia akcję tylko gdy jest włączona i poza polem edycji', async () => {
      const fixture = utworz([
        { ...baza, id: 'a', shortcut: 'Ctrl+Shift+K' },
        { ...baza, id: 'b', href: '/api/v1/x/b', shortcut: 'Alt+B', enabled: false },
      ]);
      const http = TestBed.inject(HttpTestingController);
      document.dispatchEvent(
        new KeyboardEvent('keydown', { code: 'KeyB', altKey: true, bubbles: true }),
      );
      http.expectNone('/api/v1/x/b');

      const pole = document.createElement('input');
      document.body.appendChild(pole);
      pole.dispatchEvent(
        new KeyboardEvent('keydown', {
          code: 'KeyK',
          ctrlKey: true,
          shiftKey: true,
          bubbles: true,
        }),
      );
      http.expectNone('/api/v1/x/a');
      pole.remove();

      document.dispatchEvent(
        new KeyboardEvent('keydown', {
          code: 'KeyK',
          ctrlKey: true,
          shiftKey: true,
          bubbles: true,
        }),
      );
      http.expectOne('/api/v1/x/a').flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();
    });

    it('rozpoznaje skróty po kodzie klawisza i modyfikatorach', () => {
      const e = { code: 'KeyK', ctrlKey: true, altKey: false, shiftKey: true, metaKey: false };
      expect(pasujeSkrot('Ctrl+Shift+K', e)).toBe(true);
      expect(pasujeSkrot('Ctrl+K', e)).toBe(false);
      expect(pasujeSkrot('Ctrl+Shift+L', e)).toBe(false);
      expect(pasujeSkrot('5', { ...e, code: 'Digit5', ctrlKey: false, shiftKey: false })).toBe(
        true,
      );
      expect(ariaSkrot('Ctrl+Shift+K')).toBe('Control+Shift+K');
    });
  });
});
