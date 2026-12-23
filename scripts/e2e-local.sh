#!/usr/bin/env bash
# Stack E2E bez Dockera: lokalny PostgreSQL + API z zbudowanego rozwiązania + SPA z wwwroot (ten sam origin, ADR-042).
# Użycie: scripts/e2e-local.sh up    # baza, migracje, build API+SPA, seed-demo, start API na :8080
#         scripts/e2e-local.sh down  # zatrzymanie API (proces uruchomiony przez `up`)
# Zmienne: E2E_SMTP_PORT (1025), E2E_MAIL_PORT (8025), E2E_PG_HOST (localhost), E2E_PG_PORT (5432), E2E_PG_SUPER (postgres), E2E_PG_SUPER_PASSWORD (puste = trust/.pgpass),
#          E2E_DB (mojekpir_e2e), E2E_PORT (8080), E2E_DIR (/tmp/mojekpir-e2e), E2E_SKIP_BUILD=1 (pomiń build API i SPA).
# Hasła ról i konto demo są jednorazowe i losowe dla uruchomienia; zapisane w $E2E_DIR/env (chmod 600), poza repozytorium.
# Security__RequireMfaForPrivilegedRoles=false wyłącznie dla tego uruchomienia testowego.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
ROOT="$PWD"
PGH="${E2E_PG_HOST:-localhost}"; PGP="${E2E_PG_PORT:-5432}"; PGS="${E2E_PG_SUPER:-postgres}"; DB="${E2E_DB:-mojekpir_e2e}"
PORT="${E2E_PORT:-8080}"; DIR="${E2E_DIR:-/tmp/mojekpir-e2e}"
export PGPASSWORD="${E2E_PG_SUPER_PASSWORD:-}"
psql_su() { psql -h "$PGH" -p "$PGP" -U "$PGS" -v ON_ERROR_STOP=1 -q "$@"; }
losowy() { head -c "$1" /dev/urandom | od -An -vtx1 | tr -d ' \n'; }

case "${1:-}" in
  down)
    for f in api.pid sink.pid; do [ -f "$DIR/$f" ] && kill "$(cat "$DIR/$f")" 2>/dev/null || true; rm -f "$DIR/$f"; done
    exit 0 ;;
  up) ;;
  *) sed -n '2,8p' "$0"; exit 2 ;;
esac

mkdir -p "$DIR"; chmod 700 "$DIR"
OWNER_PW="$(losowy 16)"; APP_PW="$(losowy 16)"; DEMO_PW="Demo-$(losowy 8)-Aa1!"
psql_su -d postgres <<SQL
SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '$DB';
DROP DATABASE IF EXISTS $DB;
DO \$\$ BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='mojekpir_owner') THEN CREATE ROLE mojekpir_owner LOGIN NOSUPERUSER NOBYPASSRLS; END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='mojekpir_app') THEN CREATE ROLE mojekpir_app LOGIN NOSUPERUSER NOBYPASSRLS NOINHERIT; END IF;
END \$\$;
ALTER ROLE mojekpir_owner PASSWORD '$OWNER_PW';
ALTER ROLE mojekpir_app PASSWORD '$APP_PW';
CREATE DATABASE $DB OWNER mojekpir_owner;
REVOKE ALL ON DATABASE $DB FROM PUBLIC;
GRANT CONNECT, TEMPORARY ON DATABASE $DB TO mojekpir_app;
SQL
psql_su -d "$DB" -c "ALTER SCHEMA public OWNER TO mojekpir_owner; REVOKE ALL ON SCHEMA public FROM PUBLIC; GRANT USAGE ON SCHEMA public TO mojekpir_app;"

if [ -z "${E2E_SKIP_BUILD:-}" ]; then
  dotnet tool restore >/dev/null
  dotnet build src/MojeKpir.Api -c Release -v q --nologo
  (cd web && npm ci --no-audit --no-fund >/dev/null && npm run build >/dev/null)
