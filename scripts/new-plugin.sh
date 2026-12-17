#!/usr/bin/env bash
# Generuje nowy dodatek (plugin DLL z ekranami UI z metadanych, CRUD na magazynie dodatków, tłumaczeniami) z szablonu dotnet new
# `mojekpir-plugin` (źródło: samples/MojeKpir.Plugin.Notatki). Opis: docs/EXTENDING.md, „Dodatek z UI w 5 krokach”; decyzje: ADR-069.
# Użycie:
#   scripts/new-plugin.sh <Nazwa> [--Vendor <prefiks-id>] [--out <katalog>]
#   np. scripts/new-plugin.sh Samochody --Vendor acme   → samples/MojeKpir.Plugin.Samochody, id dodatku "acme.samochody"
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
name="${1:-}"
if [[ -z "$name" || "$name" == -* ]]; then
  sed -n '2,6p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
  exit 1
fi
shift
if [[ ! "$name" =~ ^[A-Z][A-Za-z0-9]{0,40}$ ]]; then
  echo "Nazwa dodatku: PascalCase, litery i cyfry (np. Samochody)." >&2
  exit 1
fi

out="$root/samples/MojeKpir.Plugin.$name"
args=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --out) out="$2"; shift 2 ;;
    --Vendor)
      if [[ ! "$2" =~ ^[a-z0-9][a-z0-9-]{0,30}$ ]]; then echo "Vendor: małe litery, cyfry i - (np. acme)." >&2; exit 1; fi
      args+=(--Vendor "$2"); shift 2 ;;
    *) echo "Nieznana opcja: $1" >&2; exit 1 ;;
  esac
done

if [[ -e "$out" ]]; then
  echo "Katalog $out już istnieje." >&2
  exit 1
fi

dotnet new install "$root/samples/MojeKpir.Plugin.Notatki" --force >/dev/null
dotnet new mojekpir-plugin -n "$name" -o "$out" "${args[@]}"
cat <<MSG
Wygenerowano dodatek '$name' w $out.
Dalej:
  1. dotnet build "$out" -c Release -v q --nologo
  2. skopiuj bin/Release/net10.0/ do plugins/<katalog>/ (z plugin.json)
  3. dopisz id z plugin.json do Plugins:Allowed (appsettings lub zmienna Plugins__Allowed__N) i zrestartuj API
  4. ekran pojawi się w menu (grupa „Dodatki”) użytkownikom z uprawnieniem odczytu dodatku
Poza repozytorium MojeKPiR buduj z -p:MojeKpirRoot=<ścieżka do repozytorium>.
MSG
