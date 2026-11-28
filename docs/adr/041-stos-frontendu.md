# ADR-041: Stos frontendu

- **Status:** Zaproponowany (decyzja właściciela Q-14, 2026-11-26; wersje zweryfikowane w F0)
- **Data:** 2026-11-27
- **Etap:** F0

## Decyzja

Angular 22.3 + TypeScript 6 w `web/`, standalone components, signals, `OnPush`, `strict` + `strictTemplates` + `noUncheckedIndexedAccess`, SPA bez SSR serwowana przez API (jeden origin, ADR-042). Angular Material + CDK (motyw M3, kontrast AA), język źródłowy `pl` (`@angular/localize`, `LOCALE_ID=pl`). Testy: Vitest (domyślny runner CLI) z pokryciem v8; Playwright + `@axe-core/playwright` (WCAG 2.1 AA). ESLint (`angular-eslint`, reguły a11y szablonów) + Prettier; zakazy: `innerHTML`, `bypassSecurityTrust*`, `localStorage`/`sessionStorage` w `core/auth`.

## Konsekwencje

- **CSP bez zewnętrznych źródeł:** brak Google Fonts/CDN (`font-src`/`style-src` = `self`); typografia systemowa, `inlineCritical` wyłączone, `ngCspNonce="{{CSP_NONCE}}"` na `<mkp-root>` (nonce podstawia `SpaHosting`). Ikony Material (font) dopiero po self-hostingu (F1a).
- Node 22 LTS (`web/.nvmrc`); w CI wersja z runnera, sprawdzana względem `.nvmrc`.
- V-29 (WCAG/EAA, licencje) pozostaje do przeglądu — L-04 w BACKLOG.
- **Zależność `qrcode` 1.5.4** (+ `@types/qrcode` 1.5.5, dev): generowanie kodu QR MFA po stronie przeglądarki (sekret nie opuszcza klienta). Licencja MIT, https://www.npmjs.com/package/qrcode, zweryfikowano 2026-11-28 (`npm view`). CommonJS — `allowedCommonJsDependencies`.
