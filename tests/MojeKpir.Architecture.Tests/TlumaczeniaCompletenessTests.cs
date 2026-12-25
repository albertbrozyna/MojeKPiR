using System.Text.RegularExpressions;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Architecture.Tests;

/// <summary>
/// Kompletność katalogów tłumaczeń (ADR-064), bez Roslyna: refleksja po rejestrze uprawnień, szablonach e-mail i rolach oraz skan źródeł po
/// kodach błędów. Język <c>pl</c> jest źródłem prawdy (wszystko); <c>en</c> jest wymagany dla modułów już zmigrowanych. Reszta: raport
/// <c>scripts/i18n-report.sh</c> i lista <c>docs/i18n/niezmigrowane.txt</c> (musi się kurczyć — nieaktualne wpisy są błędem).
/// </summary>
public sealed partial class TlumaczeniaCompletenessTests
{
    /// <summary>Moduły katalogu, dla których wymagamy pełnego <c>en</c> (zmigrowane na starcie etapu 39a).</summary>
    private static readonly string[] ModulyZEn = ["auth", "tenancy", "rdzen", "kontrahenci", "pola-wlasne", "tlumaczenia", "uprawnienia", "email", "walidacja", "ui", "raporty"];

    private static readonly TranslationCatalog Catalog = TranslationCatalog.Load([typeof(ITenantScoped).Assembly]);

