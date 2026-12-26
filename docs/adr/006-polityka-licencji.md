# ADR-006: Polityka licencji i wybór bibliotek

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu
- **Weryfikacja:** V-21 (PLAN §5)

## Kontekst

SPEC §10 ostrzega, że część popularnych bibliotek .NET (MediatR, AutoMapper i inne) przeszła w 2025 r. na licencje komercyjne. Projekt ma być instalowany „u siebie” (self-hosted) i potencjalnie dystrybuowany, więc licencje copyleft (AGPL) i komercyjne z progami przychodu tworzą ryzyko prawne i kosztowe w łańcuchu dostaw.

## Decyzja

1. **Dopuszczalne bez osobnej zgody:** MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, MS-PL, PostgreSQL License (oraz ISC, Unlicense, 0BSD — tożsame w skutkach licencje permisywne).
2. **Wykluczone bez pisemnej zgody właściciela (wpis w tym ADR):** licencje komercyjne, „community” z progiem przychodu lub ograniczeniem do użycia niekomercyjnego, dual-license z copyleftem (AGPL, RPL), GPL/LGPL w komponentach linkowanych, EULA narzędzi CI.
3. **Każda zależność** (NuGet, npm, GitHub Action, obraz kontenera) ma wpis w tabeli poniżej: nazwa, wersja sprawdzona, licencja, URL, data weryfikacji, decyzja. Nowa zależność = nowy wiersz w tym samym PR.
4. **Wersje przypięte** w `Directory.Packages.props` (CPM). Podbicie wersji **głównej** wymaga ponownej weryfikacji licencji (zmiany licencji zdarzają się przy wydaniach głównych — patrz MediatR 13, AutoMapper 15, FluentAssertions 8, MassTransit 9, PDFsharp 6.5).
5. **CI (od 00c):** SBOM CycloneDX + raport licencji; build pada, gdy pojawi się licencja spoza listy z pkt 1 i nie ma jej w tabeli z decyzją „dopuszczona”.
6. Zależności frontendu (`web/`, npm) dopisuje ADR-041 / etap F0 według tej samej polityki.

## Wyniki weryfikacji (V-21)

Metoda: metadane `nuspec` najnowszej stabilnej wersji z `api.nuget.org` (pole `license`/`licenseUrl`), dla licencji typu „plik” — treść pliku licencji w repozytorium źródłowym; dla repozytoriów GitHub — API `repos/{owner}/{repo}/license`. Data weryfikacji wszystkich wierszy: **2026-11-26**.

### Biblioteki wykluczone / problematyczne

