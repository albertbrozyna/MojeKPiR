using System.Globalization;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.UnitTests.Tlumaczenia;

public sealed class TlumaczeniaTests
{
    private static readonly IPluralRule[] Rules =
        [new PolishPluralRule(), new OneOtherPluralRule(), new CzechPluralRule(), new EastSlavicPluralRule(), new ZeroOneOtherPluralRule()];

    private static readonly MessageFormat Format = new(new PluralRuleRegistry(Rules));

    private static string F(string template, string language = "pl", params (string Name, object? Value)[] args) =>
        Format.Format(template, args.ToDictionary(a => a.Name, a => a.Value, StringComparer.Ordinal), language, CultureInfo.GetCultureInfo(language));

    private const string PluralPl = "{n, plural, =0 {brak plików} one {# plik} few {# pliki} many {# plików} other {# pliku}}";

    [Theory]
    [InlineData(0, "brak plików")]
    [InlineData(1, "1 plik")]
    [InlineData(2, "2 pliki")]
    [InlineData(4, "4 pliki")]
    [InlineData(5, "5 plików")]
    [InlineData(12, "12 plików")]
    [InlineData(14, "14 plików")]
    [InlineData(22, "22 pliki")]
    [InlineData(25, "25 plików")]
    [InlineData(112, "112 plików")]
    public void Plural_pl_wybiera_kategorie_CLDR(int n, string expected) => F(PluralPl, "pl", ("n", n)).ShouldBe(expected);

    [Fact]
    public void Plural_pl_ulamek_to_other() => F(PluralPl, "pl", ("n", 1.5m)).ShouldBe("1,5 pliku");

    [Theory]
    [InlineData(1, "1 file")]
    [InlineData(2, "2 files")]
    [InlineData(0, "0 files")]
    public void Plural_en(int n, string expected) => F("{n, plural, one {# file} other {# files}}", "en", ("n", n)).ShouldBe(expected);

    [Theory]
    [InlineData("cs", 3, "few")]
    [InlineData("cs", 1, "one")]
    [InlineData("cs", 7, "other")]
    [InlineData("uk", 21, "one")]
    [InlineData("uk", 24, "few")]
    [InlineData("uk", 11, "many")]
    [InlineData("fr", 0, "one")]
    [InlineData("ja", 1, "other")]
    public void Plural_inne_jezyki(string language, int n, string category)
    {
        var template = "{n, plural, one {one} few {few} many {many} other {other}}";
        F(template, language, ("n", n)).ShouldBe(category);
    }

    [Fact]
    public void Plural_offset_i_hash()
    {
        const string t = "{n, plural, offset:1 =0 {nikt} =1 {tylko Ty} one {Ty i # osoba} few {Ty i # osoby} other {Ty i # osób}}";
        F(t, "pl", ("n", 0)).ShouldBe("nikt");
        F(t, "pl", ("n", 1)).ShouldBe("tylko Ty");
        F(t, "pl", ("n", 2)).ShouldBe("Ty i 1 osoba");
        F(t, "pl", ("n", 3)).ShouldBe("Ty i 2 osoby");
        F(t, "pl", ("n", 6)).ShouldBe("Ty i 5 osób");
    }

    [Fact]
    public void Placeholdery_nazwane_i_pozycyjne()
    {
        F("Witaj, {imie}!", "pl", ("imie", "Ala")).ShouldBe("Witaj, Ala!");
        MessageFormat.Positional(["x", 7]).Keys.ShouldBe(["0", "1"]);
        Format.Format("{0} / {1}", MessageFormat.Positional(["a", 5]), "pl", CultureInfo.InvariantCulture).ShouldBe("a / 5");
    }

    [Fact]
    public void Brak_argumentu_zostawia_placeholder_i_nie_rzuca() => F("Cześć {kto}", "pl").ShouldBe("Cześć {kto}");

    [Fact]
    public void Select_wybiera_gałąź_lub_other()
    {
        const string t = "{rodzaj, select, f {Pani} m {Pan} other {Państwo}}";
        F(t, "pl", ("rodzaj", "f")).ShouldBe("Pani");
        F(t, "pl", ("rodzaj", "x")).ShouldBe("Państwo");
    }

