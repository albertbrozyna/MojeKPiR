#!/usr/bin/env bash
# Tworzy lokalny plik .env z losowymi sekretami na podstawie .env.example (bez nadpisywania istniejącego).
# Użycie: scripts/bootstrap.sh [--force] [--up]
#   --force  nadpisz istniejący .env (stare hasła przestaną pasować do istniejących wolumenów: `docker compose down -v`)
#   --up     po wygenerowaniu uruchom `docker compose up -d --build`
# Plik .env jest ignorowany przez git (nigdy go nie commituj) i dostaje uprawnienia 600.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

force=0
up=0
for arg in "$@"; do
  case "$arg" in
    --force) force=1 ;;
    --up) up=1 ;;
    -h|--help) sed -n '2,6p' "$0"; exit 0 ;;
    *) echo "Nieznany argument: $arg" >&2; exit 2 ;;
  esac
done

[ -f .env.example ] || { echo "Brak .env.example (uruchom z korzenia repozytorium)." >&2; exit 1; }
if [ -e .env ] && [ "$force" -ne 1 ]; then
  echo ".env już istnieje — nic nie zmieniam (użyj --force, aby nadpisać)." >&2
  exit 0
fi

# Losowe bajty z systemowego CSPRNG; bez zależności od openssl.
losowy_hex() { head -c "$1" /dev/urandom | od -An -vtx1 | tr -d ' \n'; }
losowy_base64() { head -c "$1" /dev/urandom | base64 | tr -d '\n'; }

declare -A wartosci=(
  [POSTGRES_PASSWORD]="$(losowy_hex 24)"
  [MOJEKPIR_DB_OWNER_PASSWORD]="$(losowy_hex 24)"
  [MOJEKPIR_DB_APP_PASSWORD]="$(losowy_hex 24)"
  [MOJEKPIR_CURSOR_KEY]="$(losowy_base64 32)"
  [S3_ADMIN_ACCESS_KEY]="adm$(losowy_hex 8)"
  [S3_ADMIN_SECRET_KEY]="$(losowy_hex 24)"
  [S3_APP_ACCESS_KEY]="app$(losowy_hex 8)"
  [S3_APP_SECRET_KEY]="$(losowy_hex 24)"
)

umask 077
tmp="$(mktemp .env.XXXXXX)"
trap 'rm -f "$tmp"' EXIT
while IFS= read -r linia || [ -n "$linia" ]; do
  klucz="${linia%%=*}"
  if [[ "$linia" == *=* && -n "${wartosci[$klucz]+x}" ]]; then
    printf '%s=%s\n' "$klucz" "${wartosci[$klucz]}"
  else
    printf '%s\n' "$linia"
  fi
done < .env.example > "$tmp"
mv "$tmp" .env
trap - EXIT
chmod 600 .env

echo "Utworzono .env z losowymi sekretami (nie commituj go)."
echo "Opcjonalnie ustaw w .env: MOJEKPIR_BOOTSTRAP_ADMIN_EMAIL, AKCJE_WEBHOOK_HOST, PLUGINS_ALLOWED."

if [ "$up" -eq 1 ]; then
  docker compose up -d --build
  echo "Aplikacja: http://127.0.0.1:${API_PORT:-8080}  |  poczta (Mailpit): http://127.0.0.1:${MAILPIT_UI_PORT:-8025}"
fi
