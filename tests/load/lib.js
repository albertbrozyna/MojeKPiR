// Wspólne ustawienia testów k6. Zmienne: BASE_URL, TOKEN (Bearer, firma demo), TENANT.
export const BASE = __ENV.BASE_URL || 'http://localhost:8080';
export const headers = () => ({
  Authorization: `Bearer ${__ENV.TOKEN || ''}`,
  'Content-Type': 'application/json',
  'Accept-Language': 'pl',
});
// Budżety p95 (ms) — cele z docs/OPERATIONS.md, sekcja „Budżety wydajności”.
export const budgets = {
  lista: 400,
  zapis: 800,
  raport: 1500,
  import: 3000,
};
