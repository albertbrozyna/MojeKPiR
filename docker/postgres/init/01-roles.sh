#!/bin/sh
# Role bazy MojeKPiR (uruchamiane raz, przy inicjalizacji pustego wolumenu).
# - mojekpir_owner: właściciel bazy i schematu (migracje, od 01c),
# - mojekpir_app:   rola aplikacji, bez SUPERUSER/BYPASSRLS — podlega RLS (ADR-009).
# Hasła wyłącznie ze zmiennych środowiskowych (.env), nigdy w repozytorium.
set -eu

: "${POSTGRES_USER:?}"
: "${POSTGRES_DB:?}"
: "${MOJEKPIR_DB_OWNER_PASSWORD:?ustaw MOJEKPIR_DB_OWNER_PASSWORD w .env}"
: "${MOJEKPIR_DB_APP_PASSWORD:?ustaw MOJEKPIR_DB_APP_PASSWORD w .env}"

psql -v ON_ERROR_STOP=1 --no-psqlrc \
  --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v db="$POSTGRES_DB" \
  -v owner_pw="$MOJEKPIR_DB_OWNER_PASSWORD" \
  -v app_pw="$MOJEKPIR_DB_APP_PASSWORD" <<'EOSQL'
CREATE ROLE mojekpir_owner LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION PASSWORD :'owner_pw';
CREATE ROLE mojekpir_app   LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION NOINHERIT PASSWORD :'app_pw';

ALTER DATABASE :"db" OWNER TO mojekpir_owner;
REVOKE ALL ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT, TEMPORARY ON DATABASE :"db" TO mojekpir_app;

ALTER SCHEMA public OWNER TO mojekpir_owner;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO mojekpir_app;
EOSQL
