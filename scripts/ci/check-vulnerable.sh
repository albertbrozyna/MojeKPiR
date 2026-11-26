#!/usr/bin/env bash
# Kończy się błędem, gdy którykolwiek pakiet NuGet (także przechodni) ma znaną podatność.
# Format JSON — niezależny od języka interfejsu dotnet CLI.
set -euo pipefail

solution="${1:-MojeKpir.slnx}"
report="$(dotnet list "$solution" package --vulnerable --include-transitive --format json)"

if grep -q '"vulnerabilities"' <<<"$report"; then
  echo "$report"
  echo "::error::Wykryto podatne pakiety NuGet (szczegóły powyżej)."
  exit 1
fi
echo "Brak znanych podatności w pakietach NuGet."
