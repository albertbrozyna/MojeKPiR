// Przegląd czasów wszystkich odczytów bez parametrów w ścieżce (z docs/api/openapi-v1.json), bez k6. Pokazuje najwolniejsze i te ponad budżetem z lib.js.
// Użycie: . /tmp/mojekpir-e2e/env ; node tests/load/przeglad.mjs [powtórzenia=10] [filtr]
// Zmienne: E2E_BASE_URL, E2E_USER, E2E_PASSWORD (konto demo ze scripts/e2e-local.sh), BUDZET (ms, domyślnie 400), ILE (ile najwolniejszych pokazać).
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const BAZA = process.env.E2E_BASE_URL ?? 'http://localhost:8080';
const POWTORZENIA = Number(process.argv[2] ?? 10);
const FILTR = process.argv[3] ?? '';
const BUDZET = Number(process.env.BUDZET ?? 400);
const korzen = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const openapi = JSON.parse(readFileSync(join(korzen, 'docs/api/openapi-v1.json'), 'utf8'));
const dzis = new Date();
const ROK = dzis.getFullYear();
const iso = (d) => d.toISOString().slice(0, 10);

const login = await fetch(`${BAZA}/api/v1/auth/login`, {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ email: process.env.E2E_USER, password: process.env.E2E_PASSWORD }),
});
if (!login.ok) {
  console.error(`Logowanie: ${login.status} ${await login.text()}`);
  process.exit(1);
}
let token = (await login.json()).accessToken;
const zapytaj = (url, init = {}) => fetch(`${BAZA}${url}`, { ...init, headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json', ...init.headers } });

const firmy = await (await zapytaj('/api/v1/me/firmy')).json().catch(() => []);
if (Array.isArray(firmy) && firmy[0]) {
  const id = firmy[0].id ?? firmy[0].tenantId;
  const zmiana = await zapytaj('/api/v1/auth/switch-tenant', { method: 'POST', body: JSON.stringify({ tenantId: id }) });
  if (zmiana.ok) token = (await zmiana.json()).accessToken ?? token;
}

/** Wartości wymaganych parametrów zapytania; nieznane pomijamy, a endpoint z odpowiedzią 4xx trafia na listę pominiętych. */
const PARAMETRY = {
  rok: String(ROK), miesiac: String(dzis.getMonth() + 1), dataOd: `${ROK}-01-01`, dataDo: `${ROK}-12-31`, od: `${ROK}-01-01`, do: `${ROK}-12-31`,
  data: iso(dzis), naDzien: iso(dzis), okres: iso(dzis).slice(0, 7), q: 'usługa',
};
const wyniki = [];
const pominiete = [];
for (const [szablon, metody] of Object.entries(openapi.paths)) {
  const sciezka = szablon.replace('v{version}', 'v1');
  if (!metody.get || sciezka.includes('{') || !sciezka.includes(FILTR) || sciezka.includes('/plik')) continue;
  const parametry = (metody.get.parameters ?? []).filter((p) => p.in === 'query' && p.name in PARAMETRY && (p.required || p.name === 'rok'));
  const url = parametry.length ? `${sciezka}?${parametry.map((p) => `${p.name}=${encodeURIComponent(PARAMETRY[p.name])}`).join('&')}` : sciezka;
  const czasy = [];
  let status = 0;
  let rozmiar = 0;
  for (let i = 0; i <= POWTORZENIA; i++) {
    const start = performance.now();
    const r = await zapytaj(url);
    rozmiar = (await r.arrayBuffer()).byteLength;
    status = r.status;
    if (!r.ok) break;
    // Pierwsze żądanie rozgrzewa (JIT, plany zapytań) i nie wchodzi do wyniku.
    if (i > 0) czasy.push(performance.now() - start);
  }
  if (status >= 300) {
    pominiete.push(`${status} ${url}`);
    continue;
  }
  czasy.sort((a, b) => a - b);
  wyniki.push({ url, p50: Math.round(czasy[Math.floor(czasy.length / 2)]), p95: Math.round(czasy[Math.min(czasy.length - 1, Math.ceil(czasy.length * 0.95) - 1)]), kB: Math.round(rozmiar / 1024) });
}

wyniki.sort((a, b) => b.p50 - a.p50);
console.table(wyniki.slice(0, Number(process.env.ILE ?? 25)));
const ponad = wyniki.filter((w) => w.p95 > BUDZET);
console.log(`Sprawdzone: ${wyniki.length}, pominięte (4xx): ${pominiete.length}, ponad budżetem ${BUDZET} ms: ${ponad.length}, mediana p50: ${wyniki[Math.floor(wyniki.length / 2)]?.p50} ms`);
if (process.env.POMINIETE) console.log(pominiete.join('\n'));
process.exitCode = ponad.length > 0 ? 1 : 0;
