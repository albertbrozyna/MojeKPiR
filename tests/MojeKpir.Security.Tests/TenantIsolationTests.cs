using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal static class Routes
{
    public const string Prefix = "api/v{version:apiVersion}/";
}

internal sealed class RoleIsolation : ITenantIsolationScenario
{
    public string Name => "role";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}role/{{id:guid}}",
        $"{Routes.Prefix}role/{{id:guid}}/uprawnienia",
        $"{Routes.Prefix}role/{{id:guid}}/uprawnienia/{{kod}}",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/role"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/role", new { nazwa = "Izolowana " + Guid.CreateVersion7(), uprawnienia = new List<string> { "role.odczyt" } }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/role/{id}"),
        new(HttpMethod.Put, $"/api/v1/role/{id}", new { nazwa = "x" }),
        new(HttpMethod.Delete, $"/api/v1/role/{id}"),
        new(HttpMethod.Put, $"/api/v1/role/{id}/uprawnienia", new { uprawnienia = new List<string>() }),
        new(HttpMethod.Post, $"/api/v1/role/{id}/uprawnienia/role.odczyt"),
        new(HttpMethod.Delete, $"/api/v1/role/{id}/uprawnienia/role.odczyt"),
    ];
}

internal sealed class MemberIsolation : ITenantIsolationScenario
{
    public string Name => "czlonkowie";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}czlonkowie/{{userId:guid}}",
        $"{Routes.Prefix}czlonkowie/{{userId:guid}}/role",
        $"{Routes.Prefix}czlonkowie/{{userId:guid}}/zawies",
        $"{Routes.Prefix}czlonkowie/{{userId:guid}}/przywroc",
        $"{Routes.Prefix}czlonkowie/{{userId:guid}}/role/{{rolaId:guid}}",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/czlonkowie"];

    public Task<Guid> SeedAsync(IsolationContext context) => Task.FromResult(context.OwnerBUserId);

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Patch, $"/api/v1/czlonkowie/{id}/role", new { roleIds = new List<Guid> { Guid.CreateVersion7() } }),
        new(HttpMethod.Post, $"/api/v1/czlonkowie/{id}/zawies"),
        new(HttpMethod.Post, $"/api/v1/czlonkowie/{id}/przywroc"),
        new(HttpMethod.Delete, $"/api/v1/czlonkowie/{id}"),
        new(HttpMethod.Post, $"/api/v1/czlonkowie/{id}/role/{Guid.CreateVersion7()}"),
        new(HttpMethod.Delete, $"/api/v1/czlonkowie/{id}/role/{Guid.CreateVersion7()}"),
    ];
}

internal sealed class InvitationIsolation : ITenantIsolationScenario
{
    public string Name => "zaproszenia";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}zaproszenia/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/zaproszenia"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var viewer = await context.Api.RoleIdAsync(context.TokenB, "Viewer");
        using var response = await context.Api.PostAsync("/api/v1/zaproszenia", new { email = AuthApi.NewEmail(), rolaId = viewer }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/zaproszenia/{id}")];
}

internal sealed class ApiKeyIsolation : ITenantIsolationScenario
{
    public string Name => "klucze-api";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}klucze-api/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/klucze-api"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/klucze-api", new { nazwa = "B", uprawnienia = new List<string> { "role.odczyt" }, dniWaznosci = 5 }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("klucz").GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/klucze-api/{id}")];
}

internal sealed class AuditIsolation : ITenantIsolationScenario
{
    public string Name => "audyt";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}audyt/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/audyt"];

    public async Task<Guid> SeedAsync(IsolationContext context) =>
        (await context.Api.GetJsonAsync("/api/v1/audyt", context.TokenB)).GetProperty("items").EnumerateArray().First().GetProperty("id").GetGuid();

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Get, $"/api/v1/audyt/{id}")];
}

