import { routes } from './app.routes';

describe('trasy', () => {
  it('każdy ekran ma tytuł strony, który czytnik ekranu ogłasza po przejściu', () => {
    const bez = routes.filter((r) => r.loadComponent && !r.title).map((r) => r.path);
    expect(bez).toEqual([]);
  });
});
