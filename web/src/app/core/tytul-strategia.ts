import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';

/** Tytuł karty przeglądarki: „{ekran} — MojeKPiR” (WCAG 2.4.2; czytnik ekranu zapowiada nowy ekran po nawigacji). */
@Injectable({ providedIn: 'root' })
export class TytulStrategia extends TitleStrategy {
  private readonly title = inject(Title);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const tytul = this.buildTitle(snapshot);
    this.title.setTitle(tytul ? `${tytul} — MojeKPiR` : 'MojeKPiR');
  }
}