fi
BIN="$ROOT/src/MojeKpir.Api/bin/Release/net10.0"
rm -rf "$BIN/wwwroot"; mkdir -p "$BIN/wwwroot"; cp -r web/dist/web/browser/. "$BIN/wwwroot/"
dotnet ef database update --project src/MojeKpir.Infrastructure --no-build --configuration Release \
  --connection "Host=$PGH;Port=$PGP;Database=$DB;Username=mojekpir_owner;Password=$OWNER_PW" >/dev/null
MOJEKPIR_MIGRATIONS_CONNECTION="Host=$PGH;Port=$PGP;Database=$DB;Username=mojekpir_owner;Password=$OWNER_PW" dotnet "$BIN/MojeKpir.Api.dll" seed-rules

cat > "$DIR/env" <<ENV
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS=http://127.0.0.1:$PORT
export ConnectionStrings__App="Host=$PGH;Port=$PGP;Database=$DB;Username=mojekpir_app;Password=$APP_PW"
export Pagination__CursorKey="$(head -c 32 /dev/urandom | base64)"
export Keys__Local__Path="$DIR/kek.bin"
export Zalaczniki__Katalog="$DIR/zalaczniki"
export Security__RequireMfaForPrivilegedRoles=false
export Security__TreatRequestsAsHttps=true
# Testy logują się wielokrotnie z jednego adresu — limity prób tylko na czas E2E.
export RateLimiting__AuthPermitPerMinute=1000
export RateLimiting__DefaultPermitPerMinute=10000
export RateLimiting__IdentityPermitPerMinute=1000
# Przypomnienia kalendarza co 10 s (domyślnie co 15 min) — test powiadomień nie czeka kwadransa.
export Kalendarz__PrzypomnieniaCron='0/10 * * * * ?'
# Webhooki (domyślnie wyłączone — deny by default): jeden dozwolony host testowy; żądania i tak nie są wysyłane w teście.
export Akcje__Webhook__DozwoloneHosty__0=hooks.example.com
export Identity__PublicBaseUrl=http://localhost:$PORT
export Email__Smtp__Host=127.0.0.1
export Email__Smtp__Port=${E2E_SMTP_PORT:-1025}
export Email__Smtp__UseTls=false
export E2E_MAIL_API=http://127.0.0.1:${E2E_MAIL_PORT:-8025}
export Serilog__MinimumLevel__Default=Warning
export Demo__OwnerPassword='$DEMO_PW'
export E2E_BASE_URL=http://localhost:$PORT
export E2E_USER=wlasciciel@demo.mojekpir.example
export E2E_PASSWORD='$DEMO_PW'
ENV
chmod 600 "$DIR/env"; rm -rf "$DIR/kek.bin" "$DIR/zalaczniki"
# shellcheck disable=SC1091
. "$DIR/env"
# Odbiornik poczty (podzbiór API Mailpit) — potwierdzenie rejestracji w e2e bez Dockera.
[ -f "$DIR/sink.pid" ] && kill "$(cat "$DIR/sink.pid")" 2>/dev/null || true
(setsid nohup node web/e2e/support/smtp-sink.mjs "${E2E_SMTP_PORT:-1025}" "${E2E_MAIL_PORT:-8025}" >"$DIR/sink.log" 2>&1 </dev/null & echo $! >"$DIR/sink.pid")
(cd "$BIN" && dotnet MojeKpir.Api.dll seed-demo >"$DIR/seed.log" 2>&1) || { tail -20 "$DIR/seed.log"; exit 1; }
(cd "$BIN"; setsid nohup dotnet MojeKpir.Api.dll >"$DIR/api.log" 2>&1 </dev/null & echo $! >"$DIR/api.pid")
for _ in $(seq 1 60); do curl -sf "http://127.0.0.1:$PORT/health/live" >/dev/null && { echo "API gotowe. Zmienne: . $DIR/env ; cd web && npm run e2e"; exit 0; }; sleep 1; done
tail -20 "$DIR/api.log"; exit 1
