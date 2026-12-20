using System.Globalization;
using System.Text.Json;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.Kpir.Autoksiegowanie;

/// <summary>Etap 07a-2: reguła księgowania faktury sprzedaży na prawdziwych danych <c>kpir.wzor</c> i <c>kpir.reguly_ksiegowania</c> (wzór 2019 dla 2025, wzór 2026).</summary>
public sealed class FakturaSprzedazyPostingRuleTests
{
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly TenantId Tenant = new(Guid.Parse("018f0000-0000-7000-8000-000000000001"));
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly FakturaSprzedazyPostingRule Regula = new(new EchoTranslator());

    private static T Dane<T>(string klucz, DateOnly dzien)
    {
        foreach (var (_, json) in RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly]))
        {
            foreach (var rekord in JsonDocument.Parse(json).RootElement.EnumerateArray())
            {
                var od = DateOnly.Parse(rekord.GetProperty("obowiazujeOd").GetString()!, CultureInfo.InvariantCulture);
                var @do = rekord.TryGetProperty("obowiazujeDo", out var d) && d.ValueKind == JsonValueKind.String ? DateOnly.Parse(d.GetString()!, CultureInfo.InvariantCulture) : DateOnly.MaxValue;
                if (rekord.GetProperty("klucz").GetString() == klucz && od <= dzien && dzien <= @do)
                {
                    return rekord.GetProperty("wartosc").Deserialize<T>(Opcje)!;
                }
            }
        }

        throw new InvalidOperationException($"{klucz} {dzien}");
    }

    private static KontekstKsiegowania Kontekst(DateOnly dzien) => new(
        Dane<WzorKpir>("kpir.wzor", dzien), Dane<IReadOnlyList<RegulaKsiegowaniaKpir>>("kpir.reguly_ksiegowania", dzien).Single(r => r.Kod == "faktura.sprzedaz"));

    private static DokumentDoKsiegowania Faktura(
        DateOnly wystawienie, DateOnly? sprzedaz = null, string waluta = "PLN", string? nip = "1234563218", string? numerKsef = null, bool ksiegowany = true,
        KierunekDokumentu kierunek = KierunekDokumentu.Sprzedaz, string agregat = "Faktura") => new(
        Guid.CreateVersion7(), "FV", agregat, kierunek, ksiegowany, "FV/1/06/2025", wystawienie, sprzedaz, waluta, 1000.00m, 230.00m, 1230.00m,
        new StronaFaktury("Klient SA", nip, "PL", "Krzywa 2/5", "30-001 Kraków"), numerKsef);

    [Fact]
    public void Wzor_2025_kolumna_przychodu_i_dane_kontrahenta_bez_identyfikatora()
    {
        var dzien = new DateOnly(2025, 6, 10);
        var kontekst = Kontekst(dzien);
        var propozycja = Regula.Zaproponuj(Faktura(dzien), kontekst);

        propozycja.IsSuccess.ShouldBeTrue();
        kontekst.Wzor.Wersja.ShouldBe("2019");
        kontekst.Wzor.Pole(kontekst.Dane.PoleKwoty)!.Kolumna.ShouldBe(7);
        var d = propozycja.Value.Dane;
        d.Kwoty!["przychod_sprzedaz"].ShouldBe(1000.00m);
        d.Teksty!["numer_dowodu"].ShouldBe("FV/1/06/2025");
        d.Teksty["kontrahent_nazwa"].ShouldBe("Klient SA");
        d.Teksty["kontrahent_adres"].ShouldBe("Krzywa 2/5, 30-001 Kraków");
        d.Teksty.ContainsKey("identyfikator_podatkowy").ShouldBeFalse();
        d.KodKrajuIdentyfikatora.ShouldBeNull();
        UtworzZapis(kontekst.Wzor, d).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Wzor_2026_kolumna_przychodu_identyfikator_zamiast_nazwy_i_numer_ksef()
    {
        var dzien = new DateOnly(2026, 3, 10);
        var kontekst = Kontekst(dzien);

        var zwykla = Regula.Zaproponuj(Faktura(dzien), kontekst);
        kontekst.Wzor.Wersja.ShouldBe("2026");
        kontekst.Wzor.Pole(kontekst.Dane.PoleKwoty)!.Kolumna.ShouldBe(9);
        zwykla.Value.Dane.Teksty!["identyfikator_podatkowy"].ShouldBe("1234563218");
        zwykla.Value.Dane.KodKrajuIdentyfikatora.ShouldBe("PL");
        zwykla.Value.Dane.Teksty.ContainsKey("kontrahent_nazwa").ShouldBeFalse();
        zwykla.Value.Dane.Teksty["numer_dowodu"].ShouldBe("FV/1/06/2025");
        UtworzZapis(kontekst.Wzor, zwykla.Value.Dane).IsSuccess.ShouldBeTrue();

        var zKsef = Regula.Zaproponuj(Faktura(dzien, numerKsef: "1234563218-20260310-ABCDEF123456-AB"), kontekst);
        zKsef.Value.Dane.Teksty!["numer_ksef"].ShouldBe("1234563218-20260310-ABCDEF123456-AB");
        zKsef.Value.Dane.Teksty.ContainsKey("numer_dowodu").ShouldBeFalse();
        UtworzZapis(kontekst.Wzor, zKsef.Value.Dane).IsSuccess.ShouldBeTrue();

        // Nabywca bez NIP (konsument): nazwa i adres zamiast identyfikatora.
        var bezNip = Regula.Zaproponuj(Faktura(dzien, nip: null), kontekst);
        bezNip.Value.Dane.Teksty!["kontrahent_nazwa"].ShouldBe("Klient SA");
        bezNip.Value.Dane.KodKrajuIdentyfikatora.ShouldBeNull();
        UtworzZapis(kontekst.Wzor, bezNip.Value.Dane).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("2026-03-10", "2026-03-05", "2026-03-05")] // usługa wykonana przed fakturą — data wykonania
    [InlineData("2026-03-10", "2026-03-20", "2026-03-10")] // faktura przed wykonaniem — nie później niż data faktury
    [InlineData("2026-03-10", null, "2026-03-10")]
    public void Data_przychodu_to_wykonanie_nie_pozniej_niz_faktura(string wystawienie, string? sprzedaz, string oczekiwana)
    {
        var w = DateOnly.Parse(wystawienie, CultureInfo.InvariantCulture);
        var dokument = Faktura(w, sprzedaz is null ? null : DateOnly.Parse(sprzedaz, CultureInfo.InvariantCulture));

        Regula.DataZdarzenia(dokument, Kontekst(w).Dane).ShouldBe(DateOnly.Parse(oczekiwana, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Waluta_obca_i_brakujace_pole_wzoru_to_bledy_biznesowe()
    {
        var dzien = new DateOnly(2026, 3, 10);
        var kontekst = Kontekst(dzien);

        Regula.Zaproponuj(Faktura(dzien, waluta: "EUR"), kontekst).Error.Code.ShouldBe("kpir.autoksiegowanie_waluta");
        Regula.Zaproponuj(Faktura(dzien), kontekst with { Dane = kontekst.Dane with { PoleKwoty = "nie_ma_takiego" } }).Error.Code.ShouldBe("kpir.autoksiegowanie_pole");
    }

    [Fact]
    public void Regula_obsluguje_tylko_ksiegowane_faktury_sprzedazy()
    {
        var d = new DateOnly(2026, 3, 10);

        Regula.Obsluguje(Faktura(d)).ShouldBeTrue();
        Regula.Obsluguje(Faktura(d, ksiegowany: false)).ShouldBeFalse();
        Regula.Obsluguje(Faktura(d, kierunek: KierunekDokumentu.Zakup)).ShouldBeFalse();
        Regula.Obsluguje(Faktura(d, agregat: "Inny")).ShouldBeFalse();
    }

    [Fact]
    public void Rejestr_odrzuca_duplikat_kodu_i_wyszukuje_po_kodzie()
    {
        Should.Throw<InvalidOperationException>(() => new RejestrReguKsiegowania([Regula, new FakturaSprzedazyPostingRule(new EchoTranslator())]));
        var rejestr = new RejestrReguKsiegowania([Regula]);
        rejestr.Znajdz("faktura.sprzedaz").ShouldBe(Regula);
        rejestr.Znajdz("inna").ShouldBeNull();
        rejestr.Dla(Faktura(new DateOnly(2026, 3, 10))).ShouldHaveSingleItem();
    }

    private static Result<WpisKpir> UtworzZapis(WzorKpir wzor, DaneWpisuKpir dane) =>
        WpisKpir.UtworzZDokumentu(new WpisKpirId(Guid.CreateVersion7()), Tenant, wzor, dane, null, Guid.CreateVersion7(), "faktura.sprzedaz", Teraz);

    private sealed class EchoTranslator : ITranslator
    {
        public string Language => "pl";

        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string T(string key, params object?[] args) => $"{key}:{string.Join(',', args)}";

        public string T(string key, IReadOnlyDictionary<string, object?> args) => key;

        public string Translate(Error error) => error.Message;

        public bool Has(string key) => true;

        public string Label(string? labelOrKey) => labelOrKey ?? string.Empty;

        public string Label(LocalizedText text, string? fallback = null) => fallback ?? string.Empty;

        public ITranslator ForLanguage(string language) => this;
    }
}
