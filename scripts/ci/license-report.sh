#!/usr/bin/env bash
# Raport licencji z SBOM CycloneDX (JSON) — ADR-006 pkt 5.
# Użycie: license-report.sh <sbom.json> [--enforce]
#   --enforce: błąd, gdy pojawi się licencja z listy wykluczonych (copyleft/komercyjne/źródłowo-dostępne).
# Licencje niezidentyfikowane (brak SPDX) są wypisywane jako ostrzeżenie do ręcznej weryfikacji z tabelą ADR-006.
set -euo pipefail

sbom="${1:?ścieżka do SBOM CycloneDX JSON}"
enforce="${2:-}"
denied='(^|[^A-Za-z])(AGPL|GPL|LGPL|RPL|SSPL|BUSL|Elastic|Commons-Clause|CC-BY-NC|Commercial)'

rows="$(jq -r '
  .components[]?
  | [ .name,
      (.version // "-"),
      ( [ .licenses[]? | (.license.id // .license.name // .expression // empty) ] | if length == 0 then "UNKNOWN" else join(" / ") end )
    ]
  | @tsv' "$sbom" | sort -u)"

{
  echo "### Licencje: $(basename "$sbom")"
  echo
  echo "| Licencja | Liczba komponentów |"
  echo "|---|---|"
  cut -f3 <<<"$rows" | sort | uniq -c | sort -rn | awk '{c=$1; $1=""; sub(/^ /,""); printf "| %s | %d |\n", $0, c}'
  echo
} > license-report.md

unknown="$(awk -F'\t' '$3=="UNKNOWN"{print $1"@"$2}' <<<"$rows")"
if [[ -n "$unknown" ]]; then
  echo "::warning::Komponenty bez licencji SPDX w SBOM (zweryfikuj z ADR-006): $(tr '\n' ' ' <<<"$unknown")"
fi

bad="$(awk -F'\t' -v re="$denied" '$3 ~ re {print $1"@"$2" ("$3")"}' <<<"$rows")"
cat license-report.md
if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then cat license-report.md >> "$GITHUB_STEP_SUMMARY"; fi

if [[ -n "$bad" ]]; then
  echo "Licencje z listy wykluczonych (ADR-006):"
  echo "$bad"
  if [[ "$enforce" == "--enforce" ]]; then
    echo "::error::Zależność z licencją wykluczoną przez ADR-006 — wymagana decyzja właściciela."
    exit 1
  fi
fi
