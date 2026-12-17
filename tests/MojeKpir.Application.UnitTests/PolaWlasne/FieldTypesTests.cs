using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.PolaWlasne.Types;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.UnitTests.PolaWlasne;

internal sealed class FakeResolver(params (string Entity, Guid Id)[] known) : IReferenceResolver
{
    public bool IsKnownEntity(string entityType) => entityType == "kontrahent";

    public Task<bool> ExistsAsync(string entityType, Guid id, CancellationToken cancellationToken) => Task.FromResult(known.Contains((entityType, id)));
}

public sealed class FieldTypesTests
{
    private static readonly IReferenceResolver Resolver = new FakeResolver();

    private static readonly string[] PlnEur = ["PLN", "EUR"];
    private static readonly string[] Xxx = ["XXX"];
    private static readonly int[] Jeden = [1, 2];

    private static FieldNode Map(params (string Key, object? Value)[] items) => FieldNode.Map(items.Select(i => new FieldProperty(i.Key, FieldNode.Of(i.Value))));

    private static async Task<Result<FieldNode>> Norm(IFieldType type, FieldNode input, FieldNode? options = null, IReferenceResolver? resolver = null) =>
        await type.NormalizeAsync(input, new FieldContext("k", options, resolver ?? Resolver), TestContext.Current.CancellationToken);

    private static void Ok(Result<FieldNode> result, string expectedJson)
    {
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        result.Value.ToJson().ShouldBe(expectedJson);
    }