    [Fact]
    public void Number_i_date_wg_kultury()
    {
        F("{n, number}", "pl", ("n", 1234.5m)).ShouldContain(",5");
        F("{n, number}", "en", ("n", 1234.5m)).ShouldBe("1,234.5");
        F("{d, date}", "pl", ("d", new DateOnly(2026, 12, 13))).ShouldBe("13.12.2026");
        F("{d, date}", "en", ("d", new DateOnly(2026, 12, 13))).ShouldBe("12/13/2026");
    }

    [Fact]
    public void Apostrof_cytuje_tylko_przed_nawiasem()
    {
        F("To nie jest '{argument}'", "en").ShouldBe("To nie jest {argument}");
        F("Don''t", "en").ShouldBe("Don't");
        F("It's fine", "en").ShouldBe("It's fine");
    }

    [Theory]
    [InlineData("{n, plural, one {x}}")]
    [InlineData("{n")]
    [InlineData("{}")]
    [InlineData("a } b")]
    [InlineData("{n, plural, one {x} other {y}")]
    public void Zly_szablon_zwraca_tekst_bez_zmian(string template) => F(template, "pl", ("n", 1)).ShouldBe(template);

    // ---------- Translator ----------

    private sealed class FakeOverrides : ITenantTranslationOverrides
    {
        public Dictionary<(string Language, string Key), string> Map { get; } = [];

        public Task EnsureLoadedAsync(TenantId tenant, CancellationToken cancellationToken) => Task.CompletedTask;

        public bool TryGet(TenantId tenant, string language, string key, out string text) => Map.TryGetValue((language, key), out text!);

        public IReadOnlyDictionary<string, string> Snapshot(TenantId tenant, string language) =>
            Map.Where(p => p.Key.Language == language).ToDictionary(p => p.Key.Key, p => p.Value);

        public void Invalidate(TenantId tenant)
        {
        }
    }

    private sealed class FakeTenant : MojeKpir.Application.Tenancy.Abstractions.ITenantContext
    {
        public TenantId? Current { get; set; }

        public MojeKpir.Domain.Identity.UserId? User => null;

        public bool FilterIgnored => false;

        public void Set(TenantId? tenant, MojeKpir.Domain.Identity.UserId? user) => Current = tenant;

        public Task SwitchAsync(TenantId tenant, CancellationToken cancellationToken) => Task.CompletedTask;

        public IDisposable IgnoreFilter(string reason) => throw new NotSupportedException();
    }

    private static TranslationCatalog Catalog()
    {
        var catalog = new TranslationCatalog("pl");
        catalog.Add(new CatalogFile
        {
            Language = "pl", Module = "t", LanguageName = "Polski",
            Messages = new() { ["m.a"] = "A po polsku", ["m.tylko_pl"] = "Tylko polski", ["m.n"] = "{n, plural, one {# rzecz} few {# rzeczy} other {# rzeczy}}", ["kod.blad"] = "Błąd {co}" },
        }, "test");
        catalog.Add(new CatalogFile
        {
            Language = "en", Module = "t", LanguageName = "English",
            Messages = new() { ["m.a"] = "A in English", ["kod.blad"] = "Error {co}" },
        }, "test");
        return catalog;
    }

    private static (Translator T, CurrentLanguage L, FakeOverrides O, FakeTenant Tenant) Create(string language, ZrodloJezyka source = ZrodloJezyka.Naglowek, IEnumerable<string>? chain = null)
    {
        var options = Options.Create(new TlumaczeniaOptions());
        var current = new CurrentLanguage(options);
        current.Set(language, source, chain);
        var overrides = new FakeOverrides();
        var tenant = new FakeTenant();
        return (new Translator(Catalog(), Format, current, tenant, overrides), current, overrides, tenant);
    }

    [Fact]
    public void Tlumaczy_w_jezyku_zadania() => Create("en").T.T("m.a").ShouldBe("A in English");

