#!/usr/bin/env bash
# Raport kompletności tłumaczeń (ADR-064, docs/TLUMACZENIA.md). Wymaga: bash, jq. Nic nie modyfikuje.
# Użycie: scripts/i18n-report.sh [katalog-z-katalogami]   (domyślnie: katalogi rdzenia)
#   Dla każdego języka: liczba kluczy, braki względem języka źródłowego (pl), wpisy oznaczone needsTranslation.
#   Dodatkowo: liczba kodów błędów z docs/i18n/niezmigrowane.txt (komunikaty jeszcze poza katalogiem).
# Kod wyjścia: 0 zawsze (to raport; twarde reguły pilnuje test TlumaczeniaCompletenessTests).
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
dir="${1:-src/MojeKpir.Application/Tlumaczenia/Katalogi}"
command -v jq >/dev/null || { echo "Brak jq (apt install jq / brew install jq)." >&2; exit 2; }

shopt -s nullglob
files=("$dir"/*.json)
((${#files[@]})) || { echo "Brak plików *.json w $dir" >&2; exit 2; }

languages=$(jq -r '.language' "${files[@]}" | sort -u)
source_lang=pl

keys_of() { jq -r --arg l "$1" 'select(.language == $l) | .messages | keys[]' "${files[@]}" | sort -u; }
needs_of() { jq -r --arg l "$1" 'select(.language == $l) | (.needsTranslation // [])[]' "${files[@]}" | sort -u; }

keys_of "$source_lang" > /tmp/i18n-source-keys.$$
trap 'rm -f /tmp/i18n-source-keys.$$ /tmp/i18n-lang-keys.$$' EXIT
total=$(wc -l < /tmp/i18n-source-keys.$$)

printf '%-8s %8s %8s %12s\n' "język" "kluczy" "brak" "do-tłum."
for lang in $languages; do
  keys_of "$lang" > /tmp/i18n-lang-keys.$$
  have=$(wc -l < /tmp/i18n-lang-keys.$$)
  missing=$(comm -23 /tmp/i18n-source-keys.$$ /tmp/i18n-lang-keys.$$ | wc -l)
  needs=$(needs_of "$lang" | wc -l)
  printf '%-8s %8s %8s %12s\n' "$lang" "$have" "$missing" "$needs"
  if [[ "$lang" != "$source_lang" && "$missing" -gt 0 && "${I18N_LIST:-0}" == "1" ]]; then
    comm -23 /tmp/i18n-source-keys.$$ /tmp/i18n-lang-keys.$$ | sed 's/^/    brak: /'
  fi
done

echo
echo "Kluczy w języku źródłowym ($source_lang): $total (I18N_LIST=1 wypisuje brakujące klucze)"
baseline=docs/i18n/niezmigrowane.txt
if [[ -f "$baseline" ]]; then
  pending=$(grep -vc -e '^#' -e '^[[:space:]]*$' "$baseline" || true)
  echo "Kody błędów jeszcze poza katalogiem (docs/i18n/niezmigrowane.txt): $pending"
fi
