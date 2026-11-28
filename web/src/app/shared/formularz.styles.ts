/** Wspólne style prostych formularzy (jedna kolumna, czytelny błąd). */
export const FORMULARZ_STYLE = `
  form { display: flex; flex-direction: column; gap: 8px; max-width: 360px; }
  .blad { color: var(--mat-sys-error); }
  .qr { width: 200px; height: 200px; }
  code { word-break: break-all; }
`;