    [Fact]
    public void Brak_klucza_w_jezyku_spada_do_domyslnego_pl() => Create("en").T.T("m.tylko_pl").ShouldBe("Tylko polski");

    [Fact]
    public void Lancuch_uzytkownik_firma_domyslny()
    {
        var catalog = new TranslationCatalog("pl");
        catalog.Add(new CatalogFile { Language = "pl", Messages = new() { ["k"] = "pl", ["k2"] = "pl2", ["k3"] = "pl3" } }, "t");
        catalog.Add(new CatalogFile { Language = "de", Messages = new() { ["k"] = "de", ["k2"] = "de2" } }, "t");
        catalog.Add(new CatalogFile { Language = "en", Messages = new() { ["k"] = "en" } }, "t");
        var current = new CurrentLanguage(Options.Create(new TlumaczeniaOptions()));
        current.Set("en", ZrodloJezyka.Uzytkownik, ["de"]);
        var t = new Translator(catalog, Format, current, new FakeTenant(), new FakeOverrides());
        t.T("k").ShouldBe("en");
        t.T("k2").ShouldBe("de2");
        t.T("k3").ShouldBe("pl3");
        t.T("nieistnieje").ShouldBe("nieistnieje");
    }

    [Fact]
    public void Nigdy_nie_rzuca_dla_smieci()
    {
        var t = Create("en").T;
        t.T(string.Empty).ShouldBe(string.Empty);
        t.T("m.n", "nie liczba").ShouldNotBeNull();
        t.T("m.n", new Dictionary<string, object?> { ["n"] = null }).ShouldNotBeNull();
        t.ForLanguage("!!!").Language.ShouldBe("en");
    }

    [Fact]
    public void Translate_error_uzywa_klucza_args_i_fallbacku_na_Message()
    {
        var t = Create("en").T;
        t.Translate(Error.Validation("kod.blad", "Błąd x").WithArgs(("co", "boom"))).ShouldBe("Error boom");
        t.Translate(Error.Validation("nieznany.kod", "Domyślny tekst")).ShouldBe("Domyślny tekst");
        t.Translate(Error.Validation("kod.zly", "Błąd x").WithKey("kod.blad")).ShouldContain("Error");
        Create("pl").T.Translate(Error.NotFound("kod.blad", "x").WithArgs(("co", "A"))).ShouldBe("Błąd A");
    }

    [Fact]
    public void Nadpisanie_firmy_wygrywa_z_katalogiem()
    {
        var (t, _, overrides, tenant) = Create("en");
        tenant.Current = new TenantId(Guid.CreateVersion7());
        overrides.Map[("en", "m.a")] = "Custom wording";
        t.T("m.a").ShouldBe("Custom wording");
        t.ForLanguage("pl").T("m.a").ShouldBe("A po polsku");
        tenant.Current = null;
        t.T("m.a").ShouldBe("A in English");
    }

    [Fact]
    public void ForLanguage_wiaze_jezyk_jawnie() => Create("pl").T.ForLanguage("en").T("m.a").ShouldBe("A in English");

    [Fact]
    public void Label_klucz_slownik_i_zwykly_tekst()
    {
        var t = Create("en").T;
        t.Label("m.a").ShouldBe("A in English");
        t.Label("Zwykły tekst").ShouldBe("Zwykły tekst");
        t.Label("{\"pl\":\"Nazwa\",\"en\":\"Name\"}").ShouldBe("Name");
        Create("de").T.Label("{\"pl\":\"Nazwa\",\"en\":\"Name\"}").ShouldBe("Nazwa");
        t.Label("{\"fr\":\"Nom\"}").ShouldBe("{\"fr\":\"Nom\"}");
        t.Label("nie.klucz.w.katalogu").ShouldBe("nie.klucz.w.katalogu");
        t.Label(null).ShouldBeEmpty();
    }