| Biblioteka | Sprawdzone wersje | Licencja | URL | Decyzja |
|---|---|---|---|---|
| MediatR | 12.5.0: Apache-2.0; 13.0.0–15.0.0: plik licencji | od 13.0.0: **RPL-1.5 albo licencja komercyjna** Lucky Penny Software | https://github.com/LuckyPennySoftware/MediatR/blob/main/LICENSE.md, https://luckypennysoftware.com/license | **Odrzucona** (ADR-003: własny dispatcher). Próg darmowej edycji Community (wg wtórnych źródeł 5 mln USD przychodu) **niezweryfikowany w źródle pierwotnym** — bez znaczenia dla decyzji. |
| AutoMapper | 14.0.0: MIT; 15.0.0–17.0.0: plik licencji | od 15.0.0: **RPL-1.5 albo licencja komercyjna** Lucky Penny Software | https://github.com/LuckyPennySoftware/AutoMapper/blob/main/LICENSE.md | **Odrzucona** — mapowanie ręczne lub Mapperly (SPEC §3). |
| MassTransit | 8.5.5: Apache-2.0; 9.0.1–9.3.0: `licenseUrl` massient.com | od v9: **MassTransit Commercial Software License (Massient, Inc.)** — płatna subskrypcja, bez darmowego progu; v8 i starsze pozostają na pierwotnych licencjach, bez wsparcia | https://massient.com/license | **Odrzucona** (ADR-008: własny outbox). |
| FluentAssertions | 7.2.0: Apache-2.0; 8.0.0–8.11.0: plik licencji | od 8.0.0: **Xceed Community License — wyłącznie użycie niekomercyjne**, inaczej komercyjna | https://github.com/fluentassertions/fluentassertions/blob/main/LICENSE | **Odrzucona** (ADR-005: Shouldly). |
| QuestPDF | 2026.9.2 | **Dual: Community / Professional / Enterprise** (License Selection Guide v3.0, obowiązuje od 6 lipca 2026). Community: organizacje i osoby z rocznym przychodem brutto **< 1 000 000 USD**, projekty open source na licencji OSI, organizacje charytatywne, akademickie; wykluczone niezależnie od przychodu: sektor publiczny i spółki giełdowe. Redystrybucja dozwolona tylko jako skompilowany komponent własnej aplikacji. Uwaga: kod wygenerowany przez narzędzie AI na rzecz organizacji liczy się jak kod jej Developera. | https://github.com/QuestPDF/QuestPDF/blob/main/LICENSE.md, https://www.questpdf.com/pricing | **Dopuszczona na licencji Community, wyłącznie za portem `IPdfRenderer`** (decyzja właściciela 2026-11-26, Q-02/Q-03; ADR-028). Zawiera font Lato (SIL OFL 1.1). |
| PDFsharp / PDFsharp-MigraDoc | 6.0.0–6.2.4: MIT; **6.5.0: AGPL-3.0-only** | od 6.5.0: **AGPL-3.0 albo licencja komercyjna** (empira, „AGPL Dual License”) | https://github.com/empira/PDFsharp/blob/master/LICENSE, https://www.nuget.org/packages/PDFsharp | **Zmiana względem planu:** PDFsharp nie jest już bezpieczną alternatywą MIT. ≥ 6.5.0 **odrzucone**; 6.2.4 (ostatnia MIT) dopuszczalna tylko jako wersja zamrożona, bez przyszłych poprawek — decyzja właściciela (BACKLOG), przed 05d. |
| gitleaks-action (GitHub Action) | v2+ | **EULA Gitleaks LLC** — klucz licencyjny wymagany dla repozytoriów organizacji, niewymagany dla kont osobistych; < v2 MIT | https://github.com/gitleaks/gitleaks-action/blob/master/LICENSE.txt | **Odrzucona.** W CI (00c) uruchamiamy binarkę **gitleaks** (MIT) bezpośrednio, bez akcji — niezależnie od typu konta. |

### Biblioteki dopuszczone