    private static T[] Instances<T>() =>
        [.. typeof(ITenantScoped).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(T).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (T)Activator.CreateInstance(t)!)];

    private static readonly Regex ErrorCall = ErrorCallRegex();
    private static readonly Regex WithKey = WithKeyRegex();
    private static readonly Regex ArgName = ArgNameRegex();

    [GeneratedRegex("""Error\s*\.\s*(?:Validation|NotFound|Conflict|Forbidden|Unauthorized|BusinessRule|Failure)\(\s*"([a-z0-9_.\-]+)"\s*,""", RegexOptions.Singleline)]
    private static partial Regex ErrorCallRegex();

    [GeneratedRegex("""\.WithKey\(\s*"([a-z0-9_.\-]+)"\s*\)""")]
    private static partial Regex WithKeyRegex();

    [GeneratedRegex(@"\{\s*([A-Za-z_][A-Za-z0-9_]*|\d+)\s*[,}]")]
    private static partial Regex ArgNameRegex();

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string BaselinePath => Path.Combine(RepositoryRoot.Path, "docs", "i18n", "niezmigrowane.txt");

    [Fact]
    public void Katalogi_rdzenia_sa_poprawne_bez_kolizji_kluczy()
    {
        Catalog.Diagnostics.ShouldBeEmpty();
        Catalog.Conflicts.ShouldBeEmpty();
        Catalog.Languages.Select(l => l.Code).ShouldContain("pl");
        Catalog.Languages.Select(l => l.Code).ShouldContain("en");
    }

    [Fact]
    public void Kazde_uprawnienie_ma_opis_w_pl_i_en()
    {
        var catalog = new PermissionCatalog(Instances<IPermissionProvider>());
        foreach (var d in catalog.All)
        {
            Catalog.TryGet("pl", "permission." + d.Kod, out var pl).ShouldBeTrue($"brak pl permission.{d.Kod}");
            pl.ShouldBe(d.Opis, $"permission.{d.Kod}: katalog pl różni się od opisu w kodzie");
            Catalog.TryGet("en", "permission." + d.Kod, out _).ShouldBeTrue($"brak en permission.{d.Kod}");
        }
    }

    [Fact]
    public void Kazda_roznica_ksef_ma_nazwe_i_wskazowke_w_pl_i_en()
    {
        var reguly = new RejestrRoznicKsef(Instances<IRegulaRoznicyKsef>()).Reguly;
        reguly.Count.ShouldBeGreaterThan(20);
        foreach (var klucz in reguly.SelectMany(r => new[] { $"ksef.roznica.{r.Kod}", $"ksef.roznica.{r.Kod}.rada" }))
        {
            Catalog.TryGet("pl", klucz, out _).ShouldBeTrue($"brak pl {klucz}");
            Catalog.TryGet("en", klucz, out _).ShouldBeTrue($"brak en {klucz}");
        }
    }

    [Fact]
    public void Kazdy_szablon_email_ma_temat_i_tresc_w_pl_i_en()
    {
        foreach (var t in Instances<IEmailTemplate>())
        {
            foreach (var language in new[] { "pl", "en" })
            {
                Catalog.TryGet(language, $"email.{t.Name}.subject", out _).ShouldBeTrue($"brak {language} email.{t.Name}.subject");
            }
        }

        foreach (var t in Instances<IEmailTemplate>().Where(t => t.Name != "powiadomienie"))
        {
            foreach (var language in new[] { "pl", "en" })
            {
                Catalog.TryGet(language, $"email.{t.Name}.body", out _).ShouldBeTrue($"brak {language} email.{t.Name}.body");
            }
        }
    }

    [Fact]
    public void Kazda_rola_systemowa_ma_nazwe_i_opis_w_pl_i_en()
    {
        foreach (var role in Instances<IRoleTemplate>())
        {
            foreach (var language in new[] { "pl", "en" })
            {
                Catalog.TryGet(language, $"role.{role.Kod.ToLowerInvariant()}.nazwa", out _).ShouldBeTrue($"brak {language} role.{role.Kod}.nazwa");
                Catalog.TryGet(language, $"role.{role.Kod.ToLowerInvariant()}.opis", out _).ShouldBeTrue($"brak {language} role.{role.Kod}.opis");
            }
        }
    }

    [Fact]
    public void Zmigrowane_moduly_maja_pelne_en_z_tymi_samymi_placeholderami()
    {
        var pl = Catalog.Messages("pl");
        var en = Catalog.Messages("en");
        foreach (var module in ModulyZEn)
        {
            // Klucze modułu: z plików źródłowych katalogu (nazwa pliku = moduł).
            var file = Path.Combine(RepositoryRoot.Path, "src", "MojeKpir.Application", "Tlumaczenia", "Katalogi", $"{module}.pl.json");
            File.Exists(file).ShouldBeTrue(file);
            var keys = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("messages").EnumerateObject().Select(p => p.Name);
            foreach (var key in keys)
            {
                en.ContainsKey(key).ShouldBeTrue($"brak en {key} (moduł {module})");
                Catalog.NeedsTranslation("en", key).ShouldBeFalse($"en {key} oznaczony jako needsTranslation w module wymagającym pełnego en");
                ArgNames(pl[key]).ShouldBe(ArgNames(en[key]), $"{key}: placeholdery pl i en różnią się");
            }
        }
    }

    [Fact]
    public void Kazdy_kod_bledu_w_kodzie_ma_wpis_pl_albo_jest_na_liscie_niezmigrowanych()
    {
        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles())
        {
            var text = File.ReadAllText(file);
            foreach (Match m in ErrorCall.Matches(text))
            {
                used.Add(m.Groups[1].Value);
            }

            foreach (Match m in WithKey.Matches(text))
            {
                used.Add(m.Groups[1].Value);
            }
        }

        var pl = Catalog.Messages("pl");
        var missing = used.Where(c => !pl.ContainsKey(c)).ToList();
        var baseline = File.Exists(BaselinePath)
            ? File.ReadAllLines(BaselinePath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToHashSet(StringComparer.Ordinal)
            : [];

        var notListed = missing.Where(c => !baseline.Contains(c)).ToList();
        notListed.ShouldBeEmpty($"Kody błędów bez wpisu pl w katalogu (dodaj do Katalogi/*.pl.json albo — tymczasowo — do docs/i18n/niezmigrowane.txt):\n{string.Join('\n', notListed)}");

        var stale = baseline.Where(c => !missing.Contains(c)).ToList();
        stale.ShouldBeEmpty($"Nieaktualne wpisy docs/i18n/niezmigrowane.txt (kod ma już wpis pl lub zniknął z kodu) — usuń:\n{string.Join('\n', stale)}");
    }

    [Fact]
    public void Klucze_i_przestrzenie_nazw_maja_poprawny_format()
    {
        foreach (var key in Catalog.AllKeys())
        {
            MojeKpir.Domain.Tlumaczenia.ReguliTlumaczen.PoprawnyKlucz(key).ShouldBeTrue(key);
        }
    }

    private static string ArgNames(string template) =>
        string.Join(',', ArgName.Matches(template).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
}
