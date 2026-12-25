// Poprawki wygenerowanego klienta NSwag (ADR-043), wykonywane po `nswag run` — deterministyczne, więc `api:check` działa w CI.
// 1) Snapshot OpenAPI zawiera ścieżki `/api/v{version}/…` bez parametru wersji — klient celuje w v1.
// 2) Parametr zapytania `do` (audyt, zakupy i uzgodnienie z KSeF) jest słowem zastrzeżonym JS — zmienna lokalna dostaje nazwę `doDaty`,
//    nazwa parametru w URL pozostaje `do`.
import { readFileSync, writeFileSync } from 'node:fs';

const plik = new URL('../src/app/api/generated/api-client.ts', import.meta.url);
let kod = readFileSync(plik, 'utf8');

kod = kod.replaceAll('/api/v{version}/', '/api/v1/');
kod = kod
  .replaceAll('do?: string | undefined', 'doDaty?: string | undefined')
  .replaceAll('@param do (optional)', '@param doDaty (optional)')
  .replaceAll('if (do === null)', 'if (doDaty === null)')
  .replaceAll('else if (do !== undefined)', 'else if (doDaty !== undefined)')
  .replaceAll('(od: string, do: string', '(od: string, doDaty: string')
  .replaceAll(
    'if (do === undefined || do === null)',
    'if (doDaty === undefined || doDaty === null)',
  )
  .replaceAll('encodeURIComponent("" + do)', 'encodeURIComponent("" + doDaty)');

// Endpointy multipart (załączniki) używają typu FileParameter, którego szablon klienta nie emituje — dopisujemy go.
if (kod.includes('FileParameter') && !kod.includes('export interface FileParameter')) {
  kod += '\nexport interface FileParameter {\n    data: any;\n    fileName: string;\n}\n';
}

writeFileSync(plik, kod);