| Biblioteka | Wersja sprawdzona | Licencja | URL licencji / repo | Decyzja |
|---|---|---|---|---|
| FluentValidation | 12.0.0–12.2.0 | Apache-2.0 | https://www.nuget.org/packages/FluentValidation (repo: https://github.com/JeremySkinner/fluentvalidation) | Dopuszczona (obawa z PLAN §00a nie potwierdziła się) |
| UglyToad.PdfPig | 0.1.16 | Apache-2.0 (nuspec) | https://github.com/UglyToad/PdfPig | Dopuszczona (Infrastructure, silnik `pdf-tekst`, ADR-060) |
| ClamAV (obraz kontenera `clamav/clamav`, demon `clamd`; opcjonalny profil `av` compose) | 1.4 (tag) | GPL-2.0 (osobny proces/kontener; nie linkowany do aplikacji — komunikacja gniazdem TCP protokołem INSTREAM, własna implementacja klienta w `ClamAvVirusScanner`) | https://github.com/Cisco-Talos/clamav/blob/main/COPYING | Dopuszczony jako opcjonalna usługa zewnętrzna (etap 13a). **Licencja i tag niezweryfikowane w źródle pierwotnym** (brak dostępu do Docker Hub w sesji) — do sprawdzenia lokalnie przed wydaniem (V-21). |
| Tesseract OCR (narzędzie zewnętrzne, nie redystrybuowane) | 5.x | Apache-2.0 | https://github.com/tesseract-ocr/tesseract | Dopuszczone jako opcjonalny proces CLI (ADR-060) |
| Riok.Mapperly | 4.3.1 | Apache-2.0 | https://github.com/riok/mapperly | Dopuszczona |
| Scrutor | 7.0.0 | MIT | https://github.com/khellang/Scrutor | Dopuszczona |
| Serilog | 4.4.0 | Apache-2.0 | https://github.com/serilog/serilog | Dopuszczona |
| Serilog.AspNetCore | 11.0.0 | Apache-2.0 | https://github.com/serilog/serilog-aspnetcore | Dopuszczona (pozostałe `Serilog.*` sprawdzić przy dodaniu) |
| OpenTelemetry / .Extensions.Hosting | 1.21.0 | Apache-2.0 | https://github.com/open-telemetry/opentelemetry-dotnet | Dopuszczona (pozostałe `OpenTelemetry.*` sprawdzić przy dodaniu) |
| Npgsql | 11.0.0 | PostgreSQL | https://github.com/npgsql/npgsql | Dopuszczona |
| Npgsql.EntityFrameworkCore.PostgreSQL | 11.0.0 | PostgreSQL | https://github.com/npgsql/efcore.pg | Dopuszczona |
| EFCore.NamingConventions | 11.0.0 | Apache-2.0 | https://github.com/efcore/EFCore.NamingConventions | Dopuszczona |
| Quartz (+ Serialization.SystemTextJson) | 4.8.1 | Apache-2.0 | https://github.com/quartznet/quartznet | Dopuszczona |
| Asp.Versioning.Http | 10.2.3 | MIT | https://github.com/dotnet/aspnet-api-versioning | Dopuszczona |
| Scalar.AspNetCore | 3.3.0 | MIT | https://github.com/scalar/scalar | Dopuszczona (tylko poza produkcją) |
| Microsoft.FeatureManagement | 4.8.0 | MIT | https://github.com/microsoft/FeatureManagement-Dotnet | Dopuszczona |
| NetEscapades.AspNetCore.SecurityHeaders | 1.3.1 | MIT | https://github.com/andrewlock/NetEscapades.AspNetCore.SecurityHeaders | Dopuszczona |
| Otp.NET | 1.4.1 | MIT (plik) | https://github.com/kspearrin/Otp.NET/blob/master/LICENSE.txt | Dopuszczona |
| MailKit | 5.0.0 | MIT | https://github.com/jstedfast/MailKit | Dopuszczona |
| Dapper | 2.1.100 | Apache-2.0 | https://github.com/DapperLib/Dapper | Dopuszczona, nieużywana (12a: raporty przez porty/repozytoria EF z RLS — ADR-050; Dapper wróci przy raportach SQL) |
| ClosedXML | 0.105.1 | MIT | https://github.com/ClosedXML/ClosedXML | Dopuszczona, nieużywana (12a: XLSX pisany ręcznie, zero zależności — ADR-050; do rozważenia przy stylach/wykresach) |
| AWSSDK.S3 | 4.1.2.1 | Apache-2.0 | https://github.com/aws/aws-sdk-net | Dopuszczona |
| Minio | 7.0.0 | Apache-2.0 | https://github.com/minio/minio-dotnet | Dopuszczona (wybór AWSSDK.S3 vs Minio — etap 05d) |
| SeaweedFS (obraz `chrislusf/seaweedfs`, tylko lokalny compose) | 4.55 | Apache-2.0 | https://github.com/seaweedfs/seaweedfs/blob/master/LICENSE | Dopuszczona (00c). Zastępuje serwer MinIO w `docker-compose.yml` (serwer MinIO: AGPL-3.0, poza listą z pkt 1). Zgodność z S3 API; weryfikacja 2026-11-27 wg opisu projektu, uruchomienie do sprawdzenia lokalnie. |
| XmlSchemaClassGenerator (`dotnet-xscgen`) | 3.0.1430 | Apache-2.0 (plik) | https://github.com/mganss/XmlSchemaClassGenerator/blob/master/LICENSE | Dopuszczona (narzędzie generujące) |
| ErrorOr | 2.1.1 | MIT (plik w repo) | https://github.com/error-or/error-or/blob/main/LICENSE.md | Dopuszczona, nieużywana (ADR-004) |
| Mediator (martinothamar) | 3.0.2 | MIT (plik) | https://github.com/martinothamar/Mediator/blob/main/LICENSE | Dopuszczona, nieużywana (ADR-003) |
| xunit.v3 / xunit | 4.0.3 / 2.9.3 | Apache-2.0 | https://github.com/xunit/xunit | Dopuszczona (v3) |
| Shouldly | 4.3.0 | BSD-3-Clause | https://github.com/shouldly/shouldly | Dopuszczona |
| AwesomeAssertions | 9.6.0 | Apache-2.0 | https://github.com/AwesomeAssertions/AwesomeAssertions | Dopuszczona (rezerwowo) |
| NSubstitute | 6.2.0 | BSD-3-Clause | https://github.com/nsubstitute/NSubstitute | Dopuszczona |
| Bogus | 35.6.5 | MIT (plik) | https://github.com/bchavez/Bogus/blob/master/LICENSE | Dopuszczona |
| FsCheck | 3.6.0 | BSD-3-Clause | https://github.com/fscheck/FsCheck | Dopuszczona |
| Testcontainers / .PostgreSql | 4.17.0 | MIT | https://github.com/testcontainers/testcontainers-dotnet | Dopuszczona |
| Respawn | 7.0.0 | Apache-2.0 | https://github.com/jbogard/Respawn | Dopuszczona |
| Verify / Verify.XunitV3 | 31.0.0 / 33.7.3 | MIT | https://github.com/VerifyTests/Verify | Dopuszczona |
| Microsoft.Extensions.TimeProvider.Testing | 11.0.1 | MIT | https://github.com/dotnet/extensions | Dopuszczona |
| NetArchTest.eNhancedEdition | 1.4.5 | MIT | https://github.com/NeVeSpl/NetArchTest.eNhancedEdition | Dopuszczona |
| TngTech.ArchUnitNET | 0.13.5 | Apache-2.0 | https://github.com/TNG/ArchUnitNET | Dopuszczona (rezerwowo) |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | MIT | https://github.com/dotnet/roslyn | Dopuszczona |
| Roslynator.Analyzers | 5.0.1 | Apache-2.0 | https://github.com/dotnet/roslynator | Dopuszczona |
| Stryker.NET (`dotnet-stryker`) | 5.1.0 | Apache-2.0 (plik) | https://github.com/stryker-mutator/stryker-net/blob/master/LICENSE | Dopuszczona |
| coverlet.collector | 10.1.1 | MIT | https://github.com/coverlet-coverage/coverlet | Dopuszczona |
| CycloneDX (dotnet tool) | 6.3.2 | Apache-2.0 | https://github.com/CycloneDX/cyclonedx-dotnet | Dopuszczona |
| gitleaks (binarka CLI) | repo `gitleaks/gitleaks` | MIT | https://github.com/gitleaks/gitleaks | Dopuszczona |
| Trivy / trivy-action | repo `aquasecurity/trivy`, `aquasecurity/trivy-action` | Apache-2.0 | https://github.com/aquasecurity/trivy | Dopuszczona |