/// <summary>
/// Harness izolacji tenantów (ADR-015): każdy scenariusz <see cref="ITenantIsolationScenario"/> jest wykonywany automatycznie,
/// a test kompletności wymusza scenariusz dla każdego endpointu z identyfikatorem zasobu.
/// </summary>
public sealed class TenantIsolationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>Endpointy z parametrami trasy, które nie są zasobami tenantowymi — z uzasadnieniem.</summary>
    private static readonly Dictionary<string, string> Exempt = new(StringComparer.Ordinal)
    {
        [$"{Routes.Prefix}ksef/wysylki/{{id:guid}}"] = "wysyłka powstaje tylko przy włączonej integracji (tu wyłączona, jak w domyślnej konfiguracji); obca firma → 404 w KsefWysylkaTests.Authz_obca_firma_i_walidacja",
        [$"{Routes.Prefix}ksef/wysylki/{{id:guid}}/xml"] = "j.w.",
        [$"{Routes.Prefix}ksef/wysylki/{{id:guid}}/upo"] = "j.w.",
        [$"{Routes.Prefix}ksef/wysylki/{{id:guid}}/ponow"] = "j.w.",
        [$"{Routes.Prefix}ksef/offline/{{id:guid}}"] = "faktura offline powstaje tylko przy włączonej integracji (tu wyłączona, jak w domyślnej konfiguracji); obca firma → 404 w KsefOfflineTests.Authz_obca_firma_klucz_api_walidacja_i_potwierdzenie_tozsamosci",
        [$"{Routes.Prefix}ksef/offline/{{id:guid}}/korekta-techniczna"] = "j.w.",
        [$"{Routes.Prefix}ksef/offline/{{id:guid}}/doslij-ponownie"] = "j.w.",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}"] = "fakturę zakupu tworzy tylko pobieranie z KSeF (tu wyłączone, jak w domyślnej konfiguracji); obca firma → 404 w KsefZakupyTests.Authz_obca_firma_i_walidacja",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}/xml"] = "j.w.",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}/importuj"] = "j.w.",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}/pomin"] = "j.w.",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}/przywroc"] = "j.w.",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}/pobierz-plik"] = "j.w.",
        [$"{Routes.Prefix}ksef/zakupy/{{id:guid}}/powiaz"] = "j.w.; obca firma → 404 w KsefUzgodnienieTests.Authz_obca_firma_walidacja_i_stronicowanie",
        [$"{Routes.Prefix}ksef/uzgodnienie/{{id}}"] = "różnica powstaje z danych pobranych z KSeF; obca firma → 404 w KsefUzgodnienieTests.Authz_obca_firma_walidacja_i_stronicowanie",
        [$"{Routes.Prefix}ksef/uzgodnienie/{{id}}/wyjasnij"] = "j.w.",
        [$"{Routes.Prefix}ksef/uzgodnienie/{{id}}/cofnij"] = "j.w.",
        [$"{Routes.Prefix}firma/wydruki/wersje/{{wersja:int}}/przywroc"] = "numer wersji to nie identyfikator zasobu — zawsze wersja ustawień bieżącej firmy (filtr tenanta + RLS), nieistniejąca = 404 (WydrukiFakturTests)",
        [$"{Routes.Prefix}kpir/metoda-kasowa/{{rok:int}}/przelicz"] = "rok to nie identyfikator zasobu — przeliczane są tylko dokumenty bieżącej firmy (filtr tenanta + RLS)",
        [$"{Routes.Prefix}kpir/metoda-kasowa/{{rok:int}}"] = "rok to nie identyfikator zasobu — znacznik czytany/zapisywany zawsze w bieżącej firmie (filtr tenanta + RLS); obca firma widzi „niezadeklarowana” w EwidencjeKpirTests",
        [$"{Routes.Prefix}pit/zaliczki/{{okres}}"] = "okres to nie identyfikator zasobu — zaliczki liczone i zatwierdzane zawsze w bieżącej firmie (filtr tenanta + RLS); obca firma nie widzi danych w PitTests.Authz_brak_tokena_rola_i_obca_firma",
        [$"{Routes.Prefix}pit/zaliczki/{{okres}}/zatwierdz"] = "j.w.",
        [$"{Routes.Prefix}ryczalt/okresy/{{okres}}"] = "okres to nie identyfikator zasobu — ryczałt liczony i zatwierdzany zawsze w bieżącej firmie (filtr tenanta + RLS); RyczaltTests.Authz_brak_tokena_rola_i_obca_firma",
        [$"{Routes.Prefix}ryczalt/okresy/{{okres}}/zatwierdz"] = "j.w.",
        [$"{Routes.Prefix}ewidencja-przychodow/okresy/{{rok:int}}/{{miesiac:int}}/zamknij"] = "(rok, miesiąc) to współrzędne miesiąca w firmie z tokena, nie identyfikator cudzego zasobu (filtr tenanta + RLS)",
        [$"{Routes.Prefix}ewidencja-przychodow/okresy/{{rok:int}}/{{miesiac:int}}/otworz"] = "j.w.",
        [$"{Routes.Prefix}zus/skladki/{{miesiac}}"] = "miesiąc to nie identyfikator zasobu — składki liczone i zatwierdzane zawsze w bieżącej firmie (filtr tenanta + RLS); obca firma nie widzi danych w ZusTests.Authz_brak_tokena_rola_i_obca_firma",
        [$"{Routes.Prefix}zus/skladki/{{miesiac}}/zatwierdz"] = "j.w.",
        [$"{Routes.Prefix}account/sessions/{{id:guid}}"] = "własne sesje użytkownika (dane globalne konta); cudza sesja → 404 w AuthFlowTests",
        [$"{Routes.Prefix}me/zaproszenia/{{token}}/akceptuj"] = "token niesie tenanta i jest weryfikowany względem e-maila; test w TenancyFlowTests",
        [$"{Routes.Prefix}me/zaproszenia/{{token}}/odrzuc"] = "j.w.",
        [$"{Routes.Prefix}me/zaproszenia-biura/{{token}}/akceptuj"] = "token zaproszenia do biura jest związany z e-mailem zalogowanego użytkownika i jednorazowy; test w BiuroTests",
        [$"{Routes.Prefix}reguly/{{klucz}}/historia"] = "reguły podatkowe są danymi globalnymi (bez tenanta), wspólnymi dla wszystkich firm",
        [$"{Routes.Prefix}raporty/{{kod}}/wykonaj"] = "kod raportu to globalny identyfikator definicji (nie zasób tenanta); dane raportu pochodzą z repozytoriów z filtrem EF + RLS — izolacja w RaportyTests (obcy tenant widzi tylko własne wiersze)",
        [$"{Routes.Prefix}raporty/{{kod}}/eksport"] = "j.w.",
        [$"{Routes.Prefix}dodatki/ekrany/{{dodatek}}/{{ekran}}/metadane-listy"] = "dodatek i ekran to globalne identyfikatory deklaracji (nie zasób tenanta); metadane bez danych firmy, układ z filtrem EF + RLS — dane dodatku izoluje magazyn rdzenia (DodatkiUiTests: obca firma → 404)",
        [$"{Routes.Prefix}dodatki/ekrany/{{dodatek}}/{{ekran}}/metadane-formularza"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}"] = "sesje agenta są osobiste (tenant + użytkownik, RLS); agent jest domyślnie wyłączony (Agent:Enabled=false), więc scenariusz wymaga osobnej fabryki — obcy tenant i inny użytkownik tej samej firmy dostają 404 w AgentTests.Authz_brak_tokena_zla_rola_i_obcy_tenant",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/anuluj"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/odrzuc"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/plan/kroki/{{n:int}}"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/potwierdz"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/wiadomosci"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/wykonaj"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/wykonanie"] = "j.w.",
        [$"{Routes.Prefix}agent/sesje/{{id:guid}}/zatwierdz"] = "j.w.",
        [$"{Routes.Prefix}tlumaczenia/{{jezyk}}"] = "{jezyk} to kod języka (nie zasób tenanta); nadpisania firmy tylko dla członka — izolacja w TlumaczeniaTests (obca firma nie widzi nadpisań)",
        [$"{Routes.Prefix}kontrahenci/{{id:guid}}/saldo"] = "suma rozrachunków własnej firmy wg kontrahenta — obcy identyfikator daje pustą listę, jak nieistniejący (filtr EF + RLS)",
        [$"{Routes.Prefix}vat/rozliczenia/{{okres}}"] = "okres (RRRR-MM) to współrzędna w firmie z tokena, nie identyfikator cudzego zasobu; zapisy i rozliczenia wyszukiwane z filtrem EF + RLS — obca firma widzi własne ustawienia i pustą ewidencję (VatTests.Authz_i_walidacja)",
        [$"{Routes.Prefix}vat/rozliczenia/{{okres}}/przelicz"] = "j.w.",
        [$"{Routes.Prefix}vat/rozliczenia/{{okres}}/zatwierdz"] = "j.w.",
        [$"{Routes.Prefix}vat/oznaczenia/{{miesiac}}"] = "miesiąc (RRRR-MM) to współrzędna w firmie z tokena — obca firma widzi własną, pustą listę (JpkV7Tests.Jeden_kod_na_wielu_zapisach_wszystko_albo_nic)",
        [$"{Routes.Prefix}vat/ue/{{miesiac}}"] = "miesiąc (RRRR-MM) to współrzędna w firmie z tokena, jak w rozliczeniu VAT — obca firma widzi własną, pustą informację (InformacjeVatUeTests.Authz_walidacja_i_izolacja)",
        [$"{Routes.Prefix}vat/ue/{{miesiac}}/zatwierdz"] = "j.w.",
        [$"{Routes.Prefix}vat/ue/{{miesiac}}/plik"] = "j.w.; bez zatwierdzonej wersji we własnej firmie 404",
        [$"{Routes.Prefix}kpir/okresy/{{rok:int}}/{{miesiac:int}}/zamknij"] = "(rok, miesiąc) to współrzędne okresu w firmie z tokena, nie identyfikator cudzego zasobu; okres wyszukiwany z filtrem EF + RLS — zamknięcie w firmie A nie zmienia okresu firmy B (KsiegaKpirTests)",
        [$"{Routes.Prefix}kpir/okresy/{{rok:int}}/{{miesiac:int}}/zablokuj"] = "j.w.",
        [$"{Routes.Prefix}kpir/okresy/{{rok:int}}/{{miesiac:int}}/odblokuj"] = "j.w.",
        [$"{Routes.Prefix}kpir/lata/{{rok:int}}/zamknij"] = "rok to współrzędna księgi firmy z tokena, nie identyfikator cudzego zasobu; okresy i zapisy wyszukiwane z filtrem EF + RLS — zamknięcie roku w firmie A nie zmienia okresów firmy B (SpisyKpirTests.Zamkniecie_roku_wymaga_zakonczonego_roku_pustego_bufora_i_spisu)",
        [$"{Routes.Prefix}admin/outbox/{{id:guid}}/ponow"] = "zasób systemowy (outbox) dostępny tylko administratorowi instancji",
    };

    /// <summary>Scenariusze wykrywane przez refleksję — nowy scenariusz to nowy plik (OCP), bez edycji harnessu.</summary>
    private static readonly ITenantIsolationScenario[] Scenarios =
        [.. typeof(TenantIsolationTests).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(ITenantIsolationScenario).IsAssignableFrom(t))
            .Select(t => (ITenantIsolationScenario)Activator.CreateInstance(t)!)];

    public static TheoryData<string> ScenarioNames => [.. Scenarios.Select(s => s.Name)];

    private async Task<IsolationContext> CreateContextAsync()
    {
        var api = new AuthApi(factory);
        var userA = await api.RegisterAndLoginAsync();
        var userB = await api.RegisterAndLoginAsync();
        var (tenantA, tokenA) = await api.CreateFirmAsync(userA.AccessToken, "Izolacja A");
        var (tenantB, tokenB) = await api.CreateFirmAsync(userB.AccessToken, "Izolacja B");
        var ownerB = (await api.GetJsonAsync("/api/v1/account", userB.AccessToken)).GetProperty("id").GetGuid();
        return new IsolationContext(api, factory, tokenA, tokenB, tenantA, tenantB, ownerB);
    }

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public async Task Zasob_obcego_tenanta_jest_nieosiagalny_i_nieodroznialny_od_nieistniejacego(string name)
    {
        var scenario = Scenarios.Single(s => s.Name == name);
        var context = await CreateContextAsync();
        var realId = await scenario.SeedAsync(context);
        var missingId = Guid.CreateVersion7();

        var real = scenario.Requests(realId);
        var missing = scenario.Requests(missingId);
        for (var i = 0; i < real.Count; i++)
        {
            using var foreign = await context.Api.SendAsync(real[i].Method, real[i].Path, real[i].Body, context.TokenA);
            using var absent = await context.Api.SendAsync(missing[i].Method, missing[i].Path, missing[i].Body, context.TokenA);

            foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound, $"{scenario.Name}: {real[i].Method} {real[i].Path}");
            absent.StatusCode.ShouldBe(HttpStatusCode.NotFound, $"{scenario.Name}: {missing[i].Method} {missing[i].Path}");
            Normalize(await foreign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), realId)
                .ShouldBe(Normalize(await absent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), missingId), $"{scenario.Name}: odpowiedzi różnią się");
            Naglowki(foreign, realId).ShouldBe(Naglowki(absent, missingId), $"{scenario.Name}: nagłówki różnią się ({real[i].Method} {real[i].Path})");
            foreign.Headers.ETag.ShouldBeNull($"{scenario.Name}: 404 z ETag");
        }

        foreach (var list in scenario.ListPathsForLeakCheck)
        {
            using var response = await context.Api.SendAsync(HttpMethod.Get, list, bearer: context.TokenA);
            (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldNotContain(realId.ToString(), customMessage: $"{scenario.Name}: wyciek na liście {list}");
        }
    }

    [Fact]
    public void Kazdy_endpoint_z_identyfikatorem_zasobu_ma_scenariusz_izolacji_albo_wyjatek_z_uzasadnieniem()
    {
        var parameterized = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText!.TrimStart('/'))
            .Where(p => p.StartsWith(Routes.Prefix, StringComparison.Ordinal) && Regex.IsMatch(p[Routes.Prefix.Length..], "\\{(?!version)"))
            .Distinct()
            .ToList();
        var covered = Scenarios.SelectMany(s => s.CoveredRoutes).ToHashSet(StringComparer.Ordinal);

        parameterized.Where(p => !covered.Contains(p) && !Exempt.ContainsKey(p))
            .ShouldBeEmpty("endpointy z identyfikatorem zasobu bez scenariusza ITenantIsolationScenario (dodaj scenariusz albo wyjątek z uzasadnieniem)");
        covered.Union(Exempt.Keys).Except(parameterized).ShouldBeEmpty("scenariusz/wyjątek wskazuje nieistniejący endpoint");
    }

    /// <summary>Nagłówki bez wartości zmiennych z natury: czas, identyfikator korelacji i licznik limitu.</summary>
    private static List<string> Naglowki(HttpResponseMessage response, Guid id) =>
        [.. response.Headers.Concat(response.Content.Headers)
            .Where(h => !ZmienneNaglowki.Contains(h.Key))
            .Select(h => $"{h.Key}: {string.Join(", ", h.Value)}".Replace(id.ToString(), "<id>", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];

    private static readonly HashSet<string> ZmienneNaglowki = new(StringComparer.OrdinalIgnoreCase) { "Date", "X-Correlation-Id", "traceparent", "Content-Length" };

    private static string Normalize(string body, Guid id) =>
        Regex.Replace(body.Replace(id.ToString(), "<id>", StringComparison.Ordinal), "\"traceId\":\"[^\"]*\"", "\"traceId\":\"-\"");
}
