#!/usr/bin/env bash
# Kończy się błędem, gdy w kodzie produkcyjnym (src/) są znaczniki TODO/FIXME/HACK.
# Odłożone prace zapisujemy w docs/BACKLOG.md, nie w komentarzach.
set -euo pipefail

if matches="$(grep -rnE '\b(TODO|FIXME|HACK)\b' src --include='*.cs' --include='*.json' --include='*.props' --include='*.csproj')"; then
  echo "$matches"
  echo "::error::Znaczniki TODO/FIXME/HACK w src/ — przenieś do docs/BACKLOG.md."
  exit 1
fi
echo "Brak znaczników TODO/FIXME/HACK w src/."