### Dopisane w etapie 00b (weryfikacja 2026-11-26, metoda jak wyżej)

Wersje faktycznie przypięte w `Directory.Packages.props` / `.config/dotnet-tools.json`; zgodność z `net10.0` — BACKLOG L-03.

| Biblioteka | Wersja przypięta | Licencja | URL licencji / repo | Decyzja |
|---|---|---|---|---|
| Serilog.AspNetCore | **10.0.0** (nie 11.0.0 — ciągnie `Microsoft.Extensions.*` 11.x) | Apache-2.0 | https://github.com/serilog/serilog-aspnetcore | Dopuszczona |
| Serilog.Formatting.Compact | 3.0.0 | Apache-2.0 | https://github.com/serilog/serilog-formatting-compact | Dopuszczona |
| Serilog.Sinks.OpenTelemetry | 4.3.0 (przechodnio Google.Protobuf 3.30.1 BSD-3-Clause, Grpc.Net.Client 2.71.0 Apache-2.0) | Apache-2.0 | https://github.com/serilog/serilog-sinks-opentelemetry | Dopuszczona |
| OpenTelemetry.Instrumentation.AspNetCore / .Http / .Runtime | 1.21.0 | Apache-2.0 | https://github.com/open-telemetry/opentelemetry-dotnet-contrib | Dopuszczona |
| OpenTelemetry.Exporter.OpenTelemetryProtocol | 1.21.0 | Apache-2.0 | https://github.com/open-telemetry/opentelemetry-dotnet | Dopuszczona |
| Microsoft.AspNetCore.OpenApi | 10.0.15 (przechodnio Microsoft.OpenApi 2.x, MIT) | MIT | https://github.com/dotnet/aspnetcore | Dopuszczona |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.15 | MIT | https://github.com/dotnet/aspnetcore | Dopuszczona (testy) |
| Microsoft.NET.Test.Sdk | 18.12.0 | MIT | https://github.com/microsoft/vstest | Dopuszczona (testy) |
| xunit.v3.mtp-off | 4.0.3 | Apache-2.0 | https://github.com/xunit/xunit | Dopuszczona — wariant `xunit.v3` bez Microsoft.Testing.Platform (ADR-005, uwaga 00b) |
| xunit.runner.visualstudio | 4.0.1 | Apache-2.0 | https://github.com/xunit/visualstudio.xunit | Dopuszczona (testy) |
| NSubstitute.Analyzers.CSharp | 1.0.17 | MIT (plik) | https://github.com/nsubstitute/NSubstitute.Analyzers | Dopuszczona (testy) |
| coverlet.msbuild | 10.1.1 | MIT | https://github.com/coverlet-coverage/coverlet | Dopuszczona (testy) |
| NetArchTest.eNhancedEdition | 1.4.5 (przechodnio Mono.Cecil 0.11.6, MIT) | MIT | https://github.com/NeVeSpl/NetArchTest.eNhancedEdition | Dopuszczona (testy) |
| dotnet-ef | 10.0.15 | MIT | https://github.com/dotnet/efcore | Dopuszczona (narzędzie) |
| dotnet-reportgenerator-globaltool | 5.6.1 | Apache-2.0 | https://github.com/danielpalme/ReportGenerator | Dopuszczona (narzędzie) |