    private static void Fails(Result<FieldNode> result)
    {
        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Validation);
    }

    // ---------- text / longtext / email / url ----------

    [Fact]
    public async Task Text_przycina_sprawdza_dlugosc_i_wzorzec()
    {
        var type = new TextFieldType();
        Ok(await Norm(type, FieldNode.From("  abc ")), "\"abc\"");
        Fails(await Norm(type, FieldNode.From("   ")));
        Fails(await Norm(type, FieldNode.From(5)));
        Fails(await Norm(type, FieldNode.From(new string('x', 256))));
        var options = Map(("maxLength", 3), ("pattern", "^[A-Z]+$"));
        Ok(await Norm(type, FieldNode.From("ABC"), options), "\"ABC\"");
        Fails(await Norm(type, FieldNode.From("ABCD"), options));
        Fails(await Norm(type, FieldNode.From("abc"), options));
    }

    [Fact]
    public void Text_opcje_sa_walidowane()
    {
        var type = new TextFieldType();
        type.ValidateOptions(null, Resolver).IsSuccess.ShouldBeTrue();
        type.ValidateOptions(Map(("maxLength", 500)), Resolver).IsSuccess.ShouldBeTrue();
        type.ValidateOptions(Map(("maxLength", 5000)), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("pattern", "(")), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("nieznana", 1)), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(FieldNode.From("x"), Resolver).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Longtext_nie_ma_wzorca_i_dopuszcza_dlugi_tekst()
    {
        var type = new LongTextFieldType();
        Ok(await Norm(type, FieldNode.From(new string('a', 2000))), $"\"{new string('a', 2000)}\"");
        Fails(await Norm(type, FieldNode.From(new string('a', 2001))));
        type.ValidateOptions(Map(("pattern", "x")), Resolver).IsFailure.ShouldBeTrue();
        type.FilterOperators.ShouldBe(["contains"]);
        type.SortKind.ShouldBe(FieldSortKind.None);
    }

    [Fact]
    public async Task Email_jest_normalizowany_do_malych_liter()
    {
        var type = new EmailFieldType();
        Ok(await Norm(type, FieldNode.From(" Jan.Kowalski@Example.PL ")), "\"jan.kowalski@example.pl\"");
        Fails(await Norm(type, FieldNode.From("brak-malpy")));
        Fails(await Norm(type, FieldNode.From("a@b")));
    }

    [Fact]
    public async Task Url_wymaga_bezwzglednego_http_lub_https()
    {
        var type = new UrlFieldType();
        Ok(await Norm(type, FieldNode.From("https://example.pl/x?y=1")), "\"https://example.pl/x?y=1\"");
        Fails(await Norm(type, FieldNode.From("ftp://example.pl")));
        Fails(await Norm(type, FieldNode.From("/wzgledny")));
        Fails(await Norm(type, FieldNode.From("javascript:alert(1)")));
    }

    [Fact]
    public void Text_filtry_eq_contains_i_nieznany_operator()
    {
        var type = new TextFieldType();
        var ctx = new FieldContext("k", null, Resolver);
        type.PlanFilter("eq", " abc ", ctx).Value.ShouldBe(new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.From("abc")));
        type.PlanFilter("contains", "ab", ctx).Value.Kind.ShouldBe(FieldFilterKind.TextContains);
        type.PlanFilter("gt", "ab", ctx).IsFailure.ShouldBeTrue();
    }

    // ---------- integer / decimal ----------

    [Fact]
    public async Task Integer_akceptuje_calkowite_i_zakres()
    {
        var type = new IntegerFieldType();
        Ok(await Norm(type, FieldNode.From(42)), "42");
        Ok(await Norm(type, FieldNode.From("17")), "17");
        Ok(await Norm(type, FieldNode.From(5.0m)), "5");
        Fails(await Norm(type, FieldNode.From(1.5m)));
        Fails(await Norm(type, FieldNode.From("abc")));
        Fails(await Norm(type, FieldNode.True));
        var options = Map(("min", 1), ("max", 10));
        Ok(await Norm(type, FieldNode.From(10), options), "10");
        Fails(await Norm(type, FieldNode.From(11), options));
        Fails(await Norm(type, FieldNode.From(0), options));
        type.ValidateOptions(Map(("min", 5), ("max", 1)), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("scale", 2)), Resolver).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Decimal_pilnuje_liczby_miejsc_i_zakresu_bez_zaokraglania()
    {
        var type = new DecimalFieldType();
        Ok(await Norm(type, FieldNode.From(12.50m)), "12.5");
        Ok(await Norm(type, FieldNode.From("0.1")), "0.1");
        Fails(await Norm(type, FieldNode.From(1.234m)));
        Ok(await Norm(type, FieldNode.From(1.234m), Map(("scale", 3))), "1.234");
        Fails(await Norm(type, FieldNode.From(5m), Map(("min", 10))));
        type.ValidateOptions(Map(("scale", 9)), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("scale", 4), ("min", 0), ("max", 100)), Resolver).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Liczby_filtry_eq_gt_lt()
    {
        var ctx = new FieldContext("k", null, Resolver);
        var type = new IntegerFieldType();
        type.PlanFilter("eq", "5", ctx).Value.ContainsValue.ShouldBe(FieldNode.From(5));
        type.PlanFilter("gt", "5", ctx).Value.ShouldBe(new FieldFilterPlan(FieldFilterKind.NumberGreater, Number: 5m));
        type.PlanFilter("lt", "5", ctx).Value.Kind.ShouldBe(FieldFilterKind.NumberLess);
        type.PlanFilter("gt", "5.5", ctx).IsFailure.ShouldBeTrue();
        type.PlanFilter("gt", "x", ctx).IsFailure.ShouldBeTrue();
        type.PlanFilter("contains", "5", ctx).IsFailure.ShouldBeTrue();
        type.SortKind.ShouldBe(FieldSortKind.Number);
    }

    // ---------- bool / date ----------

    [Fact]
    public async Task Bool_akceptuje_logiczne_i_tekst_true_false()
    {
        var type = new BoolFieldType();
        Ok(await Norm(type, FieldNode.True), "true");
        Ok(await Norm(type, FieldNode.From("false")), "false");
        Fails(await Norm(type, FieldNode.From("tak")));
        Fails(await Norm(type, FieldNode.From(1)));
        type.PlanFilter("eq", "true", new FieldContext("k", null, Resolver)).Value.ContainsValue.ShouldBe(FieldNode.True);
        type.PlanFilter("eq", "maybe", new FieldContext("k", null, Resolver)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Date_wymaga_formatu_iso_i_respektuje_zakres()
    {
        var type = new DateFieldType();
        Ok(await Norm(type, FieldNode.From("2026-02-28")), "\"2026-02-28\"");
        Fails(await Norm(type, FieldNode.From("2026-02-30")));
        Fails(await Norm(type, FieldNode.From("28.02.2026")));
        Fails(await Norm(type, FieldNode.From(20260228)));
        var options = Map(("min", "2026-01-01"), ("max", "2026-12-31"));
        Ok(await Norm(type, FieldNode.From("2026-06-01"), options), "\"2026-06-01\"");
        Fails(await Norm(type, FieldNode.From("2025-12-31"), options));
        Fails(await Norm(type, FieldNode.From("2027-01-01"), options));
        type.ValidateOptions(Map(("min", "2026-12-31"), ("max", "2026-01-01")), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("min", "nie-data")), Resolver).IsFailure.ShouldBeTrue();
        type.PlanFilter("gt", "2026-01-01", new FieldContext("k", null, Resolver)).Value.Kind.ShouldBe(FieldFilterKind.TextGreater);
        type.PlanFilter("eq", "1.1.2026", new FieldContext("k", null, Resolver)).IsFailure.ShouldBeTrue();
    }

    // ---------- money ----------

    [Fact]
    public async Task Money_normalizuje_kwote_do_miejsc_waluty_i_waliduje_walute()
    {
        var type = new MoneyFieldType();
        Ok(await Norm(type, Map(("kwota", "12.5"), ("waluta", "PLN"))), "{\"kwota\":\"12.50\",\"waluta\":\"PLN\"}");
        Ok(await Norm(type, Map(("kwota", 100m), ("waluta", "JPY"))), "{\"kwota\":\"100\",\"waluta\":\"JPY\"}");
        Fails(await Norm(type, Map(("kwota", "12.345"), ("waluta", "PLN"))));
        Fails(await Norm(type, Map(("kwota", "1.5"), ("waluta", "JPY"))));
        Fails(await Norm(type, Map(("kwota", "1"), ("waluta", "XXX"))));
        Fails(await Norm(type, Map(("kwota", "abc"), ("waluta", "PLN"))));
        Fails(await Norm(type, Map(("kwota", "1"))));
        Fails(await Norm(type, Map(("kwota", "1"), ("waluta", "PLN"), ("extra", 1))));
        Fails(await Norm(type, FieldNode.From("12.50 PLN")));
    }

    [Fact]
    public async Task Money_opcje_waluty_i_zakres_kwoty()
    {
        var type = new MoneyFieldType();
        var options = Map(("waluty", PlnEur), ("min", 0), ("max", 1000));
        type.ValidateOptions(options, Resolver).IsSuccess.ShouldBeTrue();
        type.ValidateOptions(Map(("waluty", Xxx)), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("waluty", Array.Empty<string>())), Resolver).IsFailure.ShouldBeTrue();
        Ok(await Norm(type, Map(("kwota", "10"), ("waluta", "EUR")), options), "{\"kwota\":\"10.00\",\"waluta\":\"EUR\"}");
        Fails(await Norm(type, Map(("kwota", "10"), ("waluta", "USD")), options));
        Fails(await Norm(type, Map(("kwota", "-1"), ("waluta", "PLN")), options));
        Fails(await Norm(type, Map(("kwota", "1000.01"), ("waluta", "PLN")), options));
    }

    [Fact]
    public void Money_filtry_dotycza_kwoty_a_sortowanie_jest_po_kwocie()
    {
        var type = new MoneyFieldType();
        var plan = type.PlanFilter("gt", "10.50", new FieldContext("k", null, Resolver)).Value;
        plan.ShouldBe(new FieldFilterPlan(FieldFilterKind.NumberGreater, Number: 10.50m, SubKey: "kwota"));
        type.PlanFilter("eq", "10", new FieldContext("k", null, Resolver)).IsFailure.ShouldBeTrue();
        type.SortKind.ShouldBe(FieldSortKind.MoneyAmount);
    }

    // ---------- choice / multichoice ----------

    private static readonly FieldNode Slownik = Map(("wartosci", new[]
    {
        new Dictionary<string, string> { ["wartosc"] = "a", ["etykieta"] = "Klasa A" },
        new Dictionary<string, string> { ["wartosc"] = "b", ["etykieta"] = "Klasa B" },
        new Dictionary<string, string> { ["wartosc"] = "c", ["etykieta"] = "Klasa C" },
    }));

    [Fact]
    public async Task Choice_wymaga_slownika_i_wartosci_ze_slownika()
    {
        var type = new ChoiceFieldType();
        type.ValidateOptions(Slownik, Resolver).IsSuccess.ShouldBeTrue();
        type.ValidateOptions(null, Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("wartosci", Array.Empty<object>())), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("wartosci", new[] { new Dictionary<string, string> { ["wartosc"] = "zła wartość", ["etykieta"] = "X" } })), Resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(Map(("wartosci", new[]
        {
            new Dictionary<string, string> { ["wartosc"] = "a", ["etykieta"] = "X" },
            new Dictionary<string, string> { ["wartosc"] = "a", ["etykieta"] = "Y" },
        })), Resolver).IsFailure.ShouldBeTrue();

        Ok(await Norm(type, FieldNode.From("b"), Slownik), "\"b\"");
        Fails(await Norm(type, FieldNode.From("z"), Slownik));
        Fails(await Norm(type, FieldNode.From(1), Slownik));
        type.UiHints(Slownik).Options!.Select(o => o.Label).ShouldBe(["Klasa A", "Klasa B", "Klasa C"]);
        type.ValueSchemaJson(Slownik).ShouldBe("{\"type\":\"string\",\"enum\":[\"a\",\"b\",\"c\"]}");
    }

    [Fact]
    public async Task Multichoice_zwraca_wartosci_w_kolejnosci_slownika_bez_duplikatow()
    {
        var type = new MultiChoiceFieldType();
        Ok(await Norm(type, FieldNode.List([FieldNode.From("c"), FieldNode.From("a"), FieldNode.From("c")]), Slownik), "[\"a\",\"c\"]");
        Fails(await Norm(type, FieldNode.List([]), Slownik));
        Fails(await Norm(type, FieldNode.List([FieldNode.From("z")]), Slownik));
        Fails(await Norm(type, FieldNode.From("a"), Slownik));
        var limit = Map(("wartosci", Slownik.GetProperty("wartosci")), ("maxItems", 1));
        type.ValidateOptions(limit, Resolver).IsSuccess.ShouldBeTrue();
        Fails(await Norm(type, FieldNode.List([FieldNode.From("a"), FieldNode.From("b")]), limit));
        type.ValidateOptions(Map(("wartosci", Slownik.GetProperty("wartosci")), ("minItems", 3), ("maxItems", 1)), Resolver).IsFailure.ShouldBeTrue();
        type.PlanFilter("contains", "a", new FieldContext("k", Slownik, Resolver)).Value.ContainsValue!.ToJson().ShouldBe("[\"a\"]");
        type.UiHints(Slownik).UiType.ShouldBe("multienum");
    }

    // ---------- reference ----------

    [Fact]
    public async Task Reference_sprawdza_istnienie_celu_w_kontekscie_tenanta()
    {
        var type = new ReferenceFieldType();
        var id = Guid.CreateVersion7();
        var resolver = new FakeResolver(("kontrahent", id));
        var options = Map(("encja", "kontrahent"));

        type.ValidateOptions(options, resolver).IsSuccess.ShouldBeTrue();
        type.ValidateOptions(Map(("encja", "nieznana")), resolver).IsFailure.ShouldBeTrue();
        type.ValidateOptions(null, resolver).IsFailure.ShouldBeTrue();
        Ok(await Norm(type, FieldNode.From(id.ToString().ToUpperInvariant()), options, resolver), $"\"{id}\"");
        Fails(await Norm(type, FieldNode.From(Guid.CreateVersion7().ToString()), options, resolver));
        Fails(await Norm(type, FieldNode.From("nie-guid"), options, resolver));
        Fails(await Norm(type, FieldNode.From(Guid.Empty.ToString()), options, resolver));
        type.UiHints(options).LookupSource.ShouldBe("kontrahent");
    }

    // ---------- kontrakt wspólny ----------

    [Fact]
    public void Kazdy_typ_ma_unikalny_klucz_schematy_json_i_podpowiedzi_ui()
    {
        var types = typeof(IFieldType).Assembly.GetTypes()
            .Where(t => typeof(IFieldType).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Where(t => t != typeof(SlownikFieldType)) // typ z zależnością (rejestr słowników) — testowany w SlownikiRejestrTests
            .Select(t => (IFieldType)Activator.CreateInstance(t)!)
            .ToList();

        types.Select(t => t.Key).ShouldBeUnique();
        types.Select(t => t.Key).ShouldBe(
            ["bool", "choice", "date", "decimal", "email", "integer", "longtext", "money", "multichoice", "reference", "text", "url"], ignoreOrder: true);
        foreach (var type in types)
        {
            type.DisplayName.ShouldNotBeNullOrWhiteSpace();
            type.OptionsSchemaJson.ShouldStartWith("{");
            type.ValueSchemaJson(null).ShouldStartWith("{");
            type.UiHints(null).UiType.ShouldNotBeNullOrWhiteSpace();
            type.FilterOperators.Distinct().Count().ShouldBe(type.FilterOperators.Count);
        }
    }

    [Fact]
    public void Rejestr_odrzuca_duplikat_klucza_typu()
    {
        Should.Throw<InvalidOperationException>(() => new CustomFieldRegistry([new TextFieldType(), new TextFieldType()], [], []));
    }

    [Fact]
    public void FieldNode_zapisuje_kanoniczny_json_z_escapowaniem_i_porownuje_po_tresci()
    {
        var node = Map(("a", "x\"y\\z\n"), ("b", Jeden), ("c", true), ("d", 1.50m), ("e", null));

        node.ToJson().ShouldBe("{\"a\":\"x\\\"y\\\\z\\n\",\"b\":[1,2],\"c\":true,\"d\":1.50,\"e\":null}");
        node.Equals(Map(("a", "x\"y\\z\n"), ("b", Jeden), ("c", true), ("d", 1.50m), ("e", null))).ShouldBeTrue();
    }

    [Fact]
    public void CustomFieldValues_maskuje_wartosci_zaszyfrowane_w_audycie_i_jest_niezmienne()
    {
        var plain = CustomFieldValues.Empty.With("a", FieldNode.From("jawne"));
        var withSecret = plain.With("sekret", CustomFieldValues.WrapEncrypted("v1:cipher"));

        withSecret.ToString().ShouldBe("{\"a\":\"jawne\",\"sekret\":\"***\"}");
        withSecret.ToJson().ShouldBe("{\"a\":\"jawne\",\"sekret\":{\"$enc\":\"v1:cipher\"}}");
        plain.Stored.ShouldNotContainKey("sekret");
        withSecret.Without("sekret").Equals(plain).ShouldBeTrue();
        CustomFieldValues.IsEncrypted(withSecret.Stored["sekret"], out var cipher).ShouldBeTrue();
        cipher.ShouldBe("v1:cipher");
        CustomFieldValues.Empty.Without("x").ShouldBeSameAs(CustomFieldValues.Empty);
    }
}
