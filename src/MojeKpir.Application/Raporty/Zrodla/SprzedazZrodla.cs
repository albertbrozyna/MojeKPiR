using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Katalog;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Katalog;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Wystawione faktury bez proform, wg daty wystawienia; kwoty z podsumowania dokumentu (korekta — różnica ze znakiem).</summary>
internal sealed class FakturyZrodlo(IFakturaRepository faktury, IEnumerable<IDocumentTypeDefinition> typy, ITranslator translator) : ReportSource<Faktura>(translator)
{
    public const string Kod = "faktury";

    public override string Code => Kod;

    public override string RequiredPermission => "faktury.odczyt";

    public override string? PeriodField => "dataWystawienia";

    /// <summary>Faktury będące sprzedażą — wspólne dla źródeł i raportów (limit + 1 rekordów).</summary>
    internal static async Task<IReadOnlyList<Faktura>> WystawioneAsync(IFakturaRepository faktury, DateOnly? od, DateOnly? @do, int limit, CancellationToken ct)
    {
        var lista = await faktury.SearchAsync(new KryteriaFaktur(null, StatusFaktury.Wystawiona, null, od, @do, null, "dataWystawienia", false, 0, limit), ct).ConfigureAwait(false);

        // Po przekroczeniu limitu proformy zostają, żeby wywołujący zobaczył nadmiar.
        return lista.Count > limit ? lista : [.. lista.Where(f => f.Rodzaj != RodzajFaktury.Proforma)];
    }

    internal static IReadOnlyList<ReportParameterOption> OpcjeTypow(IEnumerable<IDocumentTypeDefinition> typy, KierunekDokumentu kierunek, ITranslator t) =>
        [.. typy.Where(x => x.Kierunek == kierunek).OrderBy(x => x.Kod, StringComparer.Ordinal).Select(x => new ReportParameterOption(x.Kod, t.T(x.NazwaKlucz)))];

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("dataWystawienia", f => f.DataWystawienia),
        Data("dataSprzedazy", f => f.DataSprzedazy ?? f.DataWystawienia),
        Tekst("numer", f => f.Numer),
        Tekst("typ", f => f.TypDokumentu, OpcjeTypow(typy, KierunekDokumentu.Sprzedaz, Translator)),
        Tekst("kontrahent", f => f.Nabywca?.Nazwa),
        Tekst("nip", f => f.Nabywca?.Nip),
        Tekst("kraj", f => f.Nabywca?.KodKraju),
        Data("terminPlatnosci", f => f.TerminPlatnosci),
        Tekst("waluta", f => f.Waluta),
        Kwota("netto", f => f.NettoRazem),
        Kwota("vat", f => f.VatRazem),
        Kwota("brutto", f => f.BruttoRazem),
        Zlote("nettoPln", f => f.PodsumowaniePln?.Sum(s => s.Netto), pusteToBrakDanych: true),
        Zlote("vatPln", f => f.PodsumowaniePln?.Sum(s => s.Vat), pusteToBrakDanych: true),
        Zlote("bruttoPln", f => f.PodsumowaniePln?.Sum(s => s.Brutto), pusteToBrakDanych: true),
    ]);

    protected override Task<IReadOnlyList<Faktura>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        WystawioneAsync(faktury, query.From, query.To, query.MaxRows, cancellationToken);
}

/// <summary>Pozycje wystawionych faktur z kwotami w złotych; suma pozycji równa się sumie faktur (<see cref="PodzialSprzedazy"/>).</summary>
internal sealed class PozycjeFakturZrodlo(IFakturaRepository faktury, IPozycjaKatalogRepository katalog, ITranslator translator)
    : ReportSource<PozycjeFakturZrodlo.Rekord>(translator)
{
    public const string Kod = "faktury.pozycje";

    internal sealed record Rekord(Faktura Faktura, SprzedazPozycji Pozycja, PozycjaKatalogu? Katalog);

    public override string Code => Kod;

    public override string RequiredPermission => "faktury.odczyt";

    public override string? PeriodField => "dataWystawienia";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("dataWystawienia", r => r.Faktura.DataWystawienia),
        Data("dataSprzedazy", r => r.Faktura.DataSprzedazy ?? r.Faktura.DataWystawienia),
        Tekst("numer", r => r.Faktura.Numer),
        Tekst("kontrahent", r => r.Faktura.Nabywca?.Nazwa),
        Tekst("nip", r => r.Faktura.Nabywca?.Nip),
        Tekst("kodKatalogu", r => r.Katalog?.Kod, uprawnienie: "katalog.odczyt"),
        Tekst("nazwaKatalogu", r => r.Katalog?.Nazwa, uprawnienie: "katalog.odczyt"),
        TakNie("zKatalogu", r => r.Pozycja.PozycjaKataloguId is not null),
        Tekst("towar", r => r.Katalog?.Nazwa ?? r.Pozycja.Nazwa, uprawnienie: "katalog.odczyt"),
        Tekst("pozycja", r => r.Pozycja.Nazwa),
        Tekst("jednostka", r => r.Pozycja.Jednostka),
        Tekst("stawkaVat", r => r.Pozycja.StawkaVat),
        Liczba("ilosc", r => r.Pozycja.Ilosc),
        Zlote("nettoPln", r => r.Pozycja.Netto, pusteToBrakDanych: true),
        Zlote("vatPln", r => r.Pozycja.Vat, pusteToBrakDanych: true),
        Zlote("bruttoPln", r => r.Pozycja.Netto + r.Pozycja.Vat, pusteToBrakDanych: true),
    ]);

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var wystawione = await FakturyZrodlo.WystawioneAsync(faktury, query.From, query.To, query.MaxRows, cancellationToken).ConfigureAwait(false);
        var pozycje = wystawione.SelectMany(f => PodzialSprzedazy.Podziel(f).Select(p => (Faktura: f, Pozycja: p))).ToList();
        var wgId = new Dictionary<Guid, PozycjaKatalogu>();
        if (pozycje.Any(p => p.Pozycja.PozycjaKataloguId is not null))
        {
            foreach (var zarchiwizowane in new[] { false, true })
            {
                foreach (var p in await katalog.SearchAsync(new KryteriaKatalogu(null, null, null, null, zarchiwizowane, "kod", false, 0, query.MaxRows), cancellationToken).ConfigureAwait(false))
                {
                    wgId[p.Id.Value] = p;
                }
            }
        }

        return [.. pozycje.Select(p => new Rekord(p.Faktura, p.Pozycja, p.Pozycja.PozycjaKataloguId is { } id ? wgId.GetValueOrDefault(id) : null))];
    }
}