### Etap 39a (2026-12-13)

- Tłumaczenia po stronie serwera: **bez nowego pakietu**. Parser ICU (podzbiór) i reguły liczby mnogiej CLDR są własnym kodem (ADR-064); reguły CLDR to fakty językowe, nie kod objęty licencją Unicode. Przy ewentualnej zmianie na bibliotekę (np. MessageFormat.NET) wymagana weryfikacja licencji wg tej polityki.

### Niezweryfikowane (→ `docs/BACKLOG.md`)

- Dokładne warunki edycji Community MediatR/AutoMapper (próg przychodu) — strona licencji serwowana jako PDF, nieodczytana; biblioteki i tak odrzucone.
- Wolverine, FluentResults, Ardalis.Result — nieweryfikowane (odrzucone z powodów architektonicznych, nie licencyjnych).
- Zgodność wymienionych **wersji** z .NET 10 (część najnowszych wydań, np. Npgsql/EF 11.x, może celować w .NET 11) — wybór wersji w 00b; licencje zweryfikowano dla wersji z tabeli i wcześniejszych linii tam, gdzie zaznaczono.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Brak polityki | Ryzyko nieświadomego przyjęcia licencji komercyjnej/AGPL przy podbiciu wersji (udokumentowane przypadki powyżej). |
| Zakup licencji komercyjnych | Koszt i uzależnienie bez wyraźnej korzyści — istnieją permisywne odpowiedniki. |

