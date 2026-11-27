#!/usr/bin/env bash
# Generuje slice (komenda/zapytanie + endpoint + testy) albo moduł z szablonów dotnet new.
# Użycie:
#   scripts/new-slice.sh slice  <Akcja> --Module <Modul> --Permission <zasob.akcja> --Route "<trasa>" [--Kind command|query] [--HttpMethod POST] [--Resource <nazwa>] [--Idempotent true] [--Isolation false]
#   scripts/new-slice.sh module <NazwaModulu> --Resource <zasob>
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
kind="${1:-}"
name="${2:-}"
if [[ -z "$kind" || -z "$name" ]]; then
  sed -n '2,6p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
  exit 1
fi
shift 2

case "$kind" in
  slice)  template="mojekpir-slice";  dir="$root/tools/templates/mojekpir-slice" ;;
  module) template="mojekpir-module"; dir="$root/tools/templates/mojekpir-module" ;;
  *) echo "Nieznany rodzaj: $kind (slice|module)" >&2; exit 1 ;;
esac

dotnet new install "$dir" --force >/dev/null
dotnet new "$template" -n "$name" -o "$root" "$@"
echo "Wygenerowano $kind '$name'. Uzupełnij handler/testy, potem: dotnet build -v q --nologo && dotnet test --nologo"
