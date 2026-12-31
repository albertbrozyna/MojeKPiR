# syntax=docker/dockerfile:1
# Obraz API MojeKPiR. Kontekst budowania: katalog główny repozytorium.
#   docker build -f src/MojeKpir.Api/Dockerfile -t mojekpir-api .
# --- web (Angular SPA, F0) ------------------------------------------------------
FROM node:22.23-bookworm-slim AS web-build
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# --- build -------------------------------------------------------------------
# SDK przypięte do wersji z global.json; runtime z ICU + tzdata (pl-PL, Europe/Warsaw).
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
WORKDIR /src

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    CI=true

# Najpierw tylko pliki wpływające na restore (cache warstw).
COPY global.json nuget.config Directory.Build.props Directory.Packages.props BannedSymbols.txt .editorconfig ./
COPY .config/dotnet-tools.json .config/
COPY src/MojeKpir.Domain/MojeKpir.Domain.csproj src/MojeKpir.Domain/packages.lock.json src/MojeKpir.Domain/
COPY src/MojeKpir.Application/MojeKpir.Application.csproj src/MojeKpir.Application/packages.lock.json src/MojeKpir.Application/
COPY src/MojeKpir.Infrastructure/MojeKpir.Infrastructure.csproj src/MojeKpir.Infrastructure/packages.lock.json src/MojeKpir.Infrastructure/
COPY src/MojeKpir.Api/MojeKpir.Api.csproj src/MojeKpir.Api/packages.lock.json src/MojeKpir.Api/
RUN dotnet restore src/MojeKpir.Api/MojeKpir.Api.csproj --locked-mode

COPY src/ src/
RUN dotnet publish src/MojeKpir.Api/MojeKpir.Api.csproj \
      -c Release --no-restore -o /app/publish \
      /p:UseAppHost=false /p:DebugType=none

# --- migrator ------------------------------------------------------------------
# Bundle samowystarczalny (dotnet-ef z manifestu narzędzi); API nigdy samo nie migruje bazy.
FROM build AS migrator-build
RUN dotnet tool restore
# CI=... (ustawione wyżej) włącza RestoreLockedMode w naszych projektach; wewnętrzny restore bundla dla
# RID linux-x64 nie ma własnego wpisu w lock-files (to tymczasowy, jednorazowy projekt), więc dla tego
# kroku wyłączamy locked-mode jawnie — nic z tego restore nie trafia do repo.
RUN CI= dotnet ef migrations bundle --project src/MojeKpir.Infrastructure \
      --configuration Release -r linux-x64 --self-contained --no-build -o /out/efbundle

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0.16-noble-chiseled AS migrator
WORKDIR /app
COPY --from=migrator-build --chown=root:root --chmod=0555 /out/efbundle ./efbundle
USER $APP_UID
ENTRYPOINT ["./efbundle"]

# --- runtime -----------------------------------------------------------------
# Chiseled: bez powłoki i menedżera pakietów; użytkownik non-root `app` (APP_UID=1654).
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble-chiseled-extra AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0 \
    TMPDIR=/tmp

COPY --from=build --chown=root:root --chmod=0555 /app/publish ./
# SPA z tego samego origin (ADR-042): index.html z placeholderem nonce CSP serwuje SpaHosting.
COPY --from=web-build --chown=root:root --chmod=0555 /web/dist/web/browser ./wwwroot

USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "MojeKpir.Api.dll"]