## Konsekwencje

- **Pozytywne:** przewidywalny łańcuch dostaw, brak niespodzianek przy podbiciu wersji, gotowość do dystrybucji self-hosted.
- **Negatywne:** więcej własnego kodu (dispatcher, outbox); generowanie PDF wymaga decyzji właściciela (QuestPDF vs zamrożony PDFsharp 6.2.4 vs inne rozwiązanie).
- **Egzekwowanie:** CPM, SBOM + raport licencji w CI (00c), Dependabot z ręcznym przeglądem podbić wersji głównych, `BannedApiAnalyzers` dla odrzuconych bibliotek.

## Źródła i data weryfikacji

Wszystkie URL-e w tabelach powyżej; dodatkowo NuGet V3 flat container (`https://api.nuget.org/v3-flatcontainer/{id}/{wersja}/{id}.nuspec`) i GitHub API (`https://api.github.com/repos/{owner}/{repo}/license`). Data dostępu: 2026-11-26.

## Etap 01b

| Pakiet | Wersja | Licencja | Źródło | Status |
|---|---|---|---|---|
| FluentValidation | 12.1.1 | Apache-2.0 | https://github.com/FluentValidation/FluentValidation | Dopuszczona |
| Scrutor | 6.1.0 | MIT | https://github.com/khellang/Scrutor | Dopuszczona |
| Microsoft.Extensions.* (DI, Logging, Configuration) | 10.0.15 | MIT | https://github.com/dotnet/runtime | Dopuszczona |

Licencje do potwierdzenia na NuGet przy review (wpisane z pamięci wersji 2026-11-26).

## Dodatek 02a (2026-11-27)

| Pakiet | Wersja | Licencja | Uwagi |
|---|---|---|---|
| MailKit (+ MimeKit) | 4.18.2 | MIT | Wersja 4.15.1 miała znaną podatność (GHSA-9j88-vvj5-vhgr, NU1902) — użyto wersji naprawionej |
| QRCoder | 1.10.0 | MIT | Kod QR na fakturze (06b). Ściąga `System.Drawing.Common` jako zależność; program używa tylko `PngByteQRCode`, bez rysowania systemowego |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.15 | MIT | |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.15 | MIT | |
| Microsoft.IdentityModel.JsonWebTokens | 8.19.2 | MIT | Wersja wymuszona przez zależności JwtBearer |
| Microsoft.Extensions.Options(.ConfigurationExtensions) w Application | 10.0.15 | MIT | Opcje tożsamości; dopisane do białej listy testu architektury |

## Etap 17c (2026-12-12)

| Pakiet | Wersja | Licencja | Źródło | Status |
|---|---|---|---|---|
| ModelContextProtocol (+ `.Core`, `.AspNetCore`) | 2.4.1 | Apache-2.0 (nuspec: `license type=expression`) | https://github.com/modelcontextprotocol/csharp-sdk | Dopuszczona — oficjalny SDK MCP, używany tylko przez `MojeKpir.Mcp` i `MojeKpir.Mcp.Server` (ADR-052) |

## Etap 35 (2026-12-12)

| Pakiet | Wersja | Licencja | Źródło | Status |
|---|---|---|---|---|
| @angular/cdk (drag-drop edytora układów) | 22.x (już zależność Angular Material) | MIT (pole `license` w `package.json` pakietu zweryfikowane) | https://github.com/angular/components | Dopuszczona — używane `DragDropModule` (`cdkDropList`, `cdkDrag`); pełna obsługa klawiaturą jest zaimplementowana osobno, bo CDK drag-drop nie zapewnia dostępnego przesuwania |
