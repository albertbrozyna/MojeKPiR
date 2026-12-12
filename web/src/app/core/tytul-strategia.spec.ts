import { Title } from '@angular/platform-browser';
import { TestBed } from '@angular/core/testing';
import { Router, TitleStrategy, provideRouter } from '@angular/router';
import { TytulStrategia } from './tytul-strategia';

describe('TytulStrategia', () => {
  it('ustawia tytuł karty „ekran — MojeKPiR”, a bez tytułu trasy samo „MojeKPiR”', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'a', title: 'Kontrahenci', children: [] },
          { path: 'b', children: [] },
        ]),
        { provide: TitleStrategy, useClass: TytulStrategia },
      ],
    });
    const router = TestBed.inject(Router);
    const title = TestBed.inject(Title);
    await router.navigateByUrl('/a');
    expect(title.getTitle()).toBe('Kontrahenci — MojeKPiR');
    await router.navigateByUrl('/b');
    expect(title.getTitle()).toBe('MojeKPiR');
  });
});