    [Fact]
    public void Formatowanie_kwot_i_dat_wg_jezyka()
    {
        var pl = Create("pl").T;
        var en = Create("en").T;
        pl.FormatMoney(1234.5m, "PLN").ShouldEndWith(" PLN");
        pl.FormatMoney(1234.5m, "PLN").ShouldContain(",50");
        en.FormatMoney(1234.5m, "EUR").ShouldBe("1,234.50 EUR");
        pl.FormatDate(new DateOnly(2026, 1, 5)).ShouldEndWith("01.2026");
    }

    // ---------- Accept-Language, LocalizedText, katalog ----------

    [Theory]
    [InlineData("en-US,en;q=0.9,pl;q=0.8", "en-US,en,pl")]
    [InlineData("pl;q=0.5, en;q=0.9", "en,pl")]
    [InlineData("*", "")]
    [InlineData("xx_garbage!!;q=abc, de", "de")]
    [InlineData("fr;q=0, en", "en")]
    [InlineData("", "")]
    public void AcceptLanguage_parsuje_wg_wagi(string header, string expected) =>
        string.Join(',', AcceptLanguage.Parse(header)).ShouldBe(expected);

    [Fact]
    public void Katalog_resolve_dopasowuje_region_do_jezyka()
    {
        var catalog = Catalog();
        catalog.Resolve("en-GB").ShouldBe("en");
        catalog.Resolve("EN").ShouldBe("en");
        catalog.Resolve("zz").ShouldBeNull();
        catalog.Resolve("../etc").ShouldBeNull();
    }

    [Fact]
    public void Katalog_kolizja_klucza_jest_raportowana_a_pierwszy_wygrywa()
    {
        var catalog = new TranslationCatalog("pl");
        catalog.Add(new CatalogFile { Language = "pl", Module = "a", Messages = new() { ["x.y"] = "1" } }, "a");
        catalog.Add(new CatalogFile { Language = "pl", Module = "b", Messages = new() { ["x.y"] = "2" } }, "b");
        catalog.TryGet("pl", "x.y", out var text).ShouldBeTrue();
        text.ShouldBe("1");
        catalog.Conflicts.ShouldHaveSingleItem();
    }

    [Fact]
    public void LocalizedText_parse_resolve_i_storage()
    {
        var t = LocalizedText.Parse("{\"pl\":\"Nazwa\",\"en\":\"Name\"}");
        t.Resolve(["en", "pl"]).ShouldBe("Name");
        t.Resolve(["en-GB"]).ShouldBe("Name");
        t.Resolve(["de"]).ShouldBeNull();
        LocalizedText.Parse("Zwykły").Resolve(["xx"]).ShouldBe("Zwykły");
        LocalizedText.Parse("{nie json}").Resolve(["pl"]).ShouldBe("{nie json}");
        LocalizedText.Parse(null).IsEmpty.ShouldBeTrue();
        LocalizedText.Parse(LocalizedText.Of("Abc").ToStorage()).Resolve(["pl"]).ShouldBe("Abc");
        LocalizedText.Parse(t.ToStorage()).ShouldBe(t);
    }

    [Fact]
    public void MiniJson_parsuje_i_zapisuje_katalog_oraz_odrzuca_smieci()
    {
        var file = CatalogFile.FromJson("""{"Language":"pl","messages":{"a":"x\u0105\n\"q\"","b":"2"},"needsTranslation":["a"],}""");
        file!.Language.ShouldBe("pl");
        file.Messages["a"].ShouldBe("x\u0105\n\"q\"");
        file.NeedsTranslation.ShouldBe(["a"]);
        Should.Throw<FormatException>(() => CatalogFile.FromJson("{\"a\": "));
        Should.Throw<FormatException>(() => CatalogFile.FromJson("{} x"));
        MojeKpir.Domain.SharedKernel.Tlumaczenia.MiniJson.Quote("a\"b\\c\n").ShouldBe("\"a\\\"b\\\\c\\n\"");
        LocalizedText.Parse("{\"pl\":\"Nazwa\",\"en\":\"Name\"}").Resolve(["en"]).ShouldBe("Name");
        LocalizedText.Parse("{nie json}").Resolve(["pl"]).ShouldBe("{nie json}");
    }
}
